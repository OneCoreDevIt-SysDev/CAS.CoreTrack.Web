namespace CAS.CoreTrack.Application.Features.Evr;

// Requests and responses of the Roster and Team Roster API (Plan 09 Task 2d, BR-EVR-007). Shapes follow the old portal's
// Core/Models/Dtos/EvrAttendance/RosterDtos.cs and TeamRosterDtos.cs with the schema's names (TeamId / TeamName,
// EmployeeRosterId) of the shared app.RosterTeams and app.EmployeeRosters (ADR 0011). Every "team" here is a Team Roster
// team (the Business Unit), never the HRIS team. Employee ids are HRIS ids (ADR 0010).

// ---- Roster page (view only) -------------------------------------------------------------------------------------

/// <summary>The Roster page filters (old RosterFilterDto). <see cref="TeamId"/> is a Team Roster team; <see cref="DepartmentId"/> the HRIS department.</summary>
public sealed record EvrRosterFilter
{
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }

	/// <summary>Part of the name ("First Last") or of the EID.</summary>
	public string? Search { get; init; }
}

/// <summary>One active operations employee on the Roster page (old RosterRowDto, RosterTable columns).</summary>
public sealed record EvrRosterRowDto
{
	public int EmployeeId { get; init; }
	public string? Eid { get; init; }

	/// <summary>"First Last".</summary>
	public string Name { get; init; } = string.Empty;

	/// <summary>"Last, First": the page's default sort key.</summary>
	public string SortName { get; init; } = string.Empty;
	public string? Position { get; init; }
	public int? DepartmentId { get; init; }
	public string? DepartmentName { get; init; }

	/// <summary>The employee's current Team Roster team (ADR 0011 section 6); null when not rostered.</summary>
	public int? TeamId { get; init; }
	public string? TeamName { get; init; }
	public DateOnly DateHired { get; init; }

	/// <summary>Null when HRIS holds a placeholder (old RosterRules.DisplayRegularizationDate).</summary>
	public DateOnly? RegularizationDate { get; init; }
}

// ---- Team Roster: teams ------------------------------------------------------------------------------------------

/// <summary>An active Team Roster team (old RosterTeamDto).</summary>
public sealed record EvrRosterTeamDto
{
	public int TeamId { get; init; }
	public string TeamName { get; init; } = string.Empty;
	public int? DepartmentId { get; init; }
	public string? DepartmentName { get; init; }

	/// <summary>The lead of every member whose own team lead is empty (BR-ACC-001 effective lead).</summary>
	public int? DefaultTeamLeadId { get; init; }
	public string? DefaultTeamLeadName { get; init; }

	/// <summary>Active assignments on the team (what blocks a delete).</summary>
	public int MemberCount { get; init; }
}

/// <summary>Add or edit a team (old SaveRosterTeamDto). The name is trimmed.</summary>
public sealed record SaveEvrRosterTeamRequest
{
	public string? TeamName { get; init; }
	public int? DepartmentId { get; init; }
	public int? DefaultTeamLeadId { get; init; }
}

// ---- Team Roster: assignments ------------------------------------------------------------------------------------

/// <summary>The Employees tab filters (old EmployeeRosterFilterDto, plus <see cref="Unassigned"/>, the old client's "Unassigned" team option).</summary>
public sealed record EvrEmployeeRosterFilter
{
	/// <summary>The employee's HRIS department.</summary>
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }

	/// <summary>The assignment's own team lead (not the team default), as the old filter.</summary>
	public int? TeamLeadId { get; init; }

	/// <summary>True: only employees with no active assignment.</summary>
	public bool? Unassigned { get; init; }

	/// <summary>Part of the employee, department, team, team lead or position name.</summary>
	public string? Search { get; init; }
}

/// <summary>
/// One employee on the Employees tab and their assignment (old EmployeeRosterDto): every active operations employee,
/// assigned or not (<see cref="EmployeeRosterId"/> null), plus anyone else holding an active assignment so it can still
/// be edited or removed.
/// </summary>
public sealed record EvrEmployeeRosterDto
{
	/// <summary>The active app.EmployeeRosters row; null when the employee is not assigned.</summary>
	public int? EmployeeRosterId { get; init; }
	public int EmployeeId { get; init; }
	public string EmployeeName { get; init; } = string.Empty;
	public string? Position { get; init; }
	public int? DepartmentId { get; init; }
	public string? DepartmentName { get; init; }

	/// <summary>False when HRIS has the employee inactive (or not at all) but an assignment is still active.</summary>
	public bool IsActiveEmployee { get; init; }
	public int? TeamId { get; init; }
	public string? TeamName { get; init; }

	/// <summary>The assignment's own team lead, null when the team default applies.</summary>
	public int? TeamLeadId { get; init; }
	public string? TeamLeadName { get; init; }

	/// <summary>Who reaches this employee as their team lead: <c>TeamLeadId ?? DefaultTeamLeadId</c> (BR-ACC-001).</summary>
	public int? EffectiveTeamLeadId { get; init; }
	public string? EffectiveTeamLeadName { get; init; }
}

/// <summary>Assign an employee to a team (old SaveEmployeeRosterDto).</summary>
public sealed record AssignEvrEmployeeRosterRequest
{
	public int EmployeeId { get; init; }
	public int TeamId { get; init; }

	/// <summary>Null: the team's default lead is the effective lead.</summary>
	public int? TeamLeadId { get; init; }
}

/// <summary>Edit an assignment: the team and team lead only (BR-EVR-007).</summary>
public sealed record UpdateEvrEmployeeRosterRequest
{
	/// <summary>Ignored: the employee of an assignment is fixed (old EmployeeRosterService.cs:109-110).</summary>
	public int? EmployeeId { get; init; }
	public int TeamId { get; init; }
	public int? TeamLeadId { get; init; }
}
