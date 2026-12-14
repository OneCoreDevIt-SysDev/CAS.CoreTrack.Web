using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The imported rows: the two read-only lists (ruling R6, BR-SFR3-007), the unmatched list and the per-row link
/// (BR-SFR3-004, ruling R11). Every method checks BR-SFR3-001 first (<see cref="Sfr3Access"/>). Nothing here edits or
/// deletes an imported row's figures (BR-SFR3-007); the link sets EmployeeId only.
/// </summary>
public interface ISfr3RowService
{
	Task<ApiResponse<DataTableResponse<Sfr3MetricRowDto>>> GetMetricsAsync(Sfr3MetricTableRequest request,
		CancellationToken ct = default);

	Task<ApiResponse<DataTableResponse<Sfr3AggregateRowDto>>> GetAggregatesAsync(Sfr3AggregateTableRequest request,
		CancellationToken ct = default);

	/// <summary>Current rows with no employee id, from both tables (or the one <c>request.Type</c> names).</summary>
	Task<ApiResponse<DataTableResponse<Sfr3UnmatchedRowDto>>> GetUnmatchedAsync(Sfr3UnmatchedTableRequest request,
		CancellationToken ct = default);

	/// <summary>Sets EmployeeId on that one current, unmatched row; never writes the roster.</summary>
	Task<ApiResponse> LinkAsync(int id, LinkSfr3RowRequest request, CancellationToken ct = default);
}
