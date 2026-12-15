using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// One <c>sfr3.ImportBatches</c> row (BR-SFR3-006). Count definitions (docs/modules/sfr3-analytics.md, "Import counts"):
/// <list type="bullet">
/// <item><see cref="RowsRead"/>: data rows under the header that are not fully blank (= imported + rejected).</item>
/// <item><see cref="RowsImported"/>: rows inserted by this batch, new or replacing (all with IsCurrent = 1).</item>
/// <item><see cref="RowsUpdated"/>: of those, rows that replaced a current copy (that copy now IsCurrent = 0).</item>
/// <item><see cref="RowsUnmatched"/>: of those, rows stored with no employee id (no or ambiguous roster match).</item>
/// <item><see cref="RowsRejected"/>: rows not imported (a failed check, or an earlier duplicate in the same file).</item>
/// </list>
/// </summary>
public record Sfr3ImportBatchDto
{
	public int Id { get; init; }

	/// <summary><c>PERFORMANCE_METRICS</c> or <c>SCORECARD_AGGREGATES</c> (Sfr3ImportTypes).</summary>
	public string ImportType { get; init; } = string.Empty;
	public string FileName { get; init; } = string.Empty;
	public int RowsRead { get; init; }
	public int RowsImported { get; init; }
	public int RowsUpdated { get; init; }
	public int RowsUnmatched { get; init; }
	public int RowsRejected { get; init; }

	/// <summary>HRIS employee id (ADR 0010).</summary>
	public int ImportedBy { get; init; }

	/// <summary>"First Last" from the employee directory, or null when HRIS does not know the id.</summary>
	public string? ImportedByName { get; init; }
	public DateTime ImportedAt { get; init; }
}

/// <summary>
/// A batch with its row issues (<c>ErrorsJson</c>), as the import answers it and <c>GET imports/{id}</c> shows it. Ruling
/// R26: at most <see cref="Sfr3IssueList.MaxListed"/> issues are stored and returned (the first, in row order);
/// <see cref="IssueCount"/> and <see cref="IssueCountsByKind"/> count them all, and <c>RowsRejected</c> stays the true
/// count of rejected rows (BR-SFR3-006: every rejected row is counted, the first 1,000 issues are listed).
/// </summary>
public sealed record Sfr3ImportBatchDetailDto : Sfr3ImportBatchDto
{
	/// <summary>The first <see cref="Sfr3IssueList.MaxListed"/> issues, in row order.</summary>
	public IReadOnlyList<Sfr3ImportIssueDto> Issues { get; init; } = [];

	/// <summary>Every issue of the batch, listed or not.</summary>
	public int IssueCount { get; init; }

	/// <summary>Every issue of the batch by <see cref="Sfr3IssueKinds"/> (a kind with none is left out).</summary>
	public IReadOnlyDictionary<string, int> IssueCountsByKind { get; init; } = new Dictionary<string, int>();

	/// <summary>True when <see cref="IssueCount"/> is more than <see cref="Issues"/> holds.</summary>
	public bool IssuesTruncated { get; init; }
}

/// <summary>
/// What <c>ErrorsJson</c> stores (camelCase JSON): <c>{ total, truncated, countsByKind, issues }</c>, the issues capped at
/// <see cref="MaxListed"/> (ruling R26). A batch written before the cap holds a bare JSON array of issues; it reads as
/// a list of that array (see <see cref="Sfr3ImportService"/>).
/// </summary>
public sealed record Sfr3IssueList
{
	public const int MaxListed = 1_000;

	public int Total { get; init; }
	public bool Truncated { get; init; }
	public IReadOnlyDictionary<string, int> CountsByKind { get; init; } = new Dictionary<string, int>();
	public IReadOnlyList<Sfr3ImportIssueDto> Issues { get; init; } = [];

	/// <summary>All the issues counted, the first <see cref="MaxListed"/> kept (in the order given).</summary>
	public static Sfr3IssueList Of(IReadOnlyCollection<Sfr3ImportIssueDto> issues) => new()
	{
		Total = issues.Count,
		Truncated = issues.Count > MaxListed,
		CountsByKind = issues.GroupBy(i => i.Kind, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal),
		Issues = issues.Take(MaxListed).ToList()
	};
}

/// <summary>The kinds of <see cref="Sfr3ImportIssueDto"/>.</summary>
public static class Sfr3IssueKinds
{
	/// <summary>The row failed a check and was not imported (counted in RowsRejected). BR-SFR3-006.</summary>
	public const string Rejected = "Rejected";

	/// <summary>An earlier row with the same name, period and cadence as a later row of the same file; not imported (counted in RowsRejected).</summary>
	public const string Duplicate = "Duplicate";

	/// <summary>Imported, but its NAME matches two or more employees on the active Team Roster, so it has no employee id (BR-SFR3-004, R11).</summary>
	public const string Ambiguous = "Ambiguous";
}

/// <summary>
/// One entry of a batch's <c>ErrorsJson</c> (stored as a JSON array of these, camelCase). <see cref="Row"/> is the
/// spreadsheet row number as Excel shows it; <see cref="Field"/> the column header (e.g. <c>START_OF_PERIOD</c>).
/// </summary>
public sealed record Sfr3ImportIssueDto
{
	public int Row { get; init; }
	public string Field { get; init; } = string.Empty;
	public string Message { get; init; } = string.Empty;

	/// <summary>One of <see cref="Sfr3IssueKinds"/>.</summary>
	public string Kind { get; init; } = string.Empty;
}

/// <summary><c>GET api/sfr3/imports</c>: paged, newest first by default; optional type filter.</summary>
public sealed class Sfr3ImportBatchTableRequest : DataTableRequest
{
	public Sfr3ImportBatchTableRequest()
	{
		SortColumn = nameof(Sfr3ImportBatchDto.ImportedAt);
		SortDirection = "desc";
	}

	/// <summary><c>PERFORMANCE_METRICS</c> or <c>SCORECARD_AGGREGATES</c>; null = both.</summary>
	public string? ImportType { get; set; }
}
