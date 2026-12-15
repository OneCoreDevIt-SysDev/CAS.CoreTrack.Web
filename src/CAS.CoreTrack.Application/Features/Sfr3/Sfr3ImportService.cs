using System.Linq.Expressions;
using System.Text.Json;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The two SFR3 imports (Plan 08 Task 3). One upload = one <c>sfr3.ImportBatches</c> row (BR-SFR3-006):
/// <list type="number">
/// <item>BR-SFR3-001: Admin, OM or BPM only (<see cref="Sfr3Access"/>), before the file is opened. Then ruling R26: one
/// import at a time in the process (<see cref="Sfr3ImportGate"/>; a second one gets 409 at once).</item>
/// <item>The upload: <c>.xlsx</c> only (ruling R5: <c>.csv</c> is refused, it is not trivial to read the dates and quoted
/// notes the way the export writes them), at most the Sfr3Import purpose's size, a ZIP signature. The file is not kept
/// (deferred: Manual/Deferred/sfr3_align_3_FileStorage.sql).</item>
/// <item>Read (<see cref="ISfr3FileParser"/>: a missing column, an oversized package or more than 100,000 rows is a 400),
/// check every row (<see cref="Sfr3Importer"/>), match each name to the active Team Roster (BR-SFR3-004); a row the roster
/// does not match keeps the employee its replaced current copy was linked to (ruling R23).</item>
/// <item>BR-SFR3-005: in ONE transaction, retire the current copies the file replaces (IsCurrent = 0; the interceptor
/// stamps UpdatedBy / UpdatedAt), save that first so the filtered unique index never sees two current copies, then insert
/// the batch and the new rows (IsCurrent = 1, ImportBatchId set). Any failure rolls the whole file back.</item>
/// </list>
/// </summary>
public sealed class Sfr3ImportService(
	IUnitOfWork unitOfWork,
	IQueryExecutor executor,
	IDataTableBuilder dataTable,
	ICurrentUser currentUser,
	IDateTimeProvider clock,
	IEmployeeDirectory directory,
	ISfr3FileParser parser,
	Sfr3ImportGate gate,
	ILogger<Sfr3ImportService> logger) : ISfr3ImportService
{
	public const string FileRequiredMessage = "Upload a file.";
	public const string OnlyXlsxMessage = "Only .xlsx files are supported.";
	public const string NotXlsxMessage = "The file is not an Excel workbook (.xlsx).";
	public const string ImportedConcurrentlyMessage =
		"Another SFR3 import saved the same rows at the same time, so nothing from this file was saved. Upload it again.";

	private const string FileField = "File";
	private const string FallbackFileName = "upload.xlsx";

	/// <summary>ErrorsJson is camelCase JSON, as the API answers it.</summary>
	internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	private static readonly DataTableOptions BatchTableOptions = new()
	{
		DefaultSortColumn = nameof(Sfr3ImportBatchDto.ImportedAt),
		SortableColumns =
		[
			nameof(Sfr3ImportBatchDto.Id), nameof(Sfr3ImportBatchDto.ImportType), nameof(Sfr3ImportBatchDto.FileName),
			nameof(Sfr3ImportBatchDto.RowsRead), nameof(Sfr3ImportBatchDto.RowsImported), nameof(Sfr3ImportBatchDto.RowsUpdated),
			nameof(Sfr3ImportBatchDto.RowsUnmatched), nameof(Sfr3ImportBatchDto.RowsRejected), nameof(Sfr3ImportBatchDto.ImportedAt)
		],
		// String columns only (CONVENTIONS).
		SearchableColumns = [nameof(Sfr3ImportBatchDto.FileName), nameof(Sfr3ImportBatchDto.ImportType)]
	};

	/// <summary>How each table is read, keyed, created and retired (BR-SFR3-005).</summary>
	private sealed record Sfr3Table<T>(
		Func<List<DateOnly>, Expression<Func<T, bool>>> CurrentIn,
		Func<T, Sfr3RowKey> KeyOf,
		Func<T, int?> EmployeeOf,
		Func<Sfr3ImportRow, int?, Sfr3ImportBatch, T> Create,
		Action<T> Retire,
		string CurrentIndex) where T : class;

	private static readonly Sfr3Table<PerformanceMetric> MetricsTable = new(
		periods => m => m.IsCurrent && periods.Contains(m.StartOfPeriod),
		m => Sfr3RowKey.Of(m.SystemName, m.StartOfPeriod, m.Cadence),
		m => m.EmployeeId,
		(row, employeeId, batch) => new PerformanceMetric
		{
			SystemName = row.SystemName,
			EmployeeId = employeeId,
			Team = row.Team,
			SubTeam = row.SubTeam,
			StartOfPeriod = row.Period,
			Cadence = row.Cadence,
			PerformanceScore = row.Score,
			Notes = row.Notes,
			IsCurrent = true,
			ImportBatch = batch
		},
		m => m.IsCurrent = false,
		Sfr3Indexes.MetricsCurrent);

	private static readonly Sfr3Table<ScorecardAggregate> AggregatesTable = new(
		periods => a => a.IsCurrent && periods.Contains(a.Month),
		a => Sfr3RowKey.Of(a.SystemName, a.Month, a.ScorecardCadence),
		a => a.EmployeeId,
		(row, employeeId, batch) => new ScorecardAggregate
		{
			SystemName = row.SystemName,
			EmployeeId = employeeId,
			Team = row.Team,
			SubTeam = row.SubTeam,
			Month = row.Period,
			ScorecardCadence = row.Cadence,
			PerformanceScore = row.Score,
			Color = row.Color,
			IsCurrent = true,
			ImportBatch = batch
		},
		a => a.IsCurrent = false,
		Sfr3Indexes.AggregatesCurrent);

	// ---- imports -------------------------------------------------------------------------------

	public Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportMetricsAsync(FileUpload? file, CancellationToken ct = default) =>
		ImportAsync(Sfr3FileLayout.Metrics, file, ct);

	public Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportAggregatesAsync(FileUpload? file, CancellationToken ct = default) =>
		ImportAsync(Sfr3FileLayout.Aggregates, file, ct);

	private async Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportAsync(Sfr3FileLayout layout, FileUpload? file, CancellationToken ct)
	{
		// BR-SFR3-001 first, and ADR 0010: ImportedBy is the caller's HRIS id.
		var actor = await currentUser.Sfr3ActorAsync(ct);

		// Ruling R26: one import at a time in the process; a second one is refused at once (409), never queued.
		using var pass = gate.TryEnter() ?? throw new ConflictException(Sfr3ImportGate.BusyMessage);

		var (fileName, content) = await ReadUploadAsync(file, ct);
		Sfr3CheckedFile checkedFile;
		await using (content)
			checkedFile = Sfr3Importer.Check(parser.Read(content, layout, ct), layout); // BR-SFR3-006

		// BR-SFR3-006: the counts (module doc, "Import counts"); RowsUpdated, RowsUnmatched and ErrorsJson are set by SaveAsync.
		var batch = new Sfr3ImportBatch
		{
			ImportType = layout.ImportType,
			FileName = fileName,
			RowsRead = checkedFile.RowsRead,
			RowsImported = checkedFile.Rows.Count,
			RowsRejected = checkedFile.RowsRead - checkedFile.Rows.Count,
			ImportedBy = actor,
			ImportedAt = clock.Now // ADR 0009; the batch has no audit columns, so the service sets it (D6)
		};

		var issues = layout == Sfr3FileLayout.Metrics
			? await SaveAsync(batch, checkedFile, MetricsTable, ct)
			: await SaveAsync(batch, checkedFile, AggregatesTable, ct);

		// The import is committed: a failing name lookup must not turn it into a 500 (ruling R25).
		var detail = Detail(batch, issues) with { ImportedByName = await NameAfterCommitAsync(actor, batch, ct) };
		return ApiResponses.Ok(detail, $"Imported {batch.RowsImported} of {batch.RowsRead} rows.");
	}

	/// <summary>
	/// BR-SFR3-004 / BR-SFR3-005 / BR-SFR3-006: match the rows, find the current copies the file replaces, carry a link
	/// over (ruling R23), fill the batch's counts and issues, then retire and insert in one transaction. Every entity is
	/// built BEFORE the transaction and the action only re-attaches them, so the execution strategy can re-run it after a
	/// transient failure without tracking a second copy of anything. Returns the batch's issues (capped, ruling R26).
	/// </summary>
	private async Task<Sfr3IssueList> SaveAsync<T>(Sfr3ImportBatch batch, Sfr3CheckedFile checkedFile, Sfr3Table<T> table,
		CancellationToken ct) where T : class
	{
		var rows = checkedFile.Rows;
		var repository = unitOfWork.Repository<T>();

		// BR-SFR3-004: match every row to the active Team Roster; an ambiguous name is noted, not guessed.
		var (employeeOf, ambiguous) = await MatchAsync(rows, ct);

		// The current copies in the file's periods, then the ones whose key (person + period + cadence) the file carries.
		// Compared in memory, trimmed and case-insensitive, as the SQL Server collation compares the unique index.
		var periods = rows.Select(r => r.Period).Distinct().ToList();
		var current = periods.Count == 0
			? []
			: await executor.ToListAsync(repository.Query().Where(table.CurrentIn(periods)), ct);
		var keys = rows.Select(r => r.Key).ToHashSet();
		var retiring = current.Where(c => keys.Contains(table.KeyOf(c))).ToList();

		// BR-SFR3-004 / ruling R23: a row the roster does not match keeps the employee of the copy it replaces (a manual
		// link, or an earlier match), so a re-upload never undoes a link. A roster match always wins.
		var linkedBefore = retiring
			.Where(c => table.EmployeeOf(c) is not null)
			.GroupBy(table.KeyOf)
			.ToDictionary(g => g.Key, g => table.EmployeeOf(g.First())!.Value);
		var carried = new HashSet<int>();
		foreach (var row in rows)
			if (employeeOf[row.RowNumber] is null && linkedBefore.TryGetValue(row.Key, out var linked))
			{
				employeeOf[row.RowNumber] = linked;
				carried.Add(row.RowNumber);
			}

		var notes = rows.Where(r => ambiguous.ContainsKey(r.RowNumber)).Select(r => new Sfr3ImportIssueDto
		{
			Row = r.RowNumber,
			Field = Sfr3FileLayout.Name,
			Kind = Sfr3IssueKinds.Ambiguous,
			Message = carried.Contains(r.RowNumber)
				? $"'{r.SystemName}' matches {ambiguous[r.RowNumber]} employees on the active Team Roster, so the row " +
					"keeps the employee it was linked to before."
				: $"'{r.SystemName}' matches {ambiguous[r.RowNumber]} employees on the active Team Roster, so the row " +
					"was imported without an employee. Link it from the unmatched list."
		});
		// BR-SFR3-006 / ruling R26: every issue counted, the first 1,000 (row order) stored and returned.
		var issues = Sfr3IssueList.Of(checkedFile.Issues.Concat(notes).OrderBy(i => i.Row).ToList());

		var replaced = retiring.Select(table.KeyOf).ToHashSet();
		// RowsUpdated = imported rows that replaced a current copy; RowsUnmatched = imported rows with no employee.
		batch.RowsUpdated = rows.Count(r => replaced.Contains(r.Key));
		batch.RowsUnmatched = rows.Count(r => employeeOf[r.RowNumber] is null);
		batch.ErrorsJson = issues.Total == 0 ? null : JsonSerializer.Serialize(issues, Json);
		var created = rows.Select(r => table.Create(r, employeeOf[r.RowNumber], batch)).ToList();

		try
		{
			await unitOfWork.ExecuteInTransactionAsync(async () =>
			{
				// BR-SFR3-005: retire first and save, so the insert below never meets a second current copy. Old copies
				// are kept (never deleted); the interceptor stamps UpdatedBy / UpdatedAt and keeps CreatedBy / CreatedAt.
				foreach (var copy in retiring)
				{
					table.Retire(copy);
					repository.Update(copy);
				}
				await unitOfWork.SaveChangesAsync(ct);

				await unitOfWork.Repository<Sfr3ImportBatch>().AddAsync(batch, ct);
				foreach (var row in created) await repository.AddAsync(row, ct);
				// ExecuteInTransactionAsync saves once more and commits.
			}, ct);
		}
		catch (UniqueConstraintException race) when (race.Is(table.CurrentIndex))
		{
			// Two imports of the same rows raced: the later one keeps nothing (the transaction rolled back).
			throw new ConflictException(ImportedConcurrentlyMessage, race);
		}

		return issues;
	}

	/// <summary>
	/// BR-SFR3-004: the imported NAME, trimmed and case-insensitive, against the system name of ACTIVE
	/// <c>app.EmployeeRosters</c> rows. One employee = a match (two active rows of the SAME employee are still one match);
	/// two or more employees = unmatched, with the number of employees for the "Ambiguous" note (ruling R11); none =
	/// unmatched. The roster is only read.
	/// </summary>
	private async Task<(Dictionary<int, int?> EmployeeOf, Dictionary<int, int> Ambiguous)> MatchAsync(
		IReadOnlyList<Sfr3ImportRow> rows, CancellationToken ct)
	{
		var roster = rows.Count == 0
			? []
			: await executor.ToListAsync(unitOfWork.Repository<EmployeeRoster>().Query()
				.Where(r => r.IsActive && r.EmployeeSystemName != null)
				.Select(r => new RosterName(r.EmployeeId, r.EmployeeSystemName!)), ct);
		var employeesByName = roster
			.Where(r => r.Name.Trim().Length > 0)
			.GroupBy(r => Sfr3Importer.Normalize(r.Name))
			.ToDictionary(g => g.Key, g => g.Select(r => r.EmployeeId).Distinct().ToList());

		var employeeOf = new Dictionary<int, int?>();
		var ambiguous = new Dictionary<int, int>();
		foreach (var row in rows)
		{
			var employees = employeesByName.GetValueOrDefault(Sfr3Importer.Normalize(row.SystemName)) ?? [];
			employeeOf[row.RowNumber] = employees.Count == 1 ? employees[0] : null;
			if (employees.Count > 1) ambiguous[row.RowNumber] = employees.Count;
		}
		return (employeeOf, ambiguous);
	}

	private sealed record RosterName(int EmployeeId, string Name);

	/// <summary>The upload's display name and its content (checked: present, .xlsx, within the size limit, a ZIP).</summary>
	private static async Task<(string FileName, MemoryStream Content)> ReadUploadAsync(FileUpload? file, CancellationToken ct)
	{
		if (file is null) throw Refused(FileRequiredMessage);

		var fileName = FileUpload.DisplayName(file.FileName, FallbackFileName);
		// Ruling R5 / BR-SFR3-006: .xlsx only (the old import's rule, Sfr3Controller.cs:35).
		if (!string.Equals(Path.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
			throw Refused(OnlyXlsxMessage);

		var maxBytes = FilePurposes.DefaultMaxBytes(FilePurpose.Sfr3Import);
		var content = new MemoryStream();
		try
		{
			await using (var source = file.Open())
			{
				var buffer = new byte[81920];
				int read;
				while ((read = await source.ReadAsync(buffer, ct)) > 0)
				{
					if (content.Length + read > maxBytes)
						throw Refused($"The file is larger than {maxBytes / (1024 * 1024)} MB.");
					content.Write(buffer, 0, read);
				}
			}

			if (content.Length == 0) throw Refused(FileRequiredMessage);

			var head = content.GetBuffer().AsSpan(0, (int)Math.Min(content.Length, FileContentCheck.HeadLength));
			if (!FileContentCheck.Matches("xlsx", head)) throw Refused(NotXlsxMessage);
		}
		catch
		{
			await content.DisposeAsync();
			throw;
		}

		content.Position = 0;
		return (fileName, content);
	}

	// ---- batches -------------------------------------------------------------------------------

	public async Task<ApiResponse<DataTableResponse<Sfr3ImportBatchDto>>> GetBatchesAsync(Sfr3ImportBatchTableRequest request,
		CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001

		var batches = unitOfWork.Repository<Sfr3ImportBatch>().Query();
		if (!string.IsNullOrWhiteSpace(request.ImportType))
		{
			var type = request.ImportType.Trim();
			batches = batches.Where(b => b.ImportType == type);
		}

		var page = await dataTable.BuildProjectedAsync(batches.Select(b => new Sfr3ImportBatchDto
		{
			Id = b.ImportBatchId,
			ImportType = b.ImportType,
			FileName = b.FileName,
			RowsRead = b.RowsRead,
			RowsImported = b.RowsImported,
			RowsUpdated = b.RowsUpdated,
			RowsUnmatched = b.RowsUnmatched,
			RowsRejected = b.RowsRejected,
			ImportedBy = b.ImportedBy,
			ImportedAt = b.ImportedAt
		}), request, BatchTableOptions, ct);

		var names = new Dictionary<int, string?>();
		foreach (var by in page.Data.Select(b => b.ImportedBy).Distinct())
			names[by] = await NameOfAsync(by, ct);
		page.Data = page.Data.Select(b => b with { ImportedByName = names[b.ImportedBy] }).ToList();

		return ApiResponses.Ok(page);
	}

	public async Task<ApiResponse<Sfr3ImportBatchDetailDto>> GetBatchAsync(int id, CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001

		var batch = await executor.FirstOrDefaultAsync(
			unitOfWork.Repository<Sfr3ImportBatch>().Query().Where(b => b.ImportBatchId == id), ct)
			?? throw NotFoundException.For("Sfr3ImportBatch", id);

		var detail = Detail(batch, ReadIssues(batch.ErrorsJson)) with { ImportedByName = await NameOfAsync(batch.ImportedBy, ct) };
		return ApiResponses.Ok(detail);
	}

	// ---- helpers -------------------------------------------------------------------------------

	private static Sfr3ImportBatchDetailDto Detail(Sfr3ImportBatch batch, Sfr3IssueList issues) => new()
	{
		Id = batch.ImportBatchId,
		ImportType = batch.ImportType,
		FileName = batch.FileName,
		RowsRead = batch.RowsRead,
		RowsImported = batch.RowsImported,
		RowsUpdated = batch.RowsUpdated,
		RowsUnmatched = batch.RowsUnmatched,
		RowsRejected = batch.RowsRejected,
		ImportedBy = batch.ImportedBy,
		ImportedAt = batch.ImportedAt,
		Issues = issues.Issues,
		IssueCount = issues.Total,
		IssueCountsByKind = issues.CountsByKind,
		IssuesTruncated = issues.Truncated
	};

	/// <summary>
	/// The stored issues (<see cref="Sfr3IssueList"/>). A batch written before the cap holds a bare JSON array; it reads as
	/// that list, capped the same way. A value this code did not write reads as none.
	/// </summary>
	private static Sfr3IssueList ReadIssues(string? errorsJson)
	{
		if (string.IsNullOrWhiteSpace(errorsJson)) return Sfr3IssueList.Of([]);
		try
		{
			return errorsJson.TrimStart().StartsWith('[')
				? Sfr3IssueList.Of(JsonSerializer.Deserialize<List<Sfr3ImportIssueDto>>(errorsJson, Json) ?? [])
				: JsonSerializer.Deserialize<Sfr3IssueList>(errorsJson, Json) ?? Sfr3IssueList.Of([]);
		}
		catch (JsonException)
		{
			return Sfr3IssueList.Of([]);
		}
	}

	private async Task<string?> NameOfAsync(int employeeId, CancellationToken ct) =>
		await directory.GetAsync(employeeId, ct) is { } person ? $"{person.FirstName} {person.LastName}".Trim() : null;

	/// <summary>
	/// Ruling R25 (review M3): the importer's name, read AFTER the commit, best effort. The batch is saved, so any failure
	/// here (the directory down, the request cancelled) answers the batch without a name rather than an error that would
	/// make the uploader upload again.
	/// </summary>
	private async Task<string?> NameAfterCommitAsync(int employeeId, Sfr3ImportBatch batch, CancellationToken ct)
	{
		try
		{
			return await NameOfAsync(employeeId, ct);
		}
		catch (Exception failure)
		{
			logger.LogWarning(failure, "SFR3 import batch {BatchId} was saved, but the importer's name could not be read.",
				batch.ImportBatchId);
			return null;
		}
	}

	private static ValidationException Refused(string message) =>
		new(new Dictionary<string, string[]> { [FileField] = [message] });
}

/// <summary>The two filtered unique indexes of BR-SFR3-005 (references/database/Current/sfr3_tables.sql).</summary>
public static class Sfr3Indexes
{
	public const string MetricsCurrent = "UX_PerformanceMetrics_Current_SystemName_Period_Cadence";
	public const string AggregatesCurrent = "UX_ScorecardAggregates_Current_SystemName_Month_Cadence";
}
