import {
  useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult,
} from "@tanstack/react-query";
import { createCrudQueries } from "@shared/api/queryFactory";
import type { ApiError } from "@shared/api/httpClient";
import type { DataTableResponse, DropDownDto } from "@shared/types/api.types";
import { sfr3Api } from "@features/sfr3/api";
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

/**
 * The key space ("sfr3", ...) and its invalidation. The factory's CRUD hooks are not endpoints here (see api.ts);
 * only `keys` is used, so an import or a link refreshes the dashboard, the lists, the batches and the unmatched rows.
 */
export const sfr3Queries = createCrudQueries<Sfr3ImportBatchDetailDto, never, never>("sfr3", sfr3Api);

const keys = sfr3Queries.keys;

/** Refetches everything about SFR3 (after an import or a link). */
export function useInvalidateSfr3(): () => Promise<void> {
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: keys.all });
}

/**
 * The analytic dashboard, keyed by grain + period. The previous answer stays on screen while a new grain or period
 * loads (`isPlaceholderData`), so the tabs never flash empty.
 */
export function useSfr3Dashboard(params: Sfr3DashboardRequest): UseQueryResult<Sfr3DashboardDto, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "dashboard", params.grain ?? "", params.period ?? ""],
    queryFn: () => sfr3Api.getDashboard(params),
    placeholderData: (previous) => previous,
  });
}

/** Import batches (history), paged; keeps the previous page on screen while the next loads. */
export function useSfr3Batches(params: Sfr3ImportBatchTableRequest): UseQueryResult<DataTableResponse<Sfr3ImportBatchDto>, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "imports", params],
    queryFn: () => sfr3Api.getBatches(params),
    placeholderData: (previous) => previous,
  });
}

/** One batch with its issues (the import result dialog reopened from history). */
export function useSfr3Batch(id: number | null): UseQueryResult<Sfr3ImportBatchDetailDto, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "imports", "detail", id],
    queryFn: () => sfr3Api.getBatch(id as number),
    enabled: id !== null && id > 0,
  });
}

export function useSfr3Unmatched(params: Sfr3UnmatchedTableRequest): UseQueryResult<DataTableResponse<Sfr3UnmatchedRowDto>, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "unmatched", params],
    queryFn: () => sfr3Api.getUnmatched(params),
    placeholderData: (previous) => previous,
  });
}

export function useSfr3Metrics(params: Sfr3RowTableRequest): UseQueryResult<DataTableResponse<Sfr3MetricRowDto>, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "metrics", params],
    queryFn: () => sfr3Api.getMetrics(params),
    placeholderData: (previous) => previous,
  });
}

export function useSfr3Aggregates(params: Sfr3RowTableRequest): UseQueryResult<DataTableResponse<Sfr3AggregateRowDto>, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "aggregates", params],
    queryFn: () => sfr3Api.getAggregates(params),
    placeholderData: (previous) => previous,
  });
}

/** Uploads the Performance Metrics .xlsx; refetches every SFR3 key on success (BR-SFR3-005: new current rows). */
export function useImportSfr3Metrics(): UseMutationResult<Sfr3ImportBatchDetailDto, ApiError, File> {
  const invalidate = useInvalidateSfr3();
  return useMutation({ mutationFn: (file) => sfr3Api.importMetrics(file), onSuccess: invalidate });
}

/** Uploads the Scorecard Aggregate .xlsx; refetches every SFR3 key on success. */
export function useImportSfr3Aggregates(): UseMutationResult<Sfr3ImportBatchDetailDto, ApiError, File> {
  const invalidate = useInvalidateSfr3();
  return useMutation({ mutationFn: (file) => sfr3Api.importAggregates(file), onSuccess: invalidate });
}

/** Links an unmatched row to an employee (BR-SFR3-004, ruling R11); refetches every SFR3 key on success. */
export function useLinkSfr3Row(): UseMutationResult<void, ApiError, { id: number; body: LinkSfr3RowRequest }> {
  const invalidate = useInvalidateSfr3();
  return useMutation({ mutationFn: ({ id, body }) => sfr3Api.link(id, body), onSuccess: invalidate });
}

/** The link's Department picker (ruling R18); only an `sfr3.create` holder's link dialog asks for it. */
export function useSfr3LinkDepartments(): UseQueryResult<DropDownDto[], ApiError> {
  return useQuery({ queryKey: [...keys.all, "dropdowns", "departments"], queryFn: () => sfr3Api.getLinkDepartments() });
}

export function useSfr3LinkBusinessUnits(departmentId: number | null): UseQueryResult<DropDownDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "dropdowns", "business-units", departmentId],
    queryFn: () => sfr3Api.getLinkBusinessUnits(departmentId as number),
    enabled: departmentId !== null && departmentId > 0,
  });
}

/** The roster members of one team, never the caller (BR-ACC-004): both ids are needed. */
export function useSfr3LinkEmployees(departmentId: number | null, businessUnitId: number | null): UseQueryResult<DropDownDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "dropdowns", "employees", departmentId, businessUnitId],
    queryFn: () => sfr3Api.getLinkEmployees(departmentId as number, businessUnitId as number),
    enabled: departmentId !== null && departmentId > 0 && businessUnitId !== null && businessUnitId > 0,
  });
}
