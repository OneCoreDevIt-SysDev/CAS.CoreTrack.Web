import { IconLock } from "@tabler/icons-react";
import { LoadError } from "@features/scorecards/components/LoadError";
import type { RosterAccess } from "@features/trainee-attendance/hooks/useRosterAccess";

/**
 * Shown in place of a roster table when the caller may not read the roster: the capability check failed (with a retry)
 * or the server says the caller does not hold evr.roster. Renders nothing otherwise.
 */
export function RosterAccessNotice({ access }: { access: RosterAccess }) {
  if (!access.denied) return null;
  if (access.capabilityError) {
    return <LoadError error={access.capabilityError} what="your access" onRetry={access.retryCapabilities} />;
  }
  return (
    <div role="status" className="flex items-center gap-3 rounded-lg border bg-muted/40 px-4 py-3 text-sm">
      <IconLock aria-hidden className="size-4 shrink-0 text-muted-foreground" />
      <p>The roster is available to Administrators, Operations Managers and Business Process Managers only.</p>
    </div>
  );
}
