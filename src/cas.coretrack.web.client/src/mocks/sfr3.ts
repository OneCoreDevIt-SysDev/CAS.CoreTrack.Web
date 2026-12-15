import { HttpResponse, delay, http } from "msw";
import type { DataTableResponse } from "@shared/types/api.types";
import { PREVIEW_HEADER } from "@shared/coretrack/lib/preview";
import type {
  LinkSfr3RowRequest, Sfr3Grain, Sfr3ImportBatchDetailDto, Sfr3ImportType, Sfr3UnmatchedRowDto,
} from "@features/sfr3/types";
import { MOCK_ROLE, mockUser } from "./fixtures";
import {
  AGGREGATES, BATCHES, METRICS, ROSTER, ROSTER_DEPARTMENT, ROSTER_EMPLOYEE_IDS, ROSTER_TEAMS, withIssueCounts,
  type MockAggregate, type MockMetric,
} from "./sfr3Data";
import { buildDashboard } from "./sfr3Analytics";

/**
 * Mirrors Sfr3Controller (`api/sfr3`) for UI work: the envelope, the query-string DataTableRequest of every list, the
 * dashboard for any grain and period (built by mocks/sfr3Analytics.ts), the multipart imports answering a batch with
 * its issues (a file named "…missing…" answers the missing-columns 400), the unmatched rows, the link (404 / 409 / 400)
 * and its roster pickers (ruling R18; never the mock user), and BR-SFR3-001's two 403s. Shape only: the
 * analytics formulas, the file parsing and the contract are the server's and are checked against the API.
 *
 * Roles: the full fixture role holds sfr3.view and sfr3.create (an Admin). VITE_MOCK_ROLE=hr or readonly, or an Admin
 * preview as Agent or HR, holds neither ("Missing permission", 403). To see the second check (a code granted by
 * mistake to another access type), set `sessionStorage["coretrack.mock.sfr3AccessType"] = "TEAM_LEAD"`: every SFR3
 * endpoint then answers 403 with the server's management-only message while the page itself stays reachable.
 * `sessionStorage["coretrack.mock.sfr3Empty"] = "1"` serves no scorecard data (the empty state).
 */
const base = "/api/sfr3";
const SFR3_TYPES = new Set(["ADMIN", "OPERATIONS_MANAGER", "BUSINESS_PROCESS_MANAGER"]);
const MANAGEMENT_ONLY = "SFR3 Analytics is for Administrators, Operations Managers and Business Process Managers only.";

let aggregates: MockAggregate[] = [...AGGREGATES];
let metrics: MockMetric[] = [...METRICS];
let batches: Sfr3ImportBatchDetailDto[] = [...BATCHES];

const ok = <T,>(data?: T, message = "") => HttpResponse.json({ isSuccess: true, message, data });
const fail = (status: number, message: string, errors?: Record<string, string[]>) => HttpResponse.json({ isSuccess: false, message, errors }, { status });
const invalid = (errors: Record<string, string[]>) => fail(400, "One or more validation errors occurred.", errors);

/** BR-SFR3-001: the [HasPermission] check, then the access-type check (ScopePolicies.Sfr3). Null = allowed. */
function refused(request: Request, permission: "sfr3.view" | "sfr3.create") {
  const preview = mockUser.canPreview ? request.headers.get(PREVIEW_HEADER) : null;
  if (MOCK_ROLE !== "full" || preview === "AGENT" || preview === "HR_PERSONNEL") return fail(403, `Missing permission '${permission}'.`);
  const actingAs = sessionStorage.getItem("coretrack.mock.sfr3AccessType");
  if (actingAs && !SFR3_TYPES.has(actingAs)) return fail(403, MANAGEMENT_ONLY);
  return null;
}

interface Paging { start: number; length: number; search: string; sortColumn?: string; sortDirection: "asc" | "desc"; draw: number }

function paging(url: URL, defaultSort: string): Paging {
  const q = url.searchParams;
  return {
    draw: Number(q.get("draw") ?? 1), start: Number(q.get("start") ?? 0), length: Number(q.get("length") ?? 10),
    search: (q.get("search") ?? "").trim().toLowerCase(), sortColumn: q.get("sortColumn") ?? defaultSort,
    sortDirection: q.get("sortDirection") === "asc" ? "asc" : "desc",
  };
}

