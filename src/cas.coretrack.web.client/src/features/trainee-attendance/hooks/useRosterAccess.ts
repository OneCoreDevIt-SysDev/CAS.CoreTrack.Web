import { useEvrAccess } from "@features/trainee-attendance/hooks/useEvrAccess";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";

/**
 * Whether the Roster and Team Roster pages may call the roster endpoints (ruling R27: evr.roster, which only Admin, OM
 * and BPM hold, plus reach All on the server). The route's PermissionGuard already needs evr.roster; this also waits
 * for the server's `canRoster` flag, so nothing is requested until both agree. `canWrite` adds a writable view (no
 * Admin preview, not HR view-only). The server still answers 403 for anyone else, and the page shows that text.
 */
export function useRosterAccess() {
  const access = useEvrAccess();
  const canRoster = access.can(EVR_PERMISSIONS.roster, { write: false });
  const checking = access.capabilities.isLoading;

  return {
    canRoster,
    canWrite: access.can(EVR_PERMISSIONS.roster),
    checking,
    /** The capability check finished and said no (or failed): the page shows why instead of a table. */
    denied: !checking && !canRoster,
    capabilityError: access.capabilities.isError ? access.capabilities.error : null,
    retryCapabilities: () => void access.capabilities.refetch(),
  };
}

export type RosterAccess = ReturnType<typeof useRosterAccess>;
