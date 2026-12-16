import {
  useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult,
} from "@tanstack/react-query";
import { createCrudQueries } from "@shared/api/queryFactory";
import type { ApiError } from "@shared/api/httpClient";
import type { DropDownDto } from "@shared/types/api.types";
import { evrApi } from "@features/trainee-attendance/api";
import { MAX_PREVIEW, chunk } from "@features/trainee-attendance/lib/bulk";
import type {
  AddEvrNoteRequest,
  AddEvrRemarkRequest,
  CreateEvrRuleSetRequest,
  CreateManualEvrRequest,
  EnrolEvrTraineeRequest,
  EvrHeadCandidateDto,
  EvrMyReportDto,
  EvrSignPageDto,
  EvrTeamReportDto,
  EvrTeamReportFilter,
  EvrManualResultDto,
  EvrReasonRequest,
  EvrReportDetailDto,
  EvrReportFilter,
  EvrReportNoteDto,
  EvrReportRowDto,
  EvrSigningPreviewDto,
  AssignEvrEmployeeRosterRequest,
  EvrCapabilitiesDto,
  EvrCertificationDetailDto,
  EvrCertificationFilter,
  EvrCertificationRowDto,
  EvrDetectionRunDto,
  EvrEmployeeRosterDto,
  EvrRosterFilter,
  EvrEnrolmentResultDto,
  EvrRosterRowDto,
  EvrRosterTeamDto,
  EvrRuleSetDto,
  EvrTraineeDayDto,
  EvrTraineeDetailDto,
  EvrTraineeRemarkDto,
  EvrTrackerDto,
  EvrTrackerFilter,
  ExcludeEvrTraineeRequest,
  ExtendEvrTraineeRequest,
  OverrideEvrRequest,
  RecomputeEvrCertificationRequest,
  RunEvrDetectionRequest,
  SaveEvrRosterTeamRequest,
  UpdateEvrEmployeeRosterRequest,
} from "@features/trainee-attendance/types";

/**
 * `useDetail` (the Trainee Detail) under the "evr" key space. Every EVR read below lives under the same key, so one
 * invalidation after any write (enrol, remove, extend, remark, detection; 3b's lifecycle moves) refreshes the
 * Tracker, the open Trainee Detail, its days and the certification at once.
 */
export const evrQueries = createCrudQueries<EvrTraineeDetailDto, never, never>("evr", evrApi);

const keys = evrQueries.keys;

/** Refetches everything about Trainee Attendance (after a write, a 404 or a 409). */
export function useInvalidateEvr(): () => Promise<void> {
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: keys.all });
}

/** A mutation that refreshes every EVR read when it succeeds. */
function useEvrMutation<TVariables, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
): UseMutationResult<TResult, ApiError, TVariables> {
  const invalidate = useInvalidateEvr();
  return useMutation({ mutationFn, onSuccess: () => void invalidate() });
}

// ---- Reads -----------------------------------------------------------------------------------------------------

/** The Tracker for the server-side filters; keeps the previous rows on screen while a filter change reloads. */
export function useEvrTracker(filter: EvrTrackerFilter): UseQueryResult<EvrTrackerDto, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "tracker", filter],
    queryFn: () => evrApi.getTracker(filter),
    placeholderData: (previous) => previous,
  });
}

/** The caller's capability flags (button state only). */
export function useEvrCapabilities(): UseQueryResult<EvrCapabilitiesDto, ApiError> {
  return useQuery({ queryKey: [...keys.all, "permissions"], queryFn: () => evrApi.getCapabilities(), staleTime: 60_000 });
}

/** The Day by day tab. */
export function useEvrDays(enrolmentId: number | null): UseQueryResult<EvrTraineeDayDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "days", enrolmentId],
    queryFn: () => evrApi.getDays(enrolmentId as number),
    enabled: enrolmentId !== null && enrolmentId > 0,
  });
}

