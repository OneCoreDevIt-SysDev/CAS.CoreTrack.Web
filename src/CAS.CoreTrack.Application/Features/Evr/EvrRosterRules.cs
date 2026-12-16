namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Roster and Team Roster rules (BR-EVR-007), ported from the old portal's Core/Helpers/EvrAttendance/RosterRules.cs
/// and TeamRosterRules.cs. The messages are the old portal's; a referential guard is a 409 in CoreTrack (CONVENTIONS:
/// "a create or update naming a missing or inactive foreign key answers 409, not 400").
/// </summary>
public static class EvrRosterRules
{
	/// <summary>app.RosterTeams.TeamName is NVARCHAR(100) (TeamRosterRules.cs:14).</summary>
	public const int MaxTeamNameLength = 100;

	public const string TeamNameRequired = "Team name is required.";
	public const string TeamNameTooLong = "Team name must be 100 characters or fewer.";
	public const string TeamNameRace = "A team with that name already exists.";
	public const string EmployeeRequired = "Employee is required.";
	public const string TeamRequired = "Team is required.";
	public const string OwnTeamLead = "An employee cannot be their own team lead.";
	public const string TeamMissing = "The selected team does not exist or has been deleted.";
	public const string AlreadyAssigned = "This employee is already assigned to a team. Edit their existing assignment instead.";

	// NEW in CoreTrack (no old check): the ids that decide team reach must name real, active people and departments.
	public const string EmployeeNotEligible = "Only active operations employees can be assigned to a team.";
	public const string TeamLeadNotActive = "The selected team lead is not an active employee.";
	public const string DepartmentMissing = "The selected department does not exist or is inactive.";

	/// <summary>The unique indexes of references/database/Current/app_tables.sql that back the 409s.</summary>
	public const string TeamNameIndex = "UX_RosterTeams_TeamName_Active";
	public const string EmployeeIndex = "UX_EmployeeRosters_EmployeeId_Active";

	private static readonly DateOnly EarliestRegularization = new(1900, 1, 2);

	/// <summary>Trimmed name (TeamRosterRules.cs:8).</summary>
	public static string NormalizeName(string? name) => (name ?? string.Empty).Trim();

	/// <summary>BR-EVR-007: 409 text for an active team of the same name (TeamRosterRules.cs:15).</summary>
	public static string TeamNameTaken(string name) => $"A team named \"{name}\" already exists.";

	/// <summary>BR-EVR-007: a team with active members is not deleted (TeamRosterRules.cs:19-22).</summary>
	public static string? DeleteBlocker(int activeMemberCount) =>
		activeMemberCount > 0
			? $"This team still has {activeMemberCount} member(s). Move or remove them before deleting the team."
			: null;

	/// <summary>
	/// HRIS stores a placeholder RegularizationDate for an employee not yet regular; only a plausible date is shown
	/// (RosterRules.cs:9-14): none before 1900-01-02 and none before the hire date.
	/// </summary>
	public static DateOnly? DisplayRegularizationDate(DateOnly dateHired, DateTime? regularizationDate)
	{
		if (regularizationDate is null) return null;
		var date = DateOnly.FromDateTime(regularizationDate.Value);
		return date < EarliestRegularization || date < dateHired ? null : date;
	}
}
