namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The <c>evr.*</c> permission codes, spelled as seeded in references/database/Sql/App_Menus_And_Grants.sql (BR-EVR-001).
/// The controllers' <c>[HasPermission]</c> and the client's <c>&lt;Can&gt;</c> use these exact strings.
/// </summary>
public static class EvrPermissions
{
	/// <summary>Admin, OM, BPM, DL, STL, TL, Agent: read the Tracker, Trainee Detail, Violation Reports, Certification Summary, rosters and rule sets.</summary>
	public const string View = "evr.view";

	/// <summary>Admin, OM, BPM: add, remove (Excluded) and extend a trainee.</summary>
	public const string Enrol = "evr.enrol";

	/// <summary>Admin, OM, BPM: run detection and read the runs.</summary>
	public const string Detect = "evr.detect";

	/// <summary>Admin, OM, BPM: raise a manual EVR, override, regenerate the memo, signing requests, mark reviewed.</summary>
	public const string Edit = "evr.edit";

	/// <summary>Admin, OM, BPM: approve, issue, revert and cancel.</summary>
	public const string Approve = "evr.approve";

	/// <summary>Admin, DL, STL, TL: EVR notes and trainee remarks (OM and BPM: open question (f)).</summary>
	public const string Note = "evr.note";

	/// <summary>Admin, DL, STL, TL: Team Violation Reports.</summary>
	public const string Team = "evr.team";

	/// <summary>Admin, OM, BPM: Team Roster teams and assignments (BR-EVR-007).</summary>
	public const string Roster = "evr.roster";

	/// <summary>Admin only: a new rule set version; recompute a certification summary.</summary>
	public const string Settings = "evr.settings";

	/// <summary>Every type but HR: My EVRs, the sign page, signing as head or trainee.</summary>
	public const string Acknowledge = "evr.acknowledge";
}
