import { Navigate, createBrowserRouter } from "react-router-dom";
import { DashboardLayout } from "@app/layouts/DashboardLayout";
import HomePage from "@features/dashboard/pages/HomePage";
import ComingSoonPage from "@app/pages/ComingSoonPage";
import NotFoundPage from "@app/pages/NotFoundPage";
import UnauthorizedPage from "@app/pages/UnauthorizedPage";
import { AuthGuard } from "@app/routes/AuthGuard";
import { PermissionGuard } from "@app/routes/PermissionGuard";
import { ROUTES } from "@app/routes/routes.config";
import SystemConfigurationPage from "@features/system-configuration/pages/SystemConfigurationPage";
import MyScorecardsPage from "@features/scorecards/pages/MyScorecardsPage";
import ScorecardAcknowledgePage from "@features/scorecards/pages/ScorecardAcknowledgePage";
import ScorecardDashboardPage from "@features/scorecards/pages/ScorecardDashboardPage";
import ScorecardDetailPage from "@features/scorecards/pages/ScorecardDetailPage";
import ScorecardEntryPage from "@features/scorecards/pages/ScorecardEntryPage";
import EvaluationAcknowledgePage from "@features/performanceEvaluations/pages/EvaluationAcknowledgePage";
import EvaluationDashboardPage from "@features/performanceEvaluations/pages/EvaluationDashboardPage";
import EvaluationDetailPage from "@features/performanceEvaluations/pages/EvaluationDetailPage";
import EvaluationEntryPage from "@features/performanceEvaluations/pages/EvaluationEntryPage";
import MyEvaluationsPage from "@features/performanceEvaluations/pages/MyEvaluationsPage";
import CoachingAcknowledgePage from "@features/coaching/pages/CoachingAcknowledgePage";
import CoachingDashboardPage from "@features/coaching/pages/CoachingDashboardPage";
import CoachingDetailPage from "@features/coaching/pages/CoachingDetailPage";
import CoachingEditPage from "@features/coaching/pages/CoachingEditPage";
import CoachingEntryPage from "@features/coaching/pages/CoachingEntryPage";
import MyCoachingPage from "@features/coaching/pages/MyCoachingPage";
import MyPipsPage from "@features/pips/pages/MyPipsPage";
import PipAcknowledgePage from "@features/pips/pages/PipAcknowledgePage";
import PipDashboardPage from "@features/pips/pages/PipDashboardPage";
import PipDetailPage from "@features/pips/pages/PipDetailPage";
import PipEditPage from "@features/pips/pages/PipEditPage";
import PipEntryPage from "@features/pips/pages/PipEntryPage";
import FileManagerPage from "@features/fileManager/pages/FileManagerPage";
import MyPoliciesPage from "@features/policies/pages/MyPoliciesPage";
import PolicyDashboardPage from "@features/policies/pages/PolicyDashboardPage";
import PolicyDocumentPage from "@features/policies/pages/PolicyDocumentPage";
import PolicySummaryPage from "@features/policies/pages/PolicySummaryPage";
import MyOvrsPage from "@features/violationReports/pages/MyOvrsPage";
import OvrAcknowledgePage from "@features/violationReports/pages/OvrAcknowledgePage";
import OvrDashboardPage from "@features/violationReports/pages/OvrDashboardPage";
import OvrDetailPage from "@features/violationReports/pages/OvrDetailPage";
import OvrEditPage from "@features/violationReports/pages/OvrEditPage";
import OvrEntryPage from "@features/violationReports/pages/OvrEntryPage";
import OvrSettingsPage from "@features/violationReports/setup/pages/OvrSettingsPage";
import Sfr3DashboardPage from "@features/sfr3/pages/Sfr3DashboardPage";
import AttendanceTrackerPage from "@features/trainee-attendance/pages/AttendanceTrackerPage";
import TraineeDetailPage from "@features/trainee-attendance/pages/TraineeDetailPage";
import ViolationReportsPage from "@features/trainee-attendance/pages/ViolationReportsPage";
import EvrReportDetailPage from "@features/trainee-attendance/pages/EvrReportDetailPage";
import CertificationSummaryPage from "@features/trainee-attendance/pages/CertificationSummaryPage";
import RosterPage from "@features/trainee-attendance/pages/RosterPage";
import TeamRosterPage from "@features/trainee-attendance/pages/TeamRosterPage";
import TeamViolationReportsPage from "@features/trainee-attendance/pages/TeamViolationReportsPage";
import MyEvrsPage from "@features/trainee-attendance/pages/MyEvrsPage";
import EvrSignPage from "@features/trainee-attendance/pages/EvrSignPage";
import RuleSettingsPage from "@features/trainee-attendance/pages/RuleSettingsPage";
import { HrModeShell } from "@shared/coretrack/components/HrModeShell";

