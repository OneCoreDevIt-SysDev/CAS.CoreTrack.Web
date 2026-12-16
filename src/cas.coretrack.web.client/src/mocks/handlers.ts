import { HttpResponse, http } from "msw";
import type { ApiResponse } from "@shared/types/api.types";
import { isPreviewCode, PREVIEW_HEADER, type PreviewCode } from "@shared/coretrack/lib/preview";
import {
  MOCK_ACCESS_TYPE,
  mockHome,
  mockMenusFor,
  mockPreviewUser,
  mockUser,
} from "./fixtures";
import { savedSignatureHandlers } from "./savedSignatures";
import { scorecardHandlers } from "./scorecards";
import { evaluationHandlers } from "./performanceEvaluations";
import { coachingHandlers } from "./coaching";
import { pipHandlers } from "./pips";
import { ovrHandlers } from "./violationReports";
import { ovrSetupHandlers } from "./ovrSetup";
import { policyHandlers } from "./policies";
import { fileManagerHandlers } from "./fileManager";
import { sfr3Handlers } from "./sfr3";
import { traineeAttendanceHandlers } from "./traineeAttendance";
import { evrReportHandlers } from "./evrReports";
import { evrRosterHandlers } from "./evrRosters";
import { evrSigningHandlers } from "./evrSigning";

function ok<T>(data: T, message = ""): ApiResponse<T> {
  return { isSuccess: true, message, data };
}

/** The preview the server would honour: a valid header from a caller who may preview. */
function honouredPreview(request: Request): PreviewCode | null {
  const header = request.headers.get(PREVIEW_HEADER);
  return mockUser.canPreview && isPreviewCode(header) ? header : null;
}

/**
 * The payload as the server writes it: JsonIgnoreCondition.WhenWritingNull omits every null
 * property (ServiceCollectionExtensions), so the client sees it as absent, not null.
 */
function withoutNulls<T>(data: T): T {
  return JSON.parse(JSON.stringify(data, (_key, value: unknown) => (value === null ? undefined : value))) as T;
}

const SAFE_METHODS = new Set(["GET", "HEAD", "OPTIONS"]);

export const handlers = [
  // Admin previews are read-only (PreviewReadOnlyMiddleware): every write answers 409 with
  // the standard envelope, except the POST …/table list reads the server marks
  // [ReadDuringPreview]. Returning nothing falls through to the handlers below.
  http.all("/api/*", ({ request }) => {
    if (!honouredPreview(request) || SAFE_METHODS.has(request.method)) return;
    if (request.method === "POST" && new URL(request.url).pathname.endsWith("/table")) return;
    return HttpResponse.json({ isSuccess: false, message: "Preview is read-only", errors: null }, { status: 409 });
  }),

  http.get("/api/health", () =>
    HttpResponse.json(ok({ status: "ok", serverTime: new Date().toISOString() }))),

  http.get("/api/authentication/verify_token", ({ request }) => {
    const preview = honouredPreview(request);
    return HttpResponse.json(ok(preview ? { ...mockUser, ...mockPreviewUser[preview] } : mockUser));
  }),
  http.get("/api/authentication/user_menus", ({ request }) => {
    const preview = honouredPreview(request);
    return HttpResponse.json(
      ok({
        accessTypes: preview ? [preview] : mockUser.accessTypes,
        menus: mockMenusFor(preview ?? MOCK_ACCESS_TYPE),
        preview,
        canPreview: mockUser.canPreview,
      }),
    );
  }),
  http.get("/api/authentication/user_menu_paths", ({ request }) => {
    const flatten = (menus: ReturnType<typeof mockMenusFor>): string[] =>
      menus.flatMap((menu) => [menu.path, ...flatten(menu.subMenus)]);
    return HttpResponse.json(ok(flatten(mockMenusFor(honouredPreview(request) ?? MOCK_ACCESS_TYPE))));
  }),

  // BR-ACC-009, as the server: Preview as Agent gets no tiles and no Recent activity; HR keeps both.
  // Nulls are dropped as the server's WhenWritingNull does, so unbuilt modules arrive with no awaitingCount.
  http.get("/api/dashboard/home", ({ request }) =>
    HttpResponse.json(ok(withoutNulls(honouredPreview(request) === "AGENT" ? { ...mockHome, tiles: [], recent: [] } : mockHome)))),

  ...savedSignatureHandlers,
  ...scorecardHandlers,
  ...evaluationHandlers,
  ...coachingHandlers,
  ...pipHandlers,
  ...ovrHandlers,
  ...ovrSetupHandlers,
  ...policyHandlers,
  ...fileManagerHandlers,
  ...sfr3Handlers,
  ...traineeAttendanceHandlers,
  ...evrReportHandlers,
  ...evrRosterHandlers,
  ...evrSigningHandlers,
];
