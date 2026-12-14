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

/// <summary>A batch with its row issues (<c>ErrorsJson</c>), as the import answers it and <c>GET imports/{id}</c> shows it.</summary>
public sealed record Sfr3ImportBatchDetailDto : Sfr3ImportBatchDto
{
	public IReadOnlyList<Sfr3ImportIssueDto> Issues { get; init; } = [];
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
