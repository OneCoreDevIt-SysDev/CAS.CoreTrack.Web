using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Shared.Roster;

/// <summary>
/// The Department, Business Unit and Employee pickers of the record modules, built from the Team Roster
/// (ADR 0011) and limited to the employees the caller's record scope reaches (ADR 0006).
/// </summary>
public interface IRosterPickerService
{
	/// <summary>The departments of the roster teams that hold someone the caller reaches (never the caller, BR-ACC-004).</summary>
	Task<ApiResponse<List<DropDownDto>>> GetDepartmentsAsync(ScopePolicy policy, CancellationToken ct = default);

	/// <summary>The active roster teams in the department that hold someone the caller reaches.</summary>
	Task<ApiResponse<List<DropDownDto>>> GetBusinessUnitsAsync(ScopePolicy policy, int departmentId, CancellationToken ct = default);

	/// <summary>The employees on the roster team the caller reaches, never the caller (BR-ACC-004).</summary>
	Task<ApiResponse<List<DropDownDto>>> GetEmployeesAsync(ScopePolicy policy, int departmentId, int businessUnitId, CancellationToken ct = default);

	/// <summary>
	/// Those of <paramref name="businessUnitIds"/> that <see cref="GetBusinessUnitsAsync"/> offers the caller under the
	/// team's own department (an active roster team with a department, holding someone the caller reaches who is not the
	/// caller): the server-side check of a submitted Business Unit, so a direct API call gets no more than the picker.
	/// </summary>
	Task<IReadOnlySet<int>> OfferedBusinessUnitIdsAsync(ScopePolicy policy, IReadOnlyCollection<int> businessUnitIds, CancellationToken ct = default);
}
