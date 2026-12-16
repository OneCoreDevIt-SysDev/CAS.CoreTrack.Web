using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Application.Tests.Scorecard;
using CAS.CoreTrack.Infrastructure.Persistence.UnitOfWork;
using CAS.CoreTrack.Infrastructure.Sfr3;
using ClosedXML.Excel;
using Microsoft.Extensions.DependencyInjection;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>
/// <see cref="ScorecardDb"/> (real CurrentApplicationDbContext model, unit of work, audit interceptor; fake caller and
/// clock) plus <c>sfr3.ImportBatches</c> and the two FILTERED unique indexes of references/database/Current/sfr3_tables.sql
/// (one current copy per person + period + cadence, BR-SFR3-005), so a flip that inserted before it retired would fail
/// here as it would on SQL Server. The index columns are NOCASE, as the SQL Server collation is case-insensitive. The
/// real ClosedXML <see cref="Sfr3FileParser"/> reads the workbooks the tests build.
/// </summary>
public sealed class Sfr3Db : IDisposable
{
	public const string MetricsIndex = "UX_PerformanceMetrics_Current_SystemName_Period_Cadence";
	public const string AggregatesIndex = "UX_ScorecardAggregates_Current_SystemName_Month_Cadence";

	// Roster people for the name matching (BR-SFR3-004), on top of ScorecardDb's org chart.
	public const int Jane = 30, Retired = 31, TwinA = 32, TwinB = 33, Linkable = 34;

	/// <param name="configure">Extra registrations after the defaults (e.g. a failing IEmployeeDirectory).</param>
	public Sfr3Db(Action<IServiceCollection>? configure = null)
	{
		Db = new ScorecardDb(services =>
		{
			services.AddSingleton<ISfr3FileParser, Sfr3FileParser>();
			// The real unit of work, with a hook that runs just before the next transaction opens (a race, deterministically).
			services.AddScoped<IUnitOfWork>(sp => new RacingUnitOfWork(ActivatorUtilities.CreateInstance<UnitOfWork>(sp), this));
			configure?.Invoke(services);
		});
		Db.Exec($"""
			CREATE TABLE sfr3.ImportBatches (ImportBatchId INTEGER PRIMARY KEY AUTOINCREMENT,
				ImportType TEXT NOT NULL CHECK (ImportType IN ('SCORECARD_AGGREGATES', 'PERFORMANCE_METRICS')),
				FileName TEXT NOT NULL, RowsRead INTEGER NOT NULL DEFAULT 0, RowsImported INTEGER NOT NULL DEFAULT 0,
				RowsUpdated INTEGER NOT NULL DEFAULT 0, RowsUnmatched INTEGER NOT NULL DEFAULT 0,
				RowsRejected INTEGER NOT NULL DEFAULT 0, ErrorsJson TEXT, ImportedBy INTEGER NOT NULL, ImportedAt TEXT NOT NULL);
			CREATE UNIQUE INDEX sfr3.{MetricsIndex} ON PerformanceMetrics
				(SystemName COLLATE NOCASE, StartOfPeriod, Cadence COLLATE NOCASE) WHERE IsCurrent = 1;
			CREATE UNIQUE INDEX sfr3.{AggregatesIndex} ON ScorecardAggregates
				(SystemName COLLATE NOCASE, Month, ScorecardCadence COLLATE NOCASE) WHERE IsCurrent = 1;
			""");

		RosterName(Jane, "Jane Doe");
		RosterName(Retired, "Retired Person", active: false);
		RosterName(TwinA, "Twin Name");
		RosterName(TwinB, " twin NAME ");
		RosterName(Linkable, "Linkable Person");
	}

	public ScorecardDb Db { get; }

	/// <summary>
	/// Runs once, just before the next <c>ExecuteInTransactionAsync</c> opens its transaction: another import committing
	/// between this import's read of the current copies and its own transaction.
	/// </summary>
	public Action? BeforeNextTransaction { get; set; }

