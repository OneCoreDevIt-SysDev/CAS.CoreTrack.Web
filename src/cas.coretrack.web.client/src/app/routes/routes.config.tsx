export const ROUTES = {
  dashboard: "/",
  systemConfiguration: "/system-configuration",
  /** Placeholder until Plan 13 (Executive view). */
  executive: "/executive",
  /** Scorecard (Plan 02). `my-records` is fixed by DashboardModuleCatalog (Home's module row links to it). */
  scorecards: "/scorecards",
  scorecardNew: "/scorecards/new",
  scorecardMyRecords: "/scorecards/my-records",
  scorecardDetail: "/scorecards/:id",
  scorecardAcknowledge: "/scorecards/:id/acknowledge",
  /** Performance Evaluation (Plan 03). `my-records` is fixed by DashboardModuleCatalog (Home's module row links to it). */
  performanceEvaluations: "/performance-evaluations",
  performanceEvaluationNew: "/performance-evaluations/new",
  performanceEvaluationMyRecords: "/performance-evaluations/my-records",
  performanceEvaluationDetail: "/performance-evaluations/:id",
  performanceEvaluationAcknowledge: "/performance-evaluations/:id/acknowledge",
  /** Coaching (Plan 04). `my-records` is fixed by DashboardModuleCatalog (Home's module row links to it). */
  coaching: "/coaching",
  coachingNew: "/coaching/new",
  coachingMyRecords: "/coaching/my-records",
  coachingDetail: "/coaching/:id",
  coachingEdit: "/coaching/:id/edit",
  coachingAcknowledge: "/coaching/:id/acknowledge",
  /** PIP (Plan 05). `my-records` is fixed by DashboardModuleCatalog (Home's module row links to it). */
  pips: "/pips",
  pipNew: "/pips/new",
  pipMyRecords: "/pips/my-records",
  pipDetail: "/pips/:id",
  pipEdit: "/pips/:id/edit",
  pipAcknowledge: "/pips/:id/acknowledge",
  /** OVR (Plan 07). `my-records` is fixed by DashboardModuleCatalog (Home's module row links to it). */
  violationReports: "/violation-reports",
  violationReportNew: "/violation-reports/new",
  violationReportMyRecords: "/violation-reports/my-records",
  /** Admin setup (BR-OVR-006); its pages come with Plan 07 Task 4b. */
  violationReportSettings: "/violation-reports/settings",
  violationReportDetail: "/violation-reports/:id",
  violationReportEdit: "/violation-reports/:id/edit",
  violationReportAcknowledge: "/violation-reports/:id/acknowledge",
  /**
   * Policies (Plan 06, ruling R18). `my-records` is fixed by DashboardModuleCatalog (Home's module row links to it).
   * The API's shapes: the manager's Document Summary at `/:id/summary` (GET /{id}/summary), the employee page at
   * `/:id` (GET /{id}); there is no data-entry page (publishing is the dashboard's Upload dialog).
   */
  policies: "/policies",
  policyMyRecords: "/policies/my-records",
  policySummary: "/policies/:id/summary",
  policyDocument: "/policies/:id",
  /** File Manager (Plan 06): Administrators only (the server refuses others with 409). The menu row already exists. */
  fileManager: "/file-manager",
  /** SFR3 Analytic Dashboard (Plan 08): one page, the tab in `?tab=`. The menu row already exists. */
  sfr3Analytics: "/sfr3-analytics",
  /**
   * Trainee Attendance (Plan 09). The menu rows already exist (App_Menus_And_Grants.sql). The group path and the bare
   * `/trainee` segment redirect to the Tracker, so their breadcrumbs lead somewhere. The Trainee Detail path is fixed by
   * ruling R21 (the Level 4 alert email links to it).
   */
  traineeAttendance: "/trainee-attendance",
  traineeAttendanceTracker: "/trainee-attendance/tracker",
  traineeAttendanceTraineeRoot: "/trainee-attendance/trainee",
  traineeAttendanceTrainee: "/trainee-attendance/trainee/:enrolmentId",
  /** Fixed by the Signed notice e-mail (EvrSigningEmail.ReportsPath). The EVR detail sits under it. */
  traineeAttendanceViolationReports: "/trainee-attendance/violation-reports",
  traineeAttendanceReport: "/trainee-attendance/violation-reports/:reportId",
  /** Certification Summary (evr.view), Roster and Team Roster (evr.roster); the menu rows already exist. */
  traineeAttendanceCertification: "/trainee-attendance/certification-summary",
  traineeAttendanceRoster: "/trainee-attendance/roster",
  traineeAttendanceTeamRoster: "/trainee-attendance/team-roster",
  /** Team Violation Reports (evr.team) and Rule Settings (evr.settings); the menu rows already exist. */
  traineeAttendanceTeamReports: "/trainee-attendance/team-violation-reports",
  traineeAttendanceRuleSettings: "/trainee-attendance/rule-settings",
  /** My EVRs (evr.acknowledge): fixed by DashboardModuleCatalog (Home's Attendance EVR row links to it). */
  traineeAttendanceMyEvrs: "/trainee-attendance/my-evrs",
  /**
   * The EVR sign page for the head and the trainee, fixed by the signing e-mails (EvrSigningEmail.SignPagePath). The bare
   * `/sign` segment redirects to My EVRs, so its breadcrumb leads somewhere.
   */
  traineeAttendanceSignRoot: "/trainee-attendance/sign",
  traineeAttendanceSign: "/trainee-attendance/sign/:reportId",
  unauthorized: "/unauthorized",
} as const;