/** Search over the given text fields, sort by any field (PascalCase sort names as the server takes them), page. */
function page<T extends object>(rows: readonly T[], p: Paging, searchable: readonly (keyof T)[]): DataTableResponse<T> {
  const found = p.search ? rows.filter((r) => searchable.some((k) => String(r[k] ?? "").toLowerCase().includes(p.search))) : [...rows];
  const field = p.sortColumn ? (p.sortColumn[0].toLowerCase() + p.sortColumn.slice(1)) as keyof T : undefined;
  if (field) {
    found.sort((a, b) => {
      const x = a[field] as unknown; const y = b[field] as unknown;
      const order = typeof x === "number" && typeof y === "number" ? x - y : String(x ?? "").localeCompare(String(y ?? ""));
      return p.sortDirection === "asc" ? order : -order;
    });
  }
  return { draw: p.draw, recordsTotal: rows.length, recordsFiltered: found.length, data: found.slice(p.start, p.start + p.length) };
}

/** `from`, `to` (inclusive), `cadence`, `team` (exact) on the current rows (ruling R6). */
function filterRows<T extends { team: string; isCurrent: boolean }>(rows: readonly T[], url: URL, period: (r: T) => string, cadence: (r: T) => string): T[] {
  const q = url.searchParams;
  return rows.filter((r) => r.isCurrent
    && (!q.get("from") || period(r) >= q.get("from")!)
    && (!q.get("to") || period(r) <= q.get("to")!)
    && (!q.get("cadence") || cadence(r) === q.get("cadence"))
    && (!q.get("team") || r.team === q.get("team")));
}

const strip = <T extends { isCurrent: boolean }>({ isCurrent: _current, ...row }: T) => row;

function unmatchedRows(): Sfr3UnmatchedRowDto[] {
  return [
    ...metrics.filter((m) => m.isCurrent && m.employeeId === undefined).map((m) => ({
      type: "metrics", id: m.id, systemName: m.systemName, team: m.team, subTeam: m.subTeam, period: m.startOfPeriod,
      cadence: m.cadence, performanceScore: m.performanceScore, importBatchId: m.importBatchId,
    })),
    ...aggregates.filter((a) => a.isCurrent && a.employeeId === undefined).map((a) => ({
      type: "aggregates", id: a.id, systemName: a.systemName, team: a.team, subTeam: a.subTeam, period: a.month,
      cadence: a.scorecardCadence, performanceScore: a.performanceScore, importBatchId: a.importBatchId,
    })),
  ];
}

/** The batch of a file with 1,250 rows missing TEAM: 1,250 issues, the first 1,000 listed (ruling R26). */
function manyIssues(batch: Sfr3ImportBatchDetailDto): Sfr3ImportBatchDetailDto {
  const total = 1_250;
  return {
    ...batch,
    rowsRead: total + 3, rowsImported: 3, rowsUpdated: 0, rowsUnmatched: 0, rowsRejected: total,
    issues: Array.from({ length: 1_000 }, (_, i) => ({ row: i + 2, field: "TEAM", message: "TEAM is required.", kind: "Rejected" })),
    issueCount: total,
    issueCountsByKind: { Rejected: total },
    issuesTruncated: true,
  };
}

/**
 * A stand-in import: the file is not read; the batch reports a few rows with each kind of issue (BR-SFR3-006). A name
 * with "missing" answers the missing-columns 400, one with "many" a batch whose issue list is capped (R26).
 */