/** The rule set effective today (its settlement days set the run's last settled day). 404 when none: no retry. */
export function useActiveEvrRuleSet(enabled = true): UseQueryResult<EvrRuleSetDto, ApiError> {
  return useQuery({ queryKey: [...keys.all, "rule-sets", "active"], queryFn: () => evrApi.getActiveRuleSet(), enabled, retry: false });
}

/** The frozen certification summary with its history; only once the enrolment is Completed (404 before). */
export function useEvrCertification(enrolmentId: number, enabled: boolean): UseQueryResult<EvrCertificationDetailDto, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "certification", enrolmentId],
    queryFn: () => evrApi.getCertification(enrolmentId),
    enabled: enabled && enrolmentId > 0,
    retry: false,
  });
}

/** Roster departments (evr.roster only, ruling R27): pass `enabled` false for anyone else. */
export function useEvrRosterDepartments(enabled: boolean): UseQueryResult<DropDownDto[], ApiError> {
  return useQuery({ queryKey: [...keys.all, "roster", "departments"], queryFn: () => evrApi.getRosterDepartments(), enabled });
}

/** Team Roster teams (evr.roster only, ruling R27). */
export function useEvrRosterTeams(enabled: boolean): UseQueryResult<EvrRosterTeamDto[], ApiError> {
  return useQuery({ queryKey: [...keys.all, "roster", "teams"], queryFn: () => evrApi.getRosterTeams(), enabled });
}

/** The operations employees of one department, for Add trainee (evr.roster only, ruling R27). */
export function useEvrRosterEmployees(departmentId: number | null): UseQueryResult<EvrRosterRowDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "roster", "employees", departmentId],
    queryFn: () => evrApi.getRoster({ departmentId: departmentId as number }),
    enabled: departmentId !== null && departmentId > 0,
  });
}

// ---- Writes (each refreshes every EVR read) ----------------------------------------------------------------------

export const useEnrolEvrTrainee = () =>
  useEvrMutation<EnrolEvrTraineeRequest, EvrEnrolmentResultDto>((body) => evrApi.enrol(body));

export const useExcludeEvrTrainee = () =>
  useEvrMutation<{ id: number; body: ExcludeEvrTraineeRequest }, void>(({ id, body }) => evrApi.exclude(id, body));

export const useExtendEvrTraining = () =>
  useEvrMutation<{ id: number; body: ExtendEvrTraineeRequest }, void>(({ id, body }) => evrApi.extend(id, body));

export const useAddEvrRemark = () =>
  useEvrMutation<{ id: number; body: AddEvrRemarkRequest }, EvrTraineeRemarkDto>(({ id, body }) => evrApi.addRemark(id, body));

/** Every outcome of a run is a 200 with the run (ruling R26), so a Failed run refreshes the lists too. */
export const useRunEvrDetection = () =>
  useEvrMutation<RunEvrDetectionRequest, EvrDetectionRunDto>((body) => evrApi.runDetection(body));

// ---- Violation Reports and the EVR detail (Task 3b) ---------------------------------------------------------------

/** The Violation Reports list for the server-side filters; keeps the previous rows on screen while a filter reloads. */
export function useEvrReports(filter: EvrReportFilter): UseQueryResult<EvrReportRowDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "reports", filter],
    queryFn: () => evrApi.getReports(filter),
    placeholderData: (previous) => previous,
  });
}

/** One EVR (the detail page). A 404 is final (missing or out of scope, ADR 0006): no retry. */
export function useEvrReport(reportId: number | null): UseQueryResult<EvrReportDetailDto, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "report", reportId],
    queryFn: () => evrApi.getReport(reportId as number),
    enabled: reportId !== null && reportId > 0,
    retry: (count, error) => error.status !== 404 && error.status !== 403 && count < 2,
  });
}

/** The default head and blocker of each EVR a send would cover (1 to 50 ids per call). */
export function useEvrSigningPreview(ids: readonly number[]): UseQueryResult<EvrSigningPreviewDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "signing-preview", ids],
    queryFn: async () => {
      const pages = await Promise.all(chunk(ids, MAX_PREVIEW).map((part) => evrApi.previewSigning({ ids: part })));
      return pages.flat();
    },
    enabled: ids.length > 0,
    retry: false,
  });
}

