using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;

namespace CAS.CoreTrack.Application.Common.Access;

/// <summary>The record-scope policies, one per RBAC matrix (ADR 0006): employee records, Performance Evaluation,
/// Policies, SFR3 and Trainee Attendance (EVR).</summary>
public static class ScopePolicies
{
	/// <summary>
	/// Scorecard, Performance Evaluation, Coaching, PIP and OVR (business-rules-reference §0,
	/// RBAC matrix of 2026-10-14; BR-ACC-001…006, BR-SIG-002).
	/// </summary>
	public static readonly ScopePolicy EmployeeRecord = new()
	{
		// BR-ACC-001: STL reach is own team + sub-team, decided by Ralph 2026-11-20.
		Reach = new Dictionary<string, RecordReach>
		{
			[Admin] = RecordReach.All,
			[OperationsManager] = RecordReach.All,
			[BusinessProcessManager] = RecordReach.All,
			// Decision #2 = D2 (BR-PEV-011): HR sees SFR3 Performance Evaluation only, so HR reaches no
			// record in the other modules (an HR-list email beside a TL grant must not open them). Widen to
			// RecordReach.All if decision #2 is answered "all modules" (the RBAC matrix's HR row).
			[HrPersonnel] = RecordReach.None,
			[DepartmentLead] = RecordReach.Department,
			[SeniorTeamLead] = RecordReach.TeamAndSubTeam,
			[TeamLead] = RecordReach.Team,
			[Agent] = RecordReach.Own
		},
		// BR-ACC-001: HR Personnel is read-only wherever it reaches.
		ReadOnlyTypes = ScopePolicy.Types(HrPersonnel),
		// BR-ACC-003
		SeniorStaffOverlay = true,
		// BR-ACC-004
		NoSelfRecords = true,
		// BR-ACC-010
		RequiresRosteredSubject = true,
		// BR-ACC-001: create is Admin, OM, BPM, DL, STL and TL.
		CreateTypes = ScopePolicy.Types(Admin, OperationsManager, BusinessProcessManager,
			DepartmentLead, SeniorTeamLead, TeamLead),
		// BR-SIG-002: edit any until signed / own until signed.
		EditUntilSignedTypes = ScopePolicy.Types(Admin, OperationsManager, BusinessProcessManager),
		EditOwnUntilSignedTypes = ScopePolicy.Types(DepartmentLead, SeniorTeamLead, TeamLead),
		// BR-SIG-002: delete any even signed / own unsigned only.
		DeleteSignedTypes = ScopePolicy.Types(Admin, OperationsManager, BusinessProcessManager),
		DeleteOwnUnsignedTypes = ScopePolicy.Types(DepartmentLead, SeniorTeamLead, TeamLead)
	};

	/// <summary>
	/// Performance Evaluation: <see cref="EmployeeRecord"/>'s matrix, except that HR Personnel reaches
	/// all evaluations whose STORED department is SFR3-mapped (BR-PEV-011; decision #2 / design D2),
	/// read-only, Pending included (decision #5). Both halves are set here explicitly, not inherited
	/// from EmployeeRecord's HR entry. One policy with the HR narrowing inside (the plan's
	/// <c>PerformanceEvaluationHr</c>): a real HR_PERSONNEL holder, an HR-list email and an Admin
	/// previewing HR all hold the same code, so they all get it. Lists must name the department column
	/// (<c>ApplyAsync(query, policy, e =&gt; e.EmployeeId, e =&gt; e.DepartmentId)</c>).
	/// </summary>
	public static readonly ScopePolicy PerformanceEvaluation = EmployeeRecord with
	{
		// BR-PEV-011: HR reaches every SFR3 evaluation (the overlay does not hide senior staff from HR)...
		Reach = new Dictionary<string, RecordReach>(EmployeeRecord.Reach, StringComparer.OrdinalIgnoreCase)
		{
			[HrPersonnel] = RecordReach.All
		},
		// ...narrowed to the stored department being in the SFR3-metrics set.
		DepartmentLimits = new Dictionary<string, RecordDepartmentSet>
		{
			// BR-PEV-011: HR sees SFR3 evaluations only.
			[HrPersonnel] = RecordDepartmentSet.Sfr3Metrics
		}
	};

	/// <summary>
	/// Policies (Plan 06 ruling R1, BR-POL-001): which EMPLOYEES' acknowledgements a caller may count and list, for the
	/// Policy acknowledgement tile (BR-ACC-009) and Recent activity (BR-ACC-008), and (final fix wave, security audit M2)
	/// which employees' rows, figures, copies and copy signatures a Department Lead reaches on a document they manage. The documents a caller manages or is
	/// assigned are decided by the Policies feature itself (<c>PolicyAccess</c>), not here. No senior-staff overlay
	/// (an acknowledgement of a company policy is not a performance record, BR-ACC-003 does not apply), no self-record
	/// rule, and no write rights: nothing in Policies edits or signs through the record scope.
	/// </summary>
	public static readonly ScopePolicy Policy = new()
	{
		Reach = new Dictionary<string, RecordReach>
		{
			[Admin] = RecordReach.All,
			[OperationsManager] = RecordReach.All,
			[BusinessProcessManager] = RecordReach.All,
			// Decision #2 = D2: HR holds no policy.* grant. Widen to All with open question (am).
			[HrPersonnel] = RecordReach.None,
			[DepartmentLead] = RecordReach.Department,
			[SeniorTeamLead] = RecordReach.TeamAndSubTeam,
			[TeamLead] = RecordReach.Team,
			[Agent] = RecordReach.Own
		}
	};