	private sealed class RacingUnitOfWork(IUnitOfWork inner, Sfr3Db owner) : IUnitOfWork
	{
		public IGenericRepository<T> Repository<T>() where T : class => inner.Repository<T>();

		public IUserAccessRepository UserAccess => inner.UserAccess;

		public Task<int> SaveChangesAsync(CancellationToken ct = default) => inner.SaveChangesAsync(ct);

		public void DiscardChanges() => inner.DiscardChanges();

		public Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken ct = default)
		{
			if (owner.BeforeNextTransaction is { } race)
			{
				owner.BeforeNextTransaction = null;
				race();
			}
			return inner.ExecuteInTransactionAsync(action, ct);
		}
	}

	/// <summary>An app.EmployeeRosters row with this system name (on RosterAlpha).</summary>
	public void RosterName(int employeeId, string systemName, bool active = true) =>
		Db.Exec("INSERT INTO app.EmployeeRosters (EmployeeId, EmployeeName, EmployeeSystemName, TeamId, TeamLeadId, IsActive, CreatedBy) " +
			$"VALUES ({employeeId}, 'Person {employeeId}', '{systemName}', {ScorecardDb.RosterAlpha}, {ScorecardDb.TlA}, {(active ? 1 : 0)}, 1)");

	public async Task<T> Imports<T>(int caller, Func<ISfr3ImportService, Task<T>> call, params string[] codes)
	{
		await using var request = Db.Request(caller, codes);
		return await call(request.ServiceProvider.GetRequiredService<ISfr3ImportService>());
	}

	public async Task<T> Rows<T>(int caller, Func<ISfr3RowService, Task<T>> call, params string[] codes)
	{
		await using var request = Db.Request(caller, codes);
		return await call(request.ServiceProvider.GetRequiredService<ISfr3RowService>());
	}

	public Task<Sfr3ImportBatchDetailDto> ImportAggregatesAsync(FileUpload file, int caller = ScorecardDb.Admin) =>
		Imports(caller, async s => (await s.ImportAggregatesAsync(file)).Data!);

	public Task<Sfr3ImportBatchDetailDto> ImportMetricsAsync(FileUpload file, int caller = ScorecardDb.Admin) =>
		Imports(caller, async s => (await s.ImportMetricsAsync(file)).Data!);

	public long Count(string table, string where = "1 = 1") => Db.Scalar($"SELECT COUNT(*) FROM sfr3.{table} WHERE {where}");

	public string? Text(string sql) => Db.Text(sql);

	public void Dispose() => Db.Dispose();
}

/// <summary>Builds real .xlsx uploads with ClosedXML: a header row, then one row per array (string, number, date or null).</summary>
public static class Sfr3Xlsx
{
	public static readonly string[] MetricsHeaders =
		["NAME", "START_OF_PERIOD", "CADENCE", "TEAM", "PERFORMANCE_SCORE", "SUB_TEAM", "NOTES"];

	public static readonly string[] AggregatesHeaders =
		["NAME", "MONTH", "TEAM", "SCORECARD_CADENCE", "PERFORMANCE_SCORE", "SUB_TEAM", "COLOR"];

	/// <summary>One aggregate row in <see cref="AggregatesHeaders"/> order.</summary>
	public static object?[] Aggregate(string name, string month, object? score, string cadence = "Monthly",
		string team = "Alpha", string? subTeam = "A1", string? color = "green") =>
		[name, Date(month), team, cadence, score, subTeam, color];

	/// <summary>One metric row in <see cref="MetricsHeaders"/> order.</summary>
	public static object?[] Metric(string name, object? startOfPeriod, object? score, string cadence = "Weekly",
		string? team = "Alpha", string? subTeam = "A1", string? notes = "PPH: 12.0") =>
		[name, startOfPeriod is string s && IsIsoDate(s) ? Date(s) : startOfPeriod, cadence, team, score, subTeam, notes];