/** Employees who could sign as head for one EVR (Send for signing's "Choose another"). */
export function useEvrHeadCandidates(reportId: number, search: string, enabled: boolean): UseQueryResult<EvrHeadCandidateDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "head-candidates", reportId, search],
    queryFn: () => evrApi.getHeadCandidates(reportId, search),
    enabled,
    placeholderData: (previous) => previous,
  });
}

export const useCreateManualEvr = () =>
  useEvrMutation<CreateManualEvrRequest, EvrManualResultDto>((body) => evrApi.createManual(body));

export const useAddEvrNote = () =>
  useEvrMutation<{ id: number; body: AddEvrNoteRequest }, EvrReportNoteDto>(({ id, body }) => evrApi.addNote(id, body));

// ---- Certification Summary, Roster and Team Roster (Task 4a) ------------------------------------------------------

/** The Certification Summary for the server-side filters; keeps the previous rows on screen while a filter reloads. */
export function useEvrCertifications(filter: EvrCertificationFilter): UseQueryResult<EvrCertificationRowDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "certifications", filter],
    queryFn: () => evrApi.getCertifications(filter),
    placeholderData: (previous) => previous,
  });
}

/** The Roster page (evr.roster only, ruling R27): department and team go to the server. */
export function useEvrRosterList(filter: EvrRosterFilter, enabled: boolean): UseQueryResult<EvrRosterRowDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "roster", "list", filter],
    queryFn: () => evrApi.getRoster(filter),
    enabled,
    placeholderData: (previous) => previous,
  });
}

/** The Team Roster's Employees tab: every operations employee and their assignment (evr.roster only). */
export function useEvrEmployeeRosters(enabled: boolean): UseQueryResult<EvrEmployeeRosterDto[], ApiError> {
  return useQuery({ queryKey: [...keys.all, "roster", "assignments"], queryFn: () => evrApi.employeeRosters.getAll(), enabled });
}

/** Team Lead and Default Team Lead choices (active HRIS employees; evr.roster only). */
export function useEvrTeamLeadCandidates(enabled: boolean): UseQueryResult<DropDownDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "roster", "lead-candidates"],
    queryFn: () => evrApi.getTeamLeadCandidates(),
    enabled,
    staleTime: 60_000,
  });
}

export const useRecomputeEvrCertification = () =>
  useEvrMutation<{ id: number; body: RecomputeEvrCertificationRequest }, EvrCertificationDetailDto>(
    ({ id, body }) => evrApi.recomputeCertification(id, body),
  );

/** Add (no id) or edit a Team Roster team. Every roster write refreshes every EVR read (team names show everywhere). */
export const useSaveEvrRosterTeam = () =>
  useEvrMutation<{ id: number | null; body: SaveEvrRosterTeamRequest }, EvrRosterTeamDto>(({ id, body }) =>
    (id === null ? evrApi.rosterTeams.create(body) : evrApi.rosterTeams.update(id, body)));

export const useDeleteEvrRosterTeam = () => useEvrMutation<number, void>((id) => evrApi.rosterTeams.remove(id));

export const useAssignEvrEmployee = () =>
  useEvrMutation<AssignEvrEmployeeRosterRequest, EvrEmployeeRosterDto>((body) => evrApi.employeeRosters.create(body));

export const useUpdateEvrAssignment = () =>
  useEvrMutation<{ id: number; body: UpdateEvrEmployeeRosterRequest }, EvrEmployeeRosterDto>(
    ({ id, body }) => evrApi.employeeRosters.update(id, body),
  );

export const useRemoveEvrAssignment = () => useEvrMutation<number, void>((id) => evrApi.employeeRosters.remove(id));

/** Override (or clear the override of) a Draft Ready EVR; resolves to the server's message. */
export const useOverrideEvr = () =>
  useEvrMutation<{ id: number; body: OverrideEvrRequest }, string>(({ id, body }) => evrApi.override(id, body));