async function importFile(request: Request, importType: Sfr3ImportType) {
  const denied = refused(request, "sfr3.create");
  if (denied) return denied;
  const form = await request.formData();
  await delay(1500); // a real import parses and matches the whole file; this keeps "Importing…" on screen in dev
  const file = form.get("file");
  if (!(file instanceof File) || file.size === 0) return invalid({ File: ["Upload a file."] });
  if (!file.name.toLowerCase().endsWith(".xlsx")) return invalid({ File: ["Only .xlsx files are supported."] });
  // A file named like "…missing…" stands in for an export without its required columns (the parser's 400).
  if (file.name.toLowerCase().includes("missing")) {
    return invalid({ File: [`Missing required columns: ${importType === "PERFORMANCE_METRICS" ? "START_OF_PERIOD, CADENCE" : "MONTH, SCORECARD_CADENCE"}`] });
  }
  const listed: Sfr3ImportBatchDetailDto = withIssueCounts({
    id: Math.max(...batches.map((b) => b.id)) + 1, importType, fileName: file.name,
    rowsRead: 26, rowsImported: 21, rowsUpdated: 18, rowsUnmatched: 2, rowsRejected: 5,
    importedBy: mockUser.referenceId, importedByName: mockUser.fullName,
    // Manila wall-clock time without an offset, as the server sends it (ADR 0009).
    importedAt: new Date(Date.now() + 8 * 3_600_000).toISOString().slice(0, 19),
    issues: [
      { row: 5, field: "TEAM", message: "TEAM is required.", kind: "Rejected" },
      { row: 9, field: importType === "PERFORMANCE_METRICS" ? "START_OF_PERIOD" : "MONTH", message: `${importType === "PERFORMANCE_METRICS" ? "START_OF_PERIOD" : "MONTH"} 'abc' is not a date.`, kind: "Rejected" },
      { row: 9, field: "PERFORMANCE_SCORE", message: "PERFORMANCE_SCORE 'n/a' is not a number.", kind: "Rejected" },
      { row: 11, field: "PERFORMANCE_SCORE", message: "PERFORMANCE_SCORE holds the error value #DIV/0!.", kind: "Rejected" },
      { row: 14, field: "NAME", message: `Duplicate in this file: row 22 has the same NAME, ${importType === "PERFORMANCE_METRICS" ? "START_OF_PERIOD and CADENCE" : "MONTH and SCORECARD_CADENCE"}, so row 22 was imported and this row was not.`, kind: "Duplicate" },
      { row: 17, field: "NAME", message: "'Hugo Salazar' matches 2 employees on the active Team Roster, so the row was imported without an employee. Link it from the unmatched list.", kind: "Ambiguous" },
      { row: 20, field: "PERFORMANCE_SCORE", message: "PERFORMANCE_SCORE 1250 is outside 0 to 999.999.", kind: "Rejected" },
      { row: 20, field: "TEAM", message: "TEAM is longer than 500 characters.", kind: "Rejected" },
    ],
  });
  // A file named like "…many…" stands in for a file with more than 1,000 issues: the server lists the first 1,000 (R26).
  const batch: Sfr3ImportBatchDetailDto = file.name.toLowerCase().includes("many") ? manyIssues(listed) : listed;
  batches = [batch, ...batches];
  return ok(batch, `Imported ${batch.rowsImported} of ${batch.rowsRead} rows.`);
}

