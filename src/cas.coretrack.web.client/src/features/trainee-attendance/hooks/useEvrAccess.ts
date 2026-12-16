import { usePermission } from "@shared/hooks/usePermission";
import { useIsReadOnlyView } from "@shared/coretrack/lib/readOnlyView";
import { CAPABILITY_FOR, type EvrPermission } from "@features/trainee-attendance/lib/permissions";
import { useEvrCapabilities } from "@features/trainee-attendance/queries";

/**
 * What the caller may be offered on a Trainee Attendance page. An action shows only when the token holds the
 * permission (the `<Can>` check) AND the server's capability flag agrees (GET api/evr/trainees/permissions), and a
 * write also needs a writable view (no Admin preview, not HR view-only). UI only: the server is the gate
 * (403 / 404 / 409) and its answer is shown when a race slips past this.
 */
export function useEvrAccess() {
  const capabilities = useEvrCapabilities();
  const { has } = usePermission();
  const readOnly = useIsReadOnlyView();

  function can(permission: EvrPermission, { write = true }: { write?: boolean } = {}): boolean {
    return has(permission) && capabilities.data?.[CAPABILITY_FOR[permission]] === true && !(write && readOnly);
  }

  return { can, readOnly, capabilities };
}

export type EvrAccess = ReturnType<typeof useEvrAccess>;