	/// <summary>
	/// SFR3 Analytics (Plan 08 ruling R1, BR-SFR3-001): the module is management data for the whole campaign, so it is all
	/// or nothing per access type. Admin, OM and BPM reach every imported row; everyone else reaches none and gets 403
	/// even with a mis-granted <c>sfr3.*</c> code (<c>Sfr3Access</c>). They see SFR3 scores only inside the Scorecard and
	/// Performance Evaluation records they can open (BR-SCR-003, BR-PEV-011). No overlay, no self rule, no write types:
	/// imported rows are never edited (BR-SFR3-007), and import / link are gated by <c>sfr3.create</c>.
	/// </summary>
	public static readonly ScopePolicy Sfr3 = new()
	{
		Reach = new Dictionary<string, RecordReach>
		{
			[Admin] = RecordReach.All,
			[OperationsManager] = RecordReach.All,
			[BusinessProcessManager] = RecordReach.All,
			[HrPersonnel] = RecordReach.None,
			[DepartmentLead] = RecordReach.None,
			[SeniorTeamLead] = RecordReach.None,
			[TeamLead] = RecordReach.None,
			[Agent] = RecordReach.None
		}
	};

	/// <summary>
	/// Trainee Attendance (Plan 09 ruling R7, BR-EVR-001): which trainees (enrolments, level events, certification
	/// summaries) and EVRs a caller reaches. The subject is the trainee (<c>EmployeeId</c>). WHAT a caller may do is
	/// decided by the action permission first (<c>evr.*</c>, 403 when missing); this policy then answers 404 for a record
	/// outside the caller's reach, refuses every write by a read-only type and refuses any action about yourself (409).
	/// Writes go through <c>EnsureCanEditAsync</c> (the EVR "edit" types are every type that holds an <c>evr.*</c> write
	/// grant; the permission picks the action). No senior-staff overlay: BR-EVR-001 has none, and trainees are not
	/// senior staff. No delete types: nothing in the module is deleted (BR-EVR-008). An Agent reaches only themselves;
	/// which of their own records they see (Issued and Signed EVRs only, no Tracker row) is the services' rule
	/// (open question (bt)).
	/// </summary>
	public static readonly ScopePolicy Evr = new()
	{
		Reach = new Dictionary<string, RecordReach>
		{
			// BR-EVR-001: Admin, OM and BPM reach every trainee and EVR (OM and BPM every department, open question (bn)).
			[Admin] = RecordReach.All,
			[OperationsManager] = RecordReach.All,
			[BusinessProcessManager] = RecordReach.All,
			// BR-EVR-001 / R7 say HR reaches all, view only (open question (bm)). Decision #2 = D2 gives HR no evr.* grant,
			// and SEC M2 (ScopePolicyTests) keeps HR at None outside Performance Evaluation: every HR-list login holds
			// HR_PERSONNEL, so All here would open every trainee to an HR-list TL. Widen to RecordReach.All together with
			// the grant and that test when (bm) is answered; HR stays read-only (ReadOnlyTypes below) either way.
			[HrPersonnel] = RecordReach.None,
			// BR-EVR-001 / R13 (bv): "their team" is the Team Roster team reach (effective lead), not the HRIS team. The
			// old module treated Department Lead, STL and TL alike as one team (EvrAccess.cs:27, 43-44).
			[DepartmentLead] = RecordReach.Team,
			[SeniorTeamLead] = RecordReach.Team,
			[TeamLead] = RecordReach.Team,
			// BR-EVR-001: an Agent reaches EVRs about themselves only.
			[Agent] = RecordReach.Own
		},
		// BR-EVR-001: HR Personnel is view only wherever it reaches.
		ReadOnlyTypes = ScopePolicy.Types(HrPersonnel),
		// BR-ACC-004: nobody enrols, removes, extends, remarks on or acts as approver or head on their own record.
		NoSelfRecords = true,
		// BR-EVR-001: only evr.enrol holders (Admin, OM, BPM) add a trainee.
		CreateTypes = ScopePolicy.Types(Admin, OperationsManager, BusinessProcessManager),
		// BR-EVR-001: every type with an evr.* write grant on a trainee or EVR it reaches (evr.enrol / detect / edit /
		// approve: Admin, OM, BPM; evr.note / evr.team: Admin, DL, STL, TL). The grant decides the action.
		EditUntilSignedTypes = ScopePolicy.Types(Admin, OperationsManager, BusinessProcessManager,
			DepartmentLead, SeniorTeamLead, TeamLead)
	};
}
