import { createCrudApi } from "@shared/api/crudFactory";
import { request, requestVoid } from "@shared/api/httpClient";
import type { DataTableResponse, DropDownDto } from "@shared/types/api.types";
import type {
  LinkSfr3RowRequest,
  Sfr3AggregateRowDto,
  Sfr3DashboardDto,
  Sfr3DashboardRequest,
  Sfr3ImportBatchDetailDto,
  Sfr3ImportBatchDto,
  Sfr3ImportBatchTableRequest,
  Sfr3MetricRowDto,
  Sfr3RowTableRequest,
  Sfr3UnmatchedRowDto,
  Sfr3UnmatchedTableRequest,
} from "@features/sfr3/types";

const base = "/api/sfr3";

/**
 * `Sfr3Controller` (`api/sfr3`). The factory is spread for its resource name only: SFR3 has no CRUD surface
 * (BR-SFR3-007: no edit or delete of an imported row), so none of `getAll`, `getById`, `getDropDown`, `getTable`,
 * `create`, `update` or `remove` is an endpoint and the create/update payloads are `never`. Every read below is a
 * GET whose DataTableRequest travels in the QUERY STRING (`[FromQuery]` on the server), not the POST /table body
 * the factory's `getTable` sends, hence the typed functions next to it.
 */
const crud = createCrudApi<Sfr3ImportBatchDetailDto, never, never>("sfr3");

/**
 * An import parses and saves up to 20 MB of rows in one request; the shared client's 30 s default would give up on a
 * large file the server is still importing (the batch is then saved without the user seeing its result).
 */
const IMPORT_TIMEOUT_MS = 120_000;

/** The .xlsx in the `file` field, as `IFormFile? file` binds it. */
function fileForm(file: File): FormData {
  const body = new FormData();
  body.append("file", file);
  return body;
}

export const sfr3Api = {
  ...crud,

  /** GET /dashboard?grain=&period=: the whole analytic read model (ruling R7). 400 on a bad grain or period. */
  getDashboard: (params: Sfr3DashboardRequest) =>
    request<Sfr3DashboardDto>({ url: `${base}/dashboard`, method: "GET", params }),

  /** POST /imports/metrics (sfr3.create): the Performance Metrics .xlsx; answers the batch with its issues. */
  importMetrics: (file: File) =>
    request<Sfr3ImportBatchDetailDto>({ url: `${base}/imports/metrics`, method: "POST", data: fileForm(file), timeout: IMPORT_TIMEOUT_MS }),

  /** POST /imports/aggregates (sfr3.create): the Scorecard Aggregate .xlsx. */
  importAggregates: (file: File) =>
    request<Sfr3ImportBatchDetailDto>({ url: `${base}/imports/aggregates`, method: "POST", data: fileForm(file), timeout: IMPORT_TIMEOUT_MS }),

  /** GET /imports: the import batches, newest first by default; `importType` narrows. */
  getBatches: (params: Sfr3ImportBatchTableRequest) =>
    request<DataTableResponse<Sfr3ImportBatchDto>>({ url: `${base}/imports`, method: "GET", params }),

  /** GET /imports/{id}: one batch with its counts and row issues (404 when there is none). */
  getBatch: (id: number) => request<Sfr3ImportBatchDetailDto>({ url: `${base}/imports/${id}`, method: "GET" }),

  /** GET /unmatched: current rows with no employee id from both tables; `type` narrows (BR-SFR3-004). */
  getUnmatched: (params: Sfr3UnmatchedTableRequest) =>
    request<DataTableResponse<Sfr3UnmatchedRowDto>>({ url: `${base}/unmatched`, method: "GET", params }),

  /** POST /unmatched/{id}/link (sfr3.create): sets EmployeeId on that row only (ruling R11). 404 / 409 / 400. */
  link: (id: number, body: LinkSfr3RowRequest) =>
    requestVoid({ url: `${base}/unmatched/${id}/link`, method: "POST", data: body }),

  /** GET /dropdowns/departments (sfr3.create): the link's roster picker, ruling R18 (ADR 0011). Never lists the caller. */
  getLinkDepartments: () => request<DropDownDto[]>({ url: `${base}/dropdowns/departments`, method: "GET" }),

  /** GET /dropdowns/business-units?departmentId= (sfr3.create): the active roster teams of the department. */
  getLinkBusinessUnits: (departmentId: number) =>
    request<DropDownDto[]>({ url: `${base}/dropdowns/business-units`, method: "GET", params: { departmentId } }),

  /** GET /dropdowns/employees?departmentId=&businessUnitId= (sfr3.create): that team's roster members, never the caller (BR-ACC-004). */
  getLinkEmployees: (departmentId: number, businessUnitId: number) =>
    request<DropDownDto[]>({ url: `${base}/dropdowns/employees`, method: "GET", params: { departmentId, businessUnitId } }),

  /** GET /metrics: the read-only Performance Metrics list (current rows, ruling R6). */
  getMetrics: (params: Sfr3RowTableRequest) =>
    request<DataTableResponse<Sfr3MetricRowDto>>({ url: `${base}/metrics`, method: "GET", params }),

  /** GET /aggregates: the read-only Scorecard Aggregate list (current rows, ruling R6). */
  getAggregates: (params: Sfr3RowTableRequest) =>
    request<DataTableResponse<Sfr3AggregateRowDto>>({ url: `${base}/aggregates`, method: "GET", params }),
};