/** The reason moves (revert, cancel, void, mark reviewed); each resolves to the server's message. */
export const useEvrReasonMove = (move: (id: number, body: EvrReasonRequest) => Promise<string>) =>
  useEvrMutation<{ id: number; body: EvrReasonRequest }, string>(({ id, body }) => move(id, body));

/** Issue, resend and regenerate: one id, no body. */
export const useEvrIdMove = <TResult,>(move: (id: number) => Promise<TResult>) => useEvrMutation<number, TResult>(move);

/**
 * Any multi-step write (Approve & issue, a bulk send) whose steps collect their own outcomes and never reject: every
 * EVR read is refreshed when it settles.
 */
export const useEvrBatch = <TVariables, TResult>(run: (variables: TVariables) => Promise<TResult>) =>
  useEvrMutation<TVariables, TResult>(run);

// ---- My EVRs, the sign page, Team Violation Reports and Rule Settings (Task 4b) -----------------------------------

/** A 403 (not a signer) or a 404 (out of reach, or not Issued / Signed) is final: no retry. */
const finalOnRefusal = (count: number, error: ApiError) => error.status !== 404 && error.status !== 403 && count < 2;

/** My EVRs: the caller's own Issued and Signed EVRs (evr.acknowledge). */
export function useMyEvrs(): UseQueryResult<EvrMyReportDto[], ApiError> {
  return useQuery({ queryKey: [...keys.all, "signing", "my"], queryFn: () => evrApi.getMyEvrs() });
}

/** EVRs waiting on the caller as head (or as trainee after the head); `includeSigned` adds the rest. */
export function useEvrsToSign(includeSigned: boolean): UseQueryResult<EvrMyReportDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "signing", "to-sign", includeSigned],
    queryFn: () => evrApi.getEvrsToSign(includeSigned),
    placeholderData: (previous) => previous,
  });
}

/** The sign page of one EVR. */
export function useEvrSignPage(reportId: number | null): UseQueryResult<EvrSignPageDto, ApiError> {
  return useQuery({
    queryKey: [...keys.all, "signing", "page", reportId],
    queryFn: () => evrApi.getSignPage(reportId as number),
    enabled: reportId !== null && reportId > 0,
    retry: finalOnRefusal,
  });
}

/**
 * The memo PDF shown on the sign page, keyed by the signatures present (`memoVersion`): it renders again once someone
 * signs, because the memo carries the signatures. Deliberately outside the "evr" key root: refreshing the EVR reads
 * after a write must not render the old version's memo once more before the new version's key takes over.
 */
export function useEvrSignMemo(reportId: number, version: string, enabled: boolean) {
  return useQuery({
    queryKey: ["evr-sign-memo", reportId, version],
    queryFn: () => evrApi.downloadSignMemo(reportId),
    enabled,
    retry: false,
    staleTime: Infinity,
  });
}

/** Team Violation Reports for the server's status filter; keeps the previous rows on screen while it reloads. */
export function useEvrTeamReports(filter: EvrTeamReportFilter): UseQueryResult<EvrTeamReportDto[], ApiError> {
  return useQuery({
    queryKey: [...keys.all, "team", filter],
    queryFn: () => evrApi.getTeamReports(filter),
    placeholderData: (previous) => previous,
  });
}

/** Every rule set version, newest first (evr.view). */
export function useEvrRuleSets(): UseQueryResult<EvrRuleSetDto[], ApiError> {
  return useQuery({ queryKey: [...keys.all, "rule-sets", "all"], queryFn: () => evrApi.getRuleSets() });
}

/** Signs as the head or as the trainee; resolves to the server's message. */
export const useSignEvr = () =>
  useEvrMutation<{ id: number; role: "Head" | "Trainee"; signature: string; explanation: string | null }, string>(
    ({ id, role, signature, explanation }) =>
      (role === "Head" ? evrApi.signAsHead(id, signature) : evrApi.signAsTrainee(id, { signature, explanation })),
  );

/** A new rule set version (evr.settings). */
export const useCreateEvrRuleSet = () =>
  useEvrMutation<CreateEvrRuleSetRequest, EvrRuleSetDto>((body) => evrApi.createRuleSet(body));
