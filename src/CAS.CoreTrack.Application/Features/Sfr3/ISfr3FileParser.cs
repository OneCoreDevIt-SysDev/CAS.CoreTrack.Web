using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// Reads an SFR3 export (.xlsx, first worksheet) into raw cells (ruling R5: ClosedXML, in Infrastructure, so Application
/// never sees the package). It only reads: the header check that refuses a whole file is here, every per-row rule is in
/// <see cref="Sfr3Importer"/> so it is testable without a workbook.
/// </summary>
public interface ISfr3FileParser
{
	/// <summary>
	/// The data rows under the header row. Throws <c>ValidationException</c> (400) when the content is not a readable
	/// workbook, unpacks beyond the size budget, spans more than 100,000 data rows (ruling R26), the worksheet is empty, a
	/// header is repeated, or a required column of <paramref name="layout"/> is
	/// missing (BR-SFR3-006: the message names the missing columns). Fully blank rows (every known column blank) are left
	/// out; every other row is returned, however bad. A formula is read from its stored result, never calculated (one with
	/// none is an error cell). <paramref name="ct"/> is checked per row (OperationCanceledException).
	/// </summary>
	Sfr3Sheet Read(Stream content, Sfr3FileLayout layout, CancellationToken ct = default);
}

/// <summary>
/// The columns of one SFR3 export, as the old controllers read them (BR-SFR3-006): headers are matched trimmed and
/// case-insensitively. Old portal: <c>Sfr3Controller.cs:59</c> (required) and <c>:65</c> (optional) for Performance
/// Metrics; <c>Sfr3ScorecardAggregateController.cs:49</c> (required), <c>:111, :126, :129</c> (optional) for Scorecard
/// Aggregates.
/// </summary>
public sealed record Sfr3FileLayout(
	string ImportType,
	string PeriodColumn,
	string CadenceColumn,
	IReadOnlyList<string> Required,
	IReadOnlyList<string> Optional)
{
	public const string Name = "NAME";
	public const string Team = "TEAM";
	public const string SubTeam = "SUB_TEAM";
	public const string Score = "PERFORMANCE_SCORE";
	public const string StartOfPeriod = "START_OF_PERIOD";
	public const string Cadence = "CADENCE";
	public const string Notes = "NOTES";
	public const string Month = "MONTH";
	public const string ScorecardCadence = "SCORECARD_CADENCE";
	public const string Color = "COLOR";

	/// <summary>Performance Metrics: NAME, START_OF_PERIOD, CADENCE, TEAM; optional PERFORMANCE_SCORE, SUB_TEAM, NOTES.</summary>
	public static readonly Sfr3FileLayout Metrics = new(
		Sfr3ImportTypes.PerformanceMetrics, StartOfPeriod, Cadence,
		[Name, StartOfPeriod, Cadence, Team],
		[Score, SubTeam, Notes]);

	/// <summary>Scorecard Aggregates: NAME, MONTH, TEAM, SCORECARD_CADENCE; optional PERFORMANCE_SCORE, SUB_TEAM, COLOR.</summary>
	public static readonly Sfr3FileLayout Aggregates = new(
		Sfr3ImportTypes.ScorecardAggregates, Month, ScorecardCadence,
		[Name, Month, Team, ScorecardCadence],
		[Score, SubTeam, Color]);

	/// <summary>Every column the layout reads, required first.</summary>
	public IEnumerable<string> Columns => Required.Concat(Optional);
}

/// <summary>The data rows of the first worksheet, in sheet order.</summary>
public sealed record Sfr3Sheet(IReadOnlyList<Sfr3SheetRow> Rows);

/// <summary>
/// One data row: its spreadsheet row number (as Excel shows it) and one cell per column of the layout that the file has,
/// keyed by the layout's column name (case-insensitive). An optional column the file lacks has no entry.
/// </summary>
public sealed record Sfr3SheetRow(int RowNumber, IReadOnlyDictionary<string, Sfr3Cell> Cells)
{
	public Sfr3Cell? Cell(string column) => Cells.TryGetValue(column, out var cell) ? cell : null;
}

/// <summary>What a cell held.</summary>
public enum Sfr3CellKind
{
	Blank,
	Text,
	Number,
	Date,

	/// <summary>An Excel error value (#N/A, #VALUE!) or a cell that could not be read.</summary>
	Error
}

/// <summary>
/// One cell as read: <see cref="Text"/> is always set (trimmed; a number in invariant culture, a date as yyyy-MM-dd, an
/// error as Excel shows it), <see cref="Number"/> and <see cref="Date"/> only when the cell is natively that type.
/// </summary>
public sealed record Sfr3Cell(Sfr3CellKind Kind, string Text, decimal? Number = null, DateOnly? Date = null)
{
	public static readonly Sfr3Cell Blank = new(Sfr3CellKind.Blank, string.Empty);

	public bool IsBlank => Kind == Sfr3CellKind.Blank || (Kind == Sfr3CellKind.Text && Text.Length == 0);

	public static Sfr3Cell OfText(string? text) =>
		string.IsNullOrWhiteSpace(text) ? Blank : new(Sfr3CellKind.Text, text.Trim());

	public static Sfr3Cell OfNumber(decimal number) =>
		new(Sfr3CellKind.Number, number.ToString(System.Globalization.CultureInfo.InvariantCulture), Number: number);

	public static Sfr3Cell OfDate(DateOnly date) =>
		new(Sfr3CellKind.Date, date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Date: date);

	public static Sfr3Cell OfError(string text) => new(Sfr3CellKind.Error, text);
}
