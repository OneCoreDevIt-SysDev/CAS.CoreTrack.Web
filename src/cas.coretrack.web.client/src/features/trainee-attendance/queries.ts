import {
  useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult,
} from "@tanstack/react-query";
import { createCrudQueries } from "@shared/api/queryFactory";
import type { ApiError } from "@shared/api/httpClient";
import type { DropDownDto } from "@shared/types/api.types";
import { evrApi } from "@features/trainee-attendance/api";
import type {
  AddEvrRemarkRequest,
  EnrolEvrTraineeRequest,
  EvrCapabilitiesDto,
  EvrCertificationDetailDto,
  EvrDetectionRunDto,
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
  RunEvrDetectionRequest,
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