export const sfr3Handlers = [
  http.get(`${base}/dashboard`, ({ request }) => {
    const denied = refused(request, "sfr3.view");
    if (denied) return denied;
    const q = new URL(request.url).searchParams;
    const grainText = (q.get("grain") ?? "").toLowerCase();
    const grain: Sfr3Grain | null = grainText === "" || grainText === "month" ? "Month" : grainText === "quarter" ? "Quarter" : grainText === "year" ? "Year" : null;
    if (!grain) return invalid({ Grain: ["Grain must be Month, Quarter or Year."] });
    const period = q.get("period") || undefined;
    if (period && !/^\d{4}(-(\d{2}|Q[1-4]))?$/.test(period)) return invalid({ Period: [`Period must be a ${grain.toLowerCase()} key.`] });
    const empty = sessionStorage.getItem("coretrack.mock.sfr3Empty") === "1";
    const dashboard = buildDashboard(empty ? [] : aggregates, empty ? [] : metrics, grain, period, new Date());
    // As the server's WhenWritingNull: absent members are left out of the JSON.
    return ok(JSON.parse(JSON.stringify(dashboard)));
  }),

  http.post(`${base}/imports/metrics`, ({ request }) => importFile(request, "PERFORMANCE_METRICS")),
  http.post(`${base}/imports/aggregates`, ({ request }) => importFile(request, "SCORECARD_AGGREGATES")),

  http.get(`${base}/imports`, ({ request }) => {
    const denied = refused(request, "sfr3.view");
    if (denied) return denied;
    const url = new URL(request.url);
    const type = url.searchParams.get("importType");
    // The list rows are Sfr3ImportBatchDto: no issues and no issue counts.
    const rows = batches.filter((b) => !type || b.importType === type)
      .map(({ issues: _issues, issueCount: _count, issueCountsByKind: _kinds, issuesTruncated: _truncated, ...b }) => b);
    return ok(page(rows, paging(url, "ImportedAt"), ["fileName", "importType"]));
  }),
  http.get(`${base}/imports/:id`, ({ request, params }) => {
    const denied = refused(request, "sfr3.view");
    if (denied) return denied;
    const batch = batches.find((b) => b.id === Number(params.id));
    return batch ? ok(batch) : fail(404, `Sfr3ImportBatch with id ${String(params.id)} was not found.`);
  }),

  http.get(`${base}/unmatched`, ({ request }) => {
    const denied = refused(request, "sfr3.view");
    if (denied) return denied;
    const url = new URL(request.url);
    const type = url.searchParams.get("type");
    if (type && type !== "metrics" && type !== "aggregates") return invalid({ Type: ["Type must be 'metrics', 'aggregates' or empty."] });
    const rows = unmatchedRows().filter((r) => !type || r.type === type);
    return ok(page(rows, paging(url, "Period"), ["systemName", "team", "subTeam", "cadence"]));
  }),
  http.post(`${base}/unmatched/:id/link`, async ({ request, params }) => {
    const denied = refused(request, "sfr3.create");
    if (denied) return denied;
    const body = (await request.json()) as LinkSfr3RowRequest;
    await delay(800);
    const errors: Record<string, string[]> = {};
    if (body.type !== "metrics" && body.type !== "aggregates") errors.Type = ["Type must be 'metrics' or 'aggregates'."];
    if (!(body.employeeId > 0)) errors.EmployeeId = ["'Employee Id' must be greater than '0'."];
    if (Object.keys(errors).length > 0) return invalid(errors);
    const id = Number(params.id);
    const row = body.type === "metrics" ? metrics.find((m) => m.id === id && m.isCurrent) : aggregates.find((a) => a.id === id && a.isCurrent);
    if (!row) return fail(404, `${body.type === "metrics" ? "Sfr3PerformanceMetric" : "Sfr3ScorecardAggregate"} with id ${id} was not found.`);
    if (row.employeeId !== undefined) return fail(409, "This row already has an employee. Only an unmatched row can be linked.");
    if (!ROSTER_EMPLOYEE_IDS.has(body.employeeId)) return fail(409, "The employee is not on the active Team Roster.");
    // Ruling R11: that row only; other rows with the same name stay unmatched.
    if (body.type === "metrics") metrics = metrics.map((m) => (m.id === id ? { ...m, employeeId: body.employeeId } : m));
    else aggregates = aggregates.map((a) => (a.id === id ? { ...a, employeeId: body.employeeId } : a));
    return ok(undefined, "Linked.");
  }),

  // The link's employee picker (ruling R18): the roster teams' department, its teams, a team's members; never the caller.
  http.get(`${base}/dropdowns/departments`, ({ request }) => refused(request, "sfr3.create") ?? ok([ROSTER_DEPARTMENT])),
  http.get(`${base}/dropdowns/business-units`, ({ request }) => {
    const denied = refused(request, "sfr3.create");
    if (denied) return denied;
    const departmentId = Number(new URL(request.url).searchParams.get("departmentId"));
    return ok(departmentId === ROSTER_DEPARTMENT.id ? ROSTER_TEAMS : []);
  }),
  http.get(`${base}/dropdowns/employees`, ({ request }) => {
    const denied = refused(request, "sfr3.create");
    if (denied) return denied;
    const q = new URL(request.url).searchParams;
    if (!q.get("businessUnitId")) return invalid({ businessUnitId: ["The businessUnitId field is required."] });
    const team = ROSTER_TEAMS.find((t) => t.id === Number(q.get("businessUnitId")));
    const members = Number(q.get("departmentId")) === ROSTER_DEPARTMENT.id && team
      ? ROSTER.filter((m) => m.team === team.name && m.employeeId !== mockUser.referenceId) // BR-ACC-004
      : [];
    return ok(members.map((m) => ({ id: m.employeeId, name: m.name })).sort((x, y) => x.name.localeCompare(y.name) || x.id - y.id));
  }),

  http.get(`${base}/metrics`, ({ request }) => {
    const denied = refused(request, "sfr3.view");
    if (denied) return denied;
    const url = new URL(request.url);
    const rows = filterRows(metrics, url, (m) => m.startOfPeriod, (m) => m.cadence).map(strip);
    return ok(page(rows, paging(url, "StartOfPeriod"), ["systemName", "team", "subTeam", "cadence"]));
  }),
  http.get(`${base}/aggregates`, ({ request }) => {
    const denied = refused(request, "sfr3.view");
    if (denied) return denied;
    const url = new URL(request.url);
    const rows = filterRows(aggregates, url, (a) => a.month, (a) => a.scorecardCadence).map(strip);
    return ok(page(rows, paging(url, "Month"), ["systemName", "team", "subTeam", "scorecardCadence", "color"]));
  }),
];
