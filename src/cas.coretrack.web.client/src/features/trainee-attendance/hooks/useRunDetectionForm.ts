import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { ApiError } from "@shared/api/httpClient";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { manilaToday } from "@features/trainee-attendance/lib/dates";
import { STILL_RUNNING_MESSAGE, detectionDefaults, lastSettledDay } from "@features/trainee-attendance/lib/detection";
import {
  useEvrRosterDepartments, useEvrRosterTeams, useInvalidateEvr, useRunEvrDetection,
} from "@features/trainee-attendance/queries";
import { runDetectionSchema, type RunDetectionValues } from "@features/trainee-attendance/schema";
import type { EvrDetectionRunDto } from "@features/trainee-attendance/types";

const FIELDS = Object.keys(runDetectionSchema.fields);

/**
 * Run detection (BR-EVR-003, ruling R5: on demand): a date range, and optionally a department (HRIS) and a Team Roster
 * team, from the roster pickers (`withPickers`: evr.roster, held by the same Admin/OM/BPM as evr.detect, ruling R27).
 * The dialog stays open and shows the run (ruling R26 branches) so it can be read and run again; a 409 (a run in
 * progress, no rule set) or a no-response ("still running") shows as the failure. `settlementDays` is the active rule
 * set's (undefined when none is effective today), read before the form starts so its defaults are right.
 */
export function useRunDetectionForm(settlementDays: number | undefined, withPickers: boolean, onClose: () => void) {
  const run = useRunEvrDetection();
  const invalidate = useInvalidateEvr();
  const departments = useEvrRosterDepartments(withPickers);
  const teams = useEvrRosterTeams(withPickers);
  const [result, setResult] = useState<EvrDetectionRunDto | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  const today = manilaToday();
  const lastSettled = lastSettledDay(today, settlementDays);
  const form = useForm<RunDetectionValues>({ resolver: yupResolver(runDetectionSchema), defaultValues: detectionDefaults(lastSettled) });
  const [departmentId, teamId] = useWatch({ control: form.control, name: ["departmentId", "teamId"] });
  const teamOptions = (teams.data ?? [])
    .filter((team) => !(departmentId > 0) || team.departmentId === departmentId)
    .map((team) => ({ id: team.teamId, name: team.teamName }));

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    setResult(null);
    try {
      setResult(await run.mutateAsync({
        rangeStart: values.rangeStart,
        rangeEnd: values.rangeEnd,
        departmentId: values.departmentId > 0 ? values.departmentId : null,
        teamId: values.teamId > 0 ? values.teamId : null,
      }));
    } catch (error) {
      if (applyServerErrors(form, FIELDS, error)) return;
      const noAnswer = error instanceof ApiError && error.status === 0;
      setFailure(noAnswer ? STILL_RUNNING_MESSAGE : apiErrorMessage(error, "Detection could not be started. Please try again."));
      if (noAnswer) void invalidate();
    }
  });

  function changeDepartment(id: number | null) {
    form.setValue("departmentId", id ?? 0);
    form.setValue("teamId", 0); // a team of the old department would narrow the run to nobody
  }

  function close() {
    if (!form.formState.isSubmitting) onClose();
  }

  return {
    form, submit, close, result, failure, isRunning: form.formState.isSubmitting, lastSettled,
    departments, teamOptions, teams, departmentId, teamId, changeDepartment,
    changeTeam: (id: number | null) => form.setValue("teamId", id ?? 0),
  };
}