	private static bool IsIsoDate(string text) =>
		DateTime.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
			System.Globalization.DateTimeStyles.None, out _);

	public static DateTime Date(string isoDate) => DateTime.Parse(isoDate, System.Globalization.CultureInfo.InvariantCulture);

	public static FileUpload Aggregates(params object?[][] rows) => Upload("aggregates.xlsx", AggregatesHeaders, rows);

	public static FileUpload Metrics(params object?[][] rows) => Upload("metrics.xlsx", MetricsHeaders, rows);

	public static FileUpload Upload(string fileName, string[] headers, params object?[][] rows) =>
		new(fileName, () => new MemoryStream(Bytes(headers, rows)));

	public static byte[] Bytes(string[] headers, params object?[][] rows) =>
		BytesAt(headers, rows.Select((cells, i) => (i + 2, cells)).ToArray());

	/// <summary>Like <see cref="Bytes"/>, but each row at its own sheet row number (rows in between stay empty).</summary>
	public static byte[] BytesAt(string[] headers, params (int SheetRow, object?[] Cells)[] rows)
	{
		using var workbook = new XLWorkbook();
		var sheet = workbook.AddWorksheet("Sheet1");
		for (var c = 0; c < headers.Length; c++) sheet.Cell(1, c + 1).Value = headers[c];
		foreach (var (sheetRow, cells) in rows)
			for (var c = 0; c < cells.Length; c++)
				sheet.Cell(sheetRow, c + 1).Value = cells[c] switch
				{
					null => Blank.Value,
					string text => text,
					DateTime date => date,
					decimal number => (double)number,
					int number => number,
					double number => number,
					var other => other.ToString()
				};
		using var stream = new MemoryStream();
		workbook.SaveAs(stream);
		return stream.ToArray();
	}

	/// <summary>The first worksheet's part in the packages <see cref="Bytes"/> writes.</summary>
	public const string SheetPart = "xl/worksheets/sheet1.xml";

	/// <summary>A copy of the package with one part's text rewritten (crafted workbooks: formulas, no dimension, ...).</summary>
	public static byte[] RewritePart(byte[] package, string part, Func<string, string> edit)
	{
		using var stream = new MemoryStream();
		stream.Write(package);
		using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
		{
			var entry = zip.GetEntry(part) ?? throw new InvalidOperationException($"No part {part}.");
			string text;
			using (var reader = new StreamReader(entry.Open())) text = reader.ReadToEnd();
			entry.Delete();
			using var writer = new StreamWriter(zip.CreateEntry(part).Open());
			writer.Write(edit(text));
		}
		return stream.ToArray();
	}

	/// <summary>
	/// A copy of the package whose <paramref name="part"/> DECLARES <paramref name="declared"/> uncompressed bytes (local
	/// header and central directory) while its data still inflates to the real size: a zip bomb that understates its size.
	/// </summary>
	public static byte[] UnderstatePart(byte[] package, string part, uint declared)
	{
		var bytes = (byte[])package.Clone();
		var name = System.Text.Encoding.UTF8.GetBytes(part);
		var patched = 0;
		for (var i = 0; i + 46 <= bytes.Length; i++)
		{
			if (BitConverter.ToUInt32(bytes, i) != 0x02014B50) continue; // central directory file header
			var nameLength = BitConverter.ToUInt16(bytes, i + 28);
			if (!bytes.AsSpan(i + 46, nameLength).SequenceEqual(name)) continue;
			BitConverter.TryWriteBytes(bytes.AsSpan(i + 24), declared);
			var local = (int)BitConverter.ToUInt32(bytes, i + 42);
			BitConverter.TryWriteBytes(bytes.AsSpan(local + 22), declared);
			patched++;
		}
		return patched == 1 ? bytes : throw new InvalidOperationException($"Found {patched} entries named {part}.");
	}
}
