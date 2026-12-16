import { decodeToken } from "@shared/lib/jwt";
import type { PreviewCode } from "@shared/coretrack/lib/preview";
import type { HomeDto } from "@features/dashboard/types";

/** A JWT-shaped token: base64url header.payload.signature. The signature is not
 *  verified anywhere in the client — only the server checks it — so a fixed
 *  placeholder is honest here rather than misleading. */
function encodeSegment(value: object): string {
  return btoa(JSON.stringify(value)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

/**
 * Two fixture roles, because a single all-permissions token leaves the client's
 * permission-denial code unexecuted: `<Can>`'s fallback branch and
 * `PermissionGuard`'s message branch only render for a user who lacks something.
 *
 * `readonly` carries `systemsettings.view` only, so a mocked run hides every create/edit/delete
 * control on the System Configuration page (`<Can>`) while the page itself still renders.
 * It also lacks `global.view`, so Home shows its no-permission empty state (another denial branch).
 *
 * `hr` is a real HR user (HR view-only mode without an Admin preview): HR_PERSONNEL only, holding
 * `performanceevaluation.view` as the seed grants it (decision D2), so every write is a 403 and the
 * evaluation mocks show it SFR3 evaluations only (BR-PEV-011).
 */
export const MOCK_ROLE_PERMISSIONS = {
  full: [
    "global.view",
    "systemsettings.view", "systemsettings.create", "systemsettings.edit", "systemsettings.delete",
    "savedsignature.view", "savedsignature.create", "savedsignature.delete",
    "scorecard.view", "scorecard.create", "scorecard.edit", "scorecard.delete", "scorecard.acknowledge", "scorecard.email",
    "performanceevaluation.view", "performanceevaluation.create", "performanceevaluation.edit",
    "performanceevaluation.delete", "performanceevaluation.acknowledge", "performanceevaluation.email",
    "coaching.view", "coaching.create", "coaching.edit", "coaching.delete", "coaching.acknowledge",
    "pip.view", "pip.create", "pip.edit", "pip.delete", "pip.acknowledge",
    "ovr.view", "ovr.create", "ovr.edit", "ovr.delete", "ovr.acknowledge",
    "ovrsettings.view", "ovrsettings.create", "ovrsettings.edit", "ovrsettings.delete",
    "policy.view", "policy.create", "policy.edit", "policy.delete", "policy.sign", "policy.acknowledge",
    "filemanager.view", "filemanager.create", "filemanager.edit", "filemanager.delete",
    "sfr3.view", "sfr3.create",
    "evr.view", "evr.enrol", "evr.detect", "evr.edit", "evr.approve", "evr.note", "evr.team", "evr.roster", "evr.settings",
    "evr.acknowledge",
  ],
  readonly: ["systemsettings.view"],
  hr: ["global.view", "performanceevaluation.view"],
} as const;

export type MockRole = keyof typeof MOCK_ROLE_PERMISSIONS;

/** Selected by VITE_MOCK_ROLE ("readonly" or "hr"); anything else (including unset) means full. */
export const MOCK_ROLE: MockRole =
  import.meta.env.VITE_MOCK_ROLE === "readonly" ? "readonly" : import.meta.env.VITE_MOCK_ROLE === "hr" ? "hr" : "full";

/** The fixture user's own access type: the hr role is HR_PERSONNEL, the others ADMIN. */
export const MOCK_ACCESS_TYPE: "ADMIN" | "HR_PERSONNEL" = MOCK_ROLE === "hr" ? "HR_PERSONNEL" : "ADMIN";

/** Comma-separated, exactly as the identity server issues the `permissions` claim. */
export const MOCK_PERMISSIONS = MOCK_ROLE_PERMISSIONS[MOCK_ROLE].join(",");

/** Marks a token as one this file issued. A real token has a real signature here. */
const MOCK_SIGNATURE = "mock-signature-not-verified-by-the-client";

export const MOCK_TOKEN = [
  encodeSegment({ alg: "RS256", typ: "JWT" }),
  encodeSegment({
    user_id: "1",
    email: "developer@onecoredevit.com",
    permissions: MOCK_PERMISSIONS,
    exp: Math.floor(Date.now() / 1000) + 60 * 60 * 8,
  }),
  MOCK_SIGNATURE,
].join(".");

/**
 * True for a token this file issued whose `permissions` claim no longer matches the
 * current VITE_MOCK_ROLE — a leftover from the previous role. Without this, changing
 * VITE_MOCK_ROLE would appear to do nothing, because `main.tsx` seeds a token only when
 * localStorage has none. Anything with a different signature segment is treated as a
 * real token and is never reported stale, so it is never clobbered.
 */
export function isStaleFixtureToken(token: string): boolean {
  if (token.split(".")[2] !== MOCK_SIGNATURE) return false;
  return decodeToken(token)?.permissions !== MOCK_PERMISSIONS;
}

export const mockUser = {
  userId: 1,
  referenceId: 1001,
  firstName: "Template",
  lastName: "Developer",
  email: "developer@onecoredevit.com",
  fullName: "Template Developer",
  departmentId: 1,
  accessTypes: [MOCK_ACCESS_TYPE] as string[],
  userAccessId: 1,
  accessType: MOCK_ACCESS_TYPE === "HR_PERSONNEL" ? "HR Personnel" : "Administrator",
  // The client reads permissions from this payload, not from the token claim, so this
  // is what VITE_MOCK_ROLE actually switches. The claim below is kept in step only so
  // isStaleFixtureToken can still detect a token left over from the other role.
  permissions: MOCK_ROLE_PERMISSIONS[MOCK_ROLE],
  // Admin role previews. Only the full role may preview, so the readonly role shows the
  // profile menu without the preview options.
  preview: null as PreviewCode | null,
  canPreview: MOCK_ROLE === "full",
};

/**
 * What verify_token answers while the full-role fixture Admin previews a role. As on the
 * server, the previewed type's permissions are intersected with the Admin's own; Agent and
 * HR are both granted `global.view` and the fixture Admin holds it, so both previews keep
 * it (and nothing else: the systemsettings grants are not theirs).
 */
export const mockPreviewUser: Record<
  PreviewCode,
  { accessTypes: string[]; accessType: string; permissions: string[]; preview: PreviewCode }
> = {
  // Grants per App_Menus_And_Grants.sql: Agent views and acknowledges scorecards, evaluations, coaching logs, PIPs
  // and policy documents, and holds evr.view and evr.acknowledge (My EVRs). HR holds no scorecard.*, coaching.*, pip.*,
  // policy.* or evr.* code (decision D2, ruling R13 (bm)), though the seed
  // grants it those My Records menu rows, and only performanceevaluation.view.
  AGENT: {
    accessTypes: ["AGENT"],
    accessType: "Agent",
    permissions: [
      "global.view", "scorecard.view", "scorecard.acknowledge", "performanceevaluation.view", "performanceevaluation.acknowledge",
      "coaching.view", "coaching.acknowledge", "pip.view", "pip.acknowledge", "ovr.view", "ovr.acknowledge",
      "policy.view", "policy.acknowledge", "evr.view", "evr.acknowledge",
    ],
    preview: "AGENT",
  },
  HR_PERSONNEL: {
    accessTypes: ["HR_PERSONNEL"],
    accessType: "HR Personnel",
    permissions: ["global.view", "performanceevaluation.view"],
    preview: "HR_PERSONNEL",
  },
};

interface MockMenuRow {
  menuId: number;
  menuName: string;
  path: string;
  icon: string | null;
  parentId: number | null;
  isParent: boolean;
  isSubParent: boolean;
}

/**
 * The rows of references/database/Sql/App_Menus_And_Grants.sql, in its order: the Policies group of Plan 06 (R18)
 * and the OVR group of Plan 07 (ruling R3).
 */
const MENU_ROWS: MockMenuRow[] = [
  ["Overview", "#overview", null, null, true, false],
  ["Dashboard", "/", "#overview", null, false, false],
  ["Performance", "#performance", null, null, true, false],
  ["Scorecard", "#scorecard", "#performance", null, false, true],
  ["Data Entry", "/scorecards/new", "#scorecard", null, false, false],
  ["Dashboard", "/scorecards", "#scorecard", null, false, false],
  ["My Records", "/scorecards/my-records", "#scorecard", null, false, false],
  ["Performance Evaluation", "#performance-evaluation", "#performance", null, false, true],
  ["Data Entry", "/performance-evaluations/new", "#performance-evaluation", null, false, false],
  ["Dashboard", "/performance-evaluations", "#performance-evaluation", null, false, false],
  ["My Records", "/performance-evaluations/my-records", "#performance-evaluation", null, false, false],
  ["Coaching", "#coaching", "#performance", null, false, true],
  ["Data Entry", "/coaching/new", "#coaching", null, false, false],
  ["Dashboard", "/coaching", "#coaching", null, false, false],
  ["My Records", "/coaching/my-records", "#coaching", null, false, false],
  ["PIP", "#pip", "#performance", null, false, true],
  ["Data Entry", "/pips/new", "#pip", null, false, false],
  ["Dashboard", "/pips", "#pip", null, false, false],
  ["My Records", "/pips/my-records", "#pip", null, false, false],
  ["Compliance", "#compliance", null, null, true, false],
  // OVR (Plan 07, ruling R3): a module group like PIP's; Settings is ADMIN only (BR-OVR-006).
  ["Violation Reports", "#violation-reports", "#compliance", null, false, true],
  ["Data Entry", "/violation-reports/new", "#violation-reports", null, false, false],
  ["Dashboard", "/violation-reports", "#violation-reports", null, false, false],
  ["My Records", "/violation-reports/my-records", "#violation-reports", null, false, false],
  ["Settings", "/violation-reports/settings", "#violation-reports", null, false, false],
  ["Policies", "#policies", "#compliance", null, false, true],
  ["Dashboard", "/policies", "#policies", null, false, false],
  ["My Records", "/policies/my-records", "#policies", null, false, false],
  ["File Manager", "/file-manager", "#compliance", null, false, false],
  ["Analytics & training", "#analytics-training", null, null, true, false],
  ["SFR3 Analytic Dashboard", "/sfr3-analytics", "#analytics-training", null, false, false],
  ["Trainee Attendance", "/trainee-attendance", "#analytics-training", null, false, true],
  ["Attendance Tracker", "/trainee-attendance/tracker", "/trainee-attendance", null, false, false],
  ["Violation Reports", "/trainee-attendance/violation-reports", "/trainee-attendance", null, false, false],
  ["Certification Summary", "/trainee-attendance/certification-summary", "/trainee-attendance", null, false, false],
  ["Roster", "/trainee-attendance/roster", "/trainee-attendance", null, false, false],
  ["Team Roster", "/trainee-attendance/team-roster", "/trainee-attendance", null, false, false],
  ["Team Violation Reports", "/trainee-attendance/team-violation-reports", "/trainee-attendance", null, false, false],
  ["My EVRs", "/trainee-attendance/my-evrs", "/trainee-attendance", null, false, false],
  ["Rule Settings", "/trainee-attendance/rule-settings", "/trainee-attendance", null, false, false],
  ["Administration", "#administration", null, null, true, false],
  ["Announcements", "/announcements", "#administration", null, false, false],
  ["System Settings", "/system-settings", "#administration", "settings", false, false],
  ["System Configuration", "/system-configuration", "#administration", "settings", false, false],
].map(([menuName, path, parentPath, icon, isParent, isSubParent], index, rows) => ({
  menuId: index + 1,
  menuName: menuName as string,
  path: path as string,
  icon: icon as string | null,
  parentId: parentPath ? rows.findIndex((row) => row[1] === parentPath) + 1 : null,
  isParent: isParent as boolean,
  isSubParent: isSubParent as boolean,
}));

/** Menu grants per access type, from the same seed. ADMIN has every row. */
const MENU_GRANTS: Record<"ADMIN" | PreviewCode, ReadonlySet<string>> = {
  ADMIN: new Set(MENU_ROWS.map((row) => row.path)),
  AGENT: new Set([
    "#overview", "/", "#performance", "#scorecard", "/scorecards", "/scorecards/my-records",
    "#performance-evaluation", "/performance-evaluations", "/performance-evaluations/my-records",
    "#coaching", "/coaching", "/coaching/my-records", "#pip", "/pips", "/pips/my-records",
    "#compliance", "#violation-reports", "/violation-reports", "/violation-reports/my-records",
    "#policies", "/policies/my-records", "#analytics-training", "/trainee-attendance",
    "/trainee-attendance/my-evrs",
  ]),
  HR_PERSONNEL: new Set([
    "#performance", "#performance-evaluation", "/performance-evaluations", "/performance-evaluations/my-records",
    "#scorecard", "/scorecards/my-records", "#coaching", "/coaching/my-records", "#pip", "/pips/my-records",
    "#compliance", "#violation-reports", "/violation-reports/my-records", "#policies", "/policies/my-records",
  ]),
};

export interface MockMenu extends MockMenuRow {
  subMenus: MockMenu[];
}

/** The same nesting as UserAccessRepository.GetUserMenusAsync: children under parents, API order. */
export function mockMenusFor(accessType: "ADMIN" | PreviewCode): MockMenu[] {
  const granted = MENU_ROWS.filter((row) => MENU_GRANTS[accessType].has(row.path));
  const byId = new Map(granted.map((row) => [row.menuId, { ...row, subMenus: [] as MockMenu[] }]));
  for (const menu of byId.values()) {
    if (menu.parentId !== null) byId.get(menu.parentId)?.subMenus.push(menu);
  }
  return [...byId.values()].filter((menu) => menu.parentId === null || !byId.has(menu.parentId));
}
/**
 * GET /api/dashboard/home as the prototype screenshot shows it to a Team Lead and above: the four
 * tiles with their screenshot figures, five modules with documents waiting (total 6), the rest
 * not built yet. Keys, titles, row titles and My records routes are DashboardModuleCatalog's, in
 * its order. Recent times are fixed Manila wall-clock values, so they read as days ago or as a
 * date; relativeTime is checked with a fixed `now` instead.
 */
export const mockHome: HomeDto = {
  firstName: "Ralph Gerard",
  awaitingTotal: 6,
  tiles: [
    { key: "awaiting", label: "Awaiting your signature", value: 6, unit: "count", hint: "Across 5 modules" },
    { key: "open-pips", label: "Open PIPs", value: 2, unit: "count", hint: "1 waiting on employee signature" },
    { key: "violations-30-days", label: "Violations, 30 days", value: 2, unit: "count", hint: "HCV · Support" },
    { key: "policy-acknowledgement", label: "Policy acknowledgement", value: 85, unit: "percent", hint: "105 of 124 signatures" },
  ],
  modules: [
    { key: "scorecard", title: "Scorecard", recordsTitle: "Scorecard Records", awaitingCount: 1, route: "/scorecards/my-records" },
    {
      key: "performance-evaluation",
      title: "Performance Evaluation",
      recordsTitle: "Performance Evaluation Records",
      awaitingCount: 2,
      route: "/performance-evaluations/my-records",
    },
    { key: "coaching", title: "Coaching", recordsTitle: "Coaching Records", awaitingCount: 1, route: "/coaching/my-records" },
    { key: "pip", title: "PIP", recordsTitle: "PIP Records", awaitingCount: 1, route: "/pips/my-records" },
    { key: "ovr", title: "Violation", recordsTitle: "Violation Records", awaitingCount: null, route: "/violation-reports/my-records" },
    { key: "evr", title: "Attendance EVR", recordsTitle: "Attendance EVR Records", awaitingCount: null, route: "/trainee-attendance/my-evrs" },
    { key: "policy", title: "Policy Documents", recordsTitle: "Policy Documents", awaitingCount: 1, route: "/policies/my-records" },
  ],
  // Signing acts are the subject's own (actorName null); "submitted" and "created" are a
  // supervisor's, so the line names them: "Maria Santos created Performance Evaluation #21 for Dana Lim".
  recent: [
    {
      module: "coaching",
      moduleTitle: "Coaching",
      recordId: 39,
      subjectName: "Carlo Mendoza",
      action: "acknowledged",
      actorName: null,
      at: "2026-11-23T17:50:00",
    },
    { module: "scorecard", moduleTitle: "Scorecard", recordId: 12, subjectName: "Ana Reyes", action: "signed", actorName: null, at: "2026-11-23T15:15:00" },
    { module: "pip", moduleTitle: "PIP", recordId: 7, subjectName: "Ben Cruz", action: "submitted", actorName: "Jose Ramos", at: "2026-11-22T16:40:00" },
    {
      module: "performance-evaluation",
      moduleTitle: "Performance Evaluation",
      recordId: 21,
      subjectName: "Dana Lim",
      action: "created",
      actorName: "Maria Santos",
      at: "2026-11-10T13:05:00",
    },
  ],
};