/**
 * Breadcrumb labels, keyed by path. Kept separate from ROUTES so the shape
 * generate-module.mjs patches stays a plain path map; the generator appends
 * to both. A path with no entry falls back to a title-cased segment, so a
 * missing label degrades to something readable rather than blank.
 */
export const ROUTE_TITLES: Record<string, string> = {
  "/": "Dashboard",
  "/system-configuration": "System Configuration",
  "/executive": "Executive view",
  "/scorecards": "Scorecard",
  "/scorecards/new": "Data Entry",
  "/scorecards/my-records": "Scorecard Records",
  "/performance-evaluations": "Performance Evaluation",
  "/performance-evaluations/new": "Data Entry",
  "/performance-evaluations/my-records": "Performance Evaluation Records",
  "/coaching": "Coaching",
  "/coaching/new": "Data Entry",
  "/coaching/my-records": "Coaching Records",
  "/pips": "PIP",
  "/pips/new": "Data Entry",
  "/pips/my-records": "PIP Records",
  "/violation-reports": "Violation Reports",
  "/violation-reports/new": "Data Entry",
  "/violation-reports/my-records": "Violation Records",
  "/policies": "Policies",
  "/policies/my-records": "Policy Documents",
  "/file-manager": "File Manager",
  "/sfr3-analytics": "SFR3 Analytic Dashboard",
  "/trainee-attendance": "Trainee Attendance",
  "/trainee-attendance/tracker": "Attendance Tracker",
  // The Trainee Detail's crumb: /trainee-attendance/trainee redirects to the Tracker.
  "/trainee-attendance/trainee": "Attendance Tracker",
  "/trainee-attendance/violation-reports": "Violation Reports",
  "/trainee-attendance/certification-summary": "Certification Summary",
  "/trainee-attendance/roster": "Roster",
  "/trainee-attendance/team-roster": "Team Roster",
  "/trainee-attendance/team-violation-reports": "Team Violation Reports",
  "/trainee-attendance/rule-settings": "Rule Settings",
  "/trainee-attendance/my-evrs": "My EVRs",
  // The sign page's crumb: /trainee-attendance/sign redirects to My EVRs.
  "/trainee-attendance/sign": "My EVRs",
};