export const router = createBrowserRouter(
  [
    {
      element: <AuthGuard />,
      children: [
        {
          element: <DashboardLayout />,
          children: [
            {
              // HR view-only mode (BR-PEV-011): every page but the evaluation dashboard, My Records and an
              // evaluation's detail sends HR to the evaluation dashboard. Outside HR mode it only renders the page.
              element: <HrModeShell />,
              children: [
                // "/" is the Home page (Plan 01); Executive view is a placeholder until Plan 13. "/" stays
                // ungated and inside the shell: every dead end links back to it, and the old
                // redirect to a gated page left a previewing Admin on the full-screen 403 with
                // no profile menu to exit the preview from.
                {
                  path: ROUTES.dashboard,
                  element: <HomePage />,
                },
                {
                  path: ROUTES.executive,
                  element: <ComingSoonPage title="Executive view" description="Executive view — coming soon." />,
                },
                {
                  element: <PermissionGuard permission="systemsettings.view" />,
                  children: [
                    { path: ROUTES.systemConfiguration, element: <SystemConfigurationPage /> },
                  ],
                },
                // Scorecard (Plan 02). Guards spell the ScorecardsController [HasPermission] strings.
                {
                  element: <PermissionGuard permission="scorecard.view" />,
                  children: [
                    { path: ROUTES.scorecards, element: <ScorecardDashboardPage /> },
                    { path: ROUTES.scorecardMyRecords, element: <MyScorecardsPage /> },
                    { path: ROUTES.scorecardDetail, element: <ScorecardDetailPage /> },
                  ],
                },
                {
                  element: <PermissionGuard permission="scorecard.create" />,
                  children: [{ path: ROUTES.scorecardNew, element: <ScorecardEntryPage /> }],
                },
                {
                  element: <PermissionGuard permission="scorecard.acknowledge" />,
                  children: [{ path: ROUTES.scorecardAcknowledge, element: <ScorecardAcknowledgePage /> }],
                },
                // Performance Evaluation (Plan 03). Guards spell the PerformanceEvaluationsController [HasPermission] strings.
                {
                  element: <PermissionGuard permission="performanceevaluation.view" />,
                  children: [
                    { path: ROUTES.performanceEvaluations, element: <EvaluationDashboardPage /> },
                    { path: ROUTES.performanceEvaluationMyRecords, element: <MyEvaluationsPage /> },
                    { path: ROUTES.performanceEvaluationDetail, element: <EvaluationDetailPage /> },
                  ],
                },
                {
                  element: <PermissionGuard permission="performanceevaluation.create" />,
                  children: [{ path: ROUTES.performanceEvaluationNew, element: <EvaluationEntryPage /> }],
                },
                {
                  element: <PermissionGuard permission="performanceevaluation.acknowledge" />,
                  children: [{ path: ROUTES.performanceEvaluationAcknowledge, element: <EvaluationAcknowledgePage /> }],
                },
                // Coaching (Plan 04). Guards spell the CoachingController [HasPermission] strings.
                {
                  element: <PermissionGuard permission="coaching.view" />,
                  children: [
                    { path: ROUTES.coaching, element: <CoachingDashboardPage /> },
                    { path: ROUTES.coachingMyRecords, element: <MyCoachingPage /> },
                    { path: ROUTES.coachingDetail, element: <CoachingDetailPage /> },
                  ],
                },
                {
                  element: <PermissionGuard permission="coaching.create" />,
                  children: [{ path: ROUTES.coachingNew, element: <CoachingEntryPage /> }],
                },
                {
                  element: <PermissionGuard permission="coaching.edit" />,
                  children: [{ path: ROUTES.coachingEdit, element: <CoachingEditPage /> }],
                },
                {
                  element: <PermissionGuard permission="coaching.acknowledge" />,
                  children: [{ path: ROUTES.coachingAcknowledge, element: <CoachingAcknowledgePage /> }],
                },
                // PIP (Plan 05). Guards spell the PipsController [HasPermission] strings.
                {
                  element: <PermissionGuard permission="pip.view" />,
                  children: [
                    { path: ROUTES.pips, element: <PipDashboardPage /> },
                    { path: ROUTES.pipMyRecords, element: <MyPipsPage /> },
                    { path: ROUTES.pipDetail, element: <PipDetailPage /> },
                  ],
                },
                {
                  element: <PermissionGuard permission="pip.create" />,
                  children: [{ path: ROUTES.pipNew, element: <PipEntryPage /> }],
                },
                {
                  element: <PermissionGuard permission="pip.edit" />,
                  children: [{ path: ROUTES.pipEdit, element: <PipEditPage /> }],
                },
                {
                  element: <PermissionGuard permission="pip.acknowledge" />,
                  children: [{ path: ROUTES.pipAcknowledge, element: <PipAcknowledgePage /> }],
                },
                // OVR (Plan 07). Guards spell the ViolationReportsController [HasPermission] strings. The Admin setup
                // page spells OvrSettingsController's (the server also requires a real Administrator, BR-OVR-006).
                {
                  element: <PermissionGuard permission="ovrsettings.view" />,
                  children: [{ path: ROUTES.violationReportSettings, element: <OvrSettingsPage /> }],
                },
                {
                  element: <PermissionGuard permission="ovr.view" />,
                  children: [
                    { path: ROUTES.violationReports, element: <OvrDashboardPage /> },
                    { path: ROUTES.violationReportMyRecords, element: <MyOvrsPage /> },
                    { path: ROUTES.violationReportDetail, element: <OvrDetailPage /> },
                  ],
                },
                {
                  element: <PermissionGuard permission="ovr.create" />,
                  children: [{ path: ROUTES.violationReportNew, element: <OvrEntryPage /> }],
                },
                {
                  element: <PermissionGuard permission="ovr.edit" />,
                  children: [{ path: ROUTES.violationReportEdit, element: <OvrEditPage /> }],
                },
                {
                  element: <PermissionGuard permission="ovr.acknowledge" />,
                  children: [{ path: ROUTES.violationReportAcknowledge, element: <OvrAcknowledgePage /> }],
                },
                // Policies (Plan 06). Guards spell the PoliciesController [HasPermission] strings: the dashboard and the
                // summary read with policy.view (manage reach decides the rows, ruling R10); My Records and the employee
                // page read with policy.acknowledge (GET /mine, GET /{id}).
                {
                  element: <PermissionGuard permission="policy.view" />,
                  children: [
                    { path: ROUTES.policies, element: <PolicyDashboardPage /> },
                    { path: ROUTES.policySummary, element: <PolicySummaryPage /> },
                  ],
                },
                {
                  element: <PermissionGuard permission="policy.acknowledge" />,
                  children: [
                    { path: ROUTES.policyMyRecords, element: <MyPoliciesPage /> },
                    { path: ROUTES.policyDocument, element: <PolicyDocumentPage /> },
                  ],
                },
                // File Manager (Plan 06): every FileManagerController read is filemanager.view; the server then
                // requires the ADMIN access type (409), which the page shows as the server's message.
                {
                  element: <PermissionGuard permission="filemanager.view" />,
                  children: [{ path: ROUTES.fileManager, element: <FileManagerPage /> }],
                },
                // SFR3 Analytics (Plan 08). Every Sfr3Controller read is sfr3.view; the import and link controls inside
                // the page check sfr3.create. The server also refuses anyone outside Admin, OM and BPM (BR-SFR3-001, 403).
                {
                  element: <PermissionGuard permission="sfr3.view" />,
                  children: [{ path: ROUTES.sfr3Analytics, element: <Sfr3DashboardPage /> }],
                },
                // Trainee Attendance (Plan 09). The Tracker and the Trainee Detail read with evr.view (EvrTraineesController
                // GET / and GET /{id}); the writes inside check evr.enrol, evr.detect and evr.note. The server also scopes
                // every row (ScopePolicies.Evr: 404 out of scope; an Agent gets an empty Tracker). Violation Reports and
                // the EVR detail read with evr.view too (EvrReportsController GET / and GET /{id}); their actions check
                // evr.approve, evr.edit and evr.note. The Certification Summary reads with evr.view
                // (EvrCertificationsController GET /); its Recompute checks evr.settings.
                {
                  element: <PermissionGuard permission="evr.view" />,
                  children: [
                    { path: ROUTES.traineeAttendance, element: <Navigate to={ROUTES.traineeAttendanceTracker} replace /> },
                    { path: ROUTES.traineeAttendanceTraineeRoot, element: <Navigate to={ROUTES.traineeAttendanceTracker} replace /> },
                    { path: ROUTES.traineeAttendanceTracker, element: <AttendanceTrackerPage /> },
                    { path: ROUTES.traineeAttendanceTrainee, element: <TraineeDetailPage /> },
                    { path: ROUTES.traineeAttendanceViolationReports, element: <ViolationReportsPage /> },
                    { path: ROUTES.traineeAttendanceReport, element: <EvrReportDetailPage /> },
                    { path: ROUTES.traineeAttendanceCertification, element: <CertificationSummaryPage /> },
                  ],
                },
                // Roster and Team Roster: every EvrRosterController / EvrRosterTeamsController /
                // EvrEmployeeRostersController route, reads included, is evr.roster (Admin, OM, BPM; ruling R27), and
                // the server also requires reach All (403 otherwise).
                {
                  element: <PermissionGuard permission="evr.roster" />,
                  children: [
                    { path: ROUTES.traineeAttendanceRoster, element: <RosterPage /> },
                    { path: ROUTES.traineeAttendanceTeamRoster, element: <TeamRosterPage /> },
                  ],
                },
                // Team Violation Reports: every EvrTeamController route is evr.team (the list, the memo, sign-many and
                // cancel-many). Its View EVR Detail item is offered only with evr.view (the detail's own guard).
                {
                  element: <PermissionGuard permission="evr.team" />,
                  children: [{ path: ROUTES.traineeAttendanceTeamReports, element: <TeamViolationReportsPage /> }],
                },
                // My EVRs and the sign page: every EvrSigningController route is evr.acknowledge (GET my, to-sign, {id},
                // {id}/memo; POST sign-head, sign-trainee). The server answers 404 out of reach and 403 for a non-signer.
                {
                  element: <PermissionGuard permission="evr.acknowledge" />,
                  children: [
                    { path: ROUTES.traineeAttendanceMyEvrs, element: <MyEvrsPage /> },
                    { path: ROUTES.traineeAttendanceSignRoot, element: <Navigate to={ROUTES.traineeAttendanceMyEvrs} replace /> },
                    { path: ROUTES.traineeAttendanceSign, element: <EvrSignPage /> },
                  ],
                },
                // Rule Settings: the Admin page of the menu grant evr.settings (POST api/evr/rule-sets; the server also
                // requires reach All). Its reads are evr.view, which every evr.settings holder also has.
                {
                  element: <PermissionGuard permission="evr.settings" />,
                  children: [{ path: ROUTES.traineeAttendanceRuleSettings, element: <RuleSettingsPage /> }],
                },
                // Dev-only component showcase. `import.meta.env.DEV` is the literal `false` in a
                // production build, so this branch and its lazy import are dropped from the bundle.
                ...(import.meta.env.DEV
                  ? [
                      {
                        path: "/dev/components",
                        lazy: async () => ({
                          Component: (await import("@app/pages/dev/DevComponentsPage")).default,
                        }),
                      },
                    ]
                  : []),
                // generate-module inserts routes above this line
              ],
            },
          ],
        },
      ],
    },
    // Outside AuthGuard: a bad URL should say so rather than bounce an
    // unauthenticated visitor to the identity server first.
    { path: ROUTES.unauthorized, element: <UnauthorizedPage /> },
    { path: "*", element: <NotFoundPage /> },
  ],
  // Derived from vite.config.ts's `base`, not repeated here: `base` is the documented
  // rename token, so a project generated from this template rewrites one string and the
  // router follows. A hard-coded copy would keep pointing at the template's path and
  // every route would 404, with no build or type error to catch it. React Router
  // accepts BASE_URL's trailing slash.
  { basename: import.meta.env.BASE_URL },
);
