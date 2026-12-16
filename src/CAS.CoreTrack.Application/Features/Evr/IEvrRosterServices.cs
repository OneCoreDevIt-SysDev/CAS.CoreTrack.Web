using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Roster page (old RosterService): a view-only list of active operations employees with their Team Roster team,
/// for a caller whose type reaches every trainee under <c>ScopePolicies.Evr</c>, else 403 (BR-EVR-007, ruling R27).
/// </summary>
public interface IEvrRosterService
{
	Task<ApiResponse<List<EvrRosterRowDto>>> ListAsync(EvrRosterFilter filter, CancellationToken ct = default);
}

/// <summary>
/// Team Roster teams on the shared <c>app.RosterTeams</c> (old RosterTeamService, BR-EVR-007). The roster decides team
/// reach in every module (ADR 0011), so only a caller who reaches every trainee (Admin, OM, BPM) reads or changes it;
/// anyone else is 403. A delete is soft (<c>IsActive = 0</c>).
/// </summary>
public interface IEvrRosterTeamService
{
	/// <summary>The active teams by name.</summary>
	Task<ApiResponse<List<EvrRosterTeamDto>>> GetAllAsync(CancellationToken ct = default);

	/// <summary>An active team; a deleted or unknown one is 404.</summary>
	Task<ApiResponse<EvrRosterTeamDto>> GetByIdAsync(int teamId, CancellationToken ct = default);

	/// <summary>The active HRIS departments, for the team's Department picker.</summary>
	Task<ApiResponse<List<DropDownDto>>> GetDepartmentsAsync(CancellationToken ct = default);

	Task<ApiResponse<EvrRosterTeamDto>> CreateAsync(SaveEvrRosterTeamRequest request, CancellationToken ct = default);

	Task<ApiResponse<EvrRosterTeamDto>> UpdateAsync(int teamId, SaveEvrRosterTeamRequest request, CancellationToken ct = default);

	/// <summary>Soft delete; 409 while the team has active members.</summary>
	Task<ApiResponse> DeleteAsync(int teamId, CancellationToken ct = default);
}

/// <summary>
/// Team Roster assignments on the shared <c>app.EmployeeRosters</c> (old EmployeeRosterService, BR-EVR-007): one active
/// row per employee; edit changes the team and team lead only; remove is soft. <c>EmployeeSystemName</c> (the SFR3
/// link, BR-SFR3-004) is never set anew; Assign carries the employee's own over (ruling R28). Same access as
/// <see cref="IEvrRosterTeamService"/>.
/// </summary>
public interface IEvrEmployeeRosterService
{
	/// <summary>Every active operations employee with their assignment, plus any other active assignment.</summary>
	Task<ApiResponse<List<EvrEmployeeRosterDto>>> ListAsync(EvrEmployeeRosterFilter filter, CancellationToken ct = default);

	/// <summary>An active assignment; a removed or unknown one is 404.</summary>
	Task<ApiResponse<EvrEmployeeRosterDto>> GetByIdAsync(int employeeRosterId, CancellationToken ct = default);

	/// <summary>The active HRIS employees, for the Team Lead and Default Team Lead pickers.</summary>
	Task<ApiResponse<List<DropDownDto>>> GetTeamLeadCandidatesAsync(CancellationToken ct = default);

	Task<ApiResponse<EvrEmployeeRosterDto>> AssignAsync(AssignEvrEmployeeRosterRequest request, CancellationToken ct = default);

	Task<ApiResponse<EvrEmployeeRosterDto>> UpdateAsync(int employeeRosterId, UpdateEvrEmployeeRosterRequest request, CancellationToken ct = default);

	/// <summary>Soft remove (<c>IsActive = 0</c>): the employee leaves team reach (BR-ACC-001, BR-ACC-010).</summary>
	Task<ApiResponse> RemoveAsync(int employeeRosterId, CancellationToken ct = default);
}
