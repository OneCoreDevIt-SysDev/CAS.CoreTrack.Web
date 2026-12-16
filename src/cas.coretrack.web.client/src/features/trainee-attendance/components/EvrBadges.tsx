import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LEVEL4_SOLID_CLASS, levelLabel, levelTone } from "@features/trainee-attendance/lib/levels";
import { trackerStatusLabel, trackerStatusTone } from "@features/trainee-attendance/lib/format";

/** An attendance level pill ("Clean", "Level 1" … "Level 4") on the calm level scale (lib/levels.ts). */
export function LevelBadge({ level }: { level: number }) {
  return <StatusBadge status={levelLabel(level)} tone={levelTone(level)} className={level >= 4 ? LEVEL4_SOLID_CLASS : undefined} />;
}

/**
 * The Tracker status pill. Excluded reads "Removed" with the tooltip "Removed from the Tracker": `endReason` is an early
 * end's reason, not the removal reason (which the row does not carry), so it is shown for the other statuses only.
 */
export function TrackerStatusBadge({ status, endReason }: { status: string; endReason?: string | null }) {
  const title = status === "Excluded" ? "Removed from the Tracker" : endReason ?? undefined;
  return (
    <span title={title}>
      <StatusBadge status={trackerStatusLabel(status)} tone={trackerStatusTone(status)} />
    </span>
  );
}
