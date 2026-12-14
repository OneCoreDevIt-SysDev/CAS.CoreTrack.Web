using System.Linq.Expressions;
using System.Text.Json;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The two SFR3 imports (Plan 08 Task 3). One upload = one <c>sfr3.ImportBatches</c> row (BR-SFR3-006):
/// <list type="number">
/// <item>BR-SFR3-001: Admin, OM or BPM only (<see cref="Sfr3Access"/>), before the file is opened.</item>
/// <item>The upload: <c>.xlsx</c> only (ruling R5: <c>.csv</c> is refused, it is not trivial to read the dates and quoted
/// notes the way the export writes them), at most the Sfr3Import purpose's size, a ZIP signature. The file is not kept
/// (deferred: Manual/Deferred/sfr3_align_3_FileStorage.sql).</item>
/// <item>Read (<see cref="ISfr3FileParser"/>: a missing column is a 400), check every row (<see cref="Sfr3Importer"/>),
/// match each name to the active Team Roster (BR-SFR3-004).</item>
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
	ISfr3FileParser parser) : ISfr3ImportService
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

	// ---- imports -------------------------------------------------------------------------------

	public Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportMetricsAsync(FileUpload? file, CancellationToken ct = default) =>
		ImportAsync(Sfr3FileLayout.Metrics, file, ct);

	public Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportAggregatesAsync(FileUpload? file, CancellationToken ct = default) =>
		ImportAsync(Sfr3FileLayout.Aggregates, file, ct);

	private async Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportAsync(Sfr3FileLayout layout, FileUpload? file, CancellationToken ct)
	{
		// BR-SFR3-001 first, and ADR 0010: ImportedBy is the caller's HRIS id.
		var actor = await currentUser.Sfr3ActorAsync(ct);

		var (fileName, content) = await ReadUploadAsync(file, ct);
		Sfr3CheckedFile checkedFile;
		await using (content)
			checkedFile = Sfr3Importer.Check(parser.Read(content, layout), layout); // BR-SFR3-006

		// BR-SFR3-004: match every row to the active Team Roster; an ambiguous name is noted, not guessed.
		var (employeeOf, notes) = await MatchAsync(checkedFile.Rows, ct);
		var issues = checkedFile.Issues.Concat(notes).OrderBy(i => i.Row).ToList();

		// BR-SFR3-006: the counts (module doc, "Import counts"); RowsUpdated is set by SaveAsync.
		var batch = new Sfr3ImportBatch
		{
			ImportType = layout.ImportType,
			FileName = fileName,
			RowsRead = checkedFile.RowsRead,
			RowsImported = checkedFile.Rows.Count,
			RowsUnmatched = checkedFile.Rows.Count(r => employeeOf[r.RowNumber] is null),
			RowsRejected = checkedFile.RowsRead - checkedFile.Rows.Count,
			ErrorsJson = issues.Count == 0 ? null : JsonSerializer.Serialize(issues, Json),
			ImportedBy = actor,
			ImportedAt = clock.Now // ADR 0009; the batch has no audit columns, so the service sets it (D6)
		};

		if (layout == Sfr3FileLayout.Metrics)
			await SaveAsync(batch, checkedFile.Rows,
				periods => m => m.IsCurrent && periods.Contains(m.StartOfPeriod),
				m => Sfr3RowKey.Of(m.SystemName, m.StartOfPeriod, m.Cadence),
				row => new PerformanceMetric
				{
					SystemName = row.SystemName,
					EmployeeId = employeeOf[row.RowNumber],
					Team = row.Team,
					SubTeam = row.SubTeam,
					StartOfPeriod = row.Period,
					Cadence = row.Cadence,
					PerformanceScore = row.Score,
					Notes = row.Notes,
					IsCurrent = true,
					ImportBatch = batch
				},
				m => m.IsCurrent = false, Sfr3Indexes.MetricsCurrent, ct);
		else
			await SaveAsync(batch, checkedFile.Rows,
				periods => a => a.IsCurrent && periods.Contains(a.Month),
				a => Sfr3RowKey.Of(a.SystemName, a.Month, a.ScorecardCadence),
				row => new ScorecardAggregate
				{
					SystemName = row.SystemName,
					EmployeeId = employeeOf[row.RowNumber],
					Team = row.Team,
					SubTeam = row.SubTeam,
					Month = row.Period,
					ScorecardCadence = row.Cadence,
					PerformanceScore = row.Score,
					Color = row.Color,
					IsCurrent = true,
					ImportBatch = batch
				},
				a => a.IsCurrent = false, Sfr3Indexes.AggregatesCurrent, ct);

		var detail = Detail(batch, issues) with { ImportedByName = await NameOfAsync(actor, ct) };
		return ApiResponses.Ok(detail, $"Imported {batch.RowsImported} of {batch.RowsRead} rows.");
	}

	/// <summary>
	/// BR-SFR3-005: retire the current copies this file replaces and insert the new rows, in one transaction. Every entity
	/// is built BEFORE the transaction and the action only re-attaches them, so the execution strategy can re-run it after a
	/// transient failure without tracking a second copy of anything.
	/// </summary>
	private async Task SaveAsync<T>(
		Sfr3ImportBatch batch,
		IReadOnlyList<Sfr3ImportRow> rows,
		Func<List<DateOnly>, Expression<Func<T, bool>>> currentIn,
		Func<T, Sfr3RowKey> keyOf,
		Func<Sfr3ImportRow, T> create,
		Action<T> retire,
		string currentIndex,
		CancellationToken ct) where T : class
	{
		var repository = unitOfWork.Repository<T>();

		// The current copies in the file's periods, then the ones whose key (person + period + cadence) the file carries.
		// Compared in memory, trimmed and case-insensitive, as the SQL Server collation compares the unique index.
		var periods = rows.Select(r => r.Period).Distinct().ToList();
		var current = periods.Count == 0
			? []
			: await executor.ToListAsync(repository.Query().Where(currentIn(periods)), ct);
		var keys = rows.Select(r => r.Key).ToHashSet();
		var retiring = current.Where(c => keys.Contains(keyOf(c))).ToList();
		var replaced = retiring.Select(keyOf).ToHashSet();

		// RowsUpdated = imported rows that replaced a current copy (module doc, "Import counts").
		batch.RowsUpdated = rows.Count(r => replaced.Contains(r.Key));
		var created = rows.Select(create).ToList();

		try
		{
			await unitOfWork.ExecuteInTransactionAsync(async () =>
			{
				// BR-SFR3-005: retire first and save, so the insert below never meets a second current copy. Old copies
				// are kept (never deleted); the interceptor stamps UpdatedBy / UpdatedAt and keeps CreatedBy / CreatedAt.
				foreach (var copy in retiring)
				{
					retire(copy);
					repository.Update(copy);
				}
				await unitOfWork.SaveChangesAsync(ct);

				await unitOfWork.Repository<Sfr3ImportBatch>().AddAsync(batch, ct);
				foreach (var row in created) await repository.AddAsync(row, ct);
				// ExecuteInTransactionAsync saves once more and commits.
			}, ct);
		}
		catch (UniqueConstraintException race) when (race.Is(currentIndex))
		{
			// Two imports of the same rows raced: the later one keeps nothing (the transaction rolled back).
			throw new ConflictException(ImportedConcurrentlyMessage, race);
		}
	}

	/// <summary>
	/// BR-SFR3-004: the imported NAME, trimmed and case-insensitive, against the system name of ACTIVE
	/// <c>app.EmployeeRosters</c> rows. One employee = a match (two active rows of the SAME employee are still one match);
	/// two or more employees = unmatched with an "Ambiguous" note (ruling R11); none = unmatched. The roster is only read.
	/// </summary>
	private async Task<(Dictionary<int, int?> EmployeeOf, List<Sfr3ImportIssueDto> Notes)> MatchAsync(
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
		var notes = new List<Sfr3ImportIssueDto>();
		foreach (var row in rows)
		{
			var employees = employeesByName.GetValueOrDefault(Sfr3Importer.Normalize(row.SystemName)) ?? [];
			employeeOf[row.RowNumber] = employees.Count == 1 ? employees[0] : null;
			if (employees.Count > 1)
				notes.Add(new Sfr3ImportIssueDto
				{
					Row = row.RowNumber,
					Field = Sfr3FileLayout.Name,
					Kind = Sfr3IssueKinds.Ambiguous,
					Message = $"'{row.SystemName}' matches {employees.Count} employees on the active Team Roster, so the row " +
						"was imported without an employee. Link it from the unmatched list."
				});
		}
		return (employeeOf, notes);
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

	private static Sfr3ImportBatchDetailDto Detail(Sfr3ImportBatch batch, IReadOnlyList<Sfr3ImportIssueDto> issues) => new()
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
		Issues = issues
	};

	/// <summary>The stored issues; a value this code did not write (not a JSON array of issues) reads as none.</summary>
	private static IReadOnlyList<Sfr3ImportIssueDto> ReadIssues(string? errorsJson)
	{
		if (string.IsNullOrWhiteSpace(errorsJson)) return [];
		try
		{
			return JsonSerializer.Deserialize<List<Sfr3ImportIssueDto>>(errorsJson, Json) ?? [];
		}
		catch (JsonException)
		{
			return [];
		}
	}

	private async Task<string?> NameOfAsync(int employeeId, CancellationToken ct) =>
		await directory.GetAsync(employeeId, ct) is { } person ? $"{person.FirstName} {person.LastName}".Trim() : null;

	private static ValidationException Refused(string message) =>
		new(new Dictionary<string, string[]> { [FileField] = [message] });
}

/// <summary>The two filtered unique indexes of BR-SFR3-005 (references/database/Current/sfr3_tables.sql).</summary>
public static class Sfr3Indexes
{
	public const string MetricsCurrent = "UX_PerformanceMetrics_Current_SystemName_Period_Cadence";
	public const string AggregatesCurrent = "UX_ScorecardAggregates_Current_SystemName_Month_Cadence";
}
