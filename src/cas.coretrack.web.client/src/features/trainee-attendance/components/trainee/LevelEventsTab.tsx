import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import type { StatusTone } from "@shared/coretrack/lib/status";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { SimpleTable, type SimpleColumn } from "@features/trainee-attendance/components/common/SimpleTable";
import { dateTime, shortDate } from "@features/trainee-attendance/lib/format";
import type { EvrLevelEventDto } from "@features/trainee-attendance/types";

const EVENT_STATUS: Record<string, { label: string; tone: StatusTone }> = {
  Pending: { label: "Pending", tone: "warning" },
  Consumed: { label: "Consumed", tone: "success" },
  NeedsReview: { label: "Needs review", tone: "warning" },
  Withdrawn: { label: "Withdrawn", tone: "neutral" },
};

const dash = <span className="text-muted-foreground">—</span>;

const COLUMNS: SimpleColumn<EvrLevelEventDto>[] = [
  { id: "detected", header: "Detected", cell: (e) => <span className="whitespace-nowrap">{shortDate(e.createdAt)}</span> },
  { id: "level", header: "Level", cell: (e) => <LevelBadge level={e.level} /> },
  { id: "from", header: "From", cell: (e) => `L${e.previousLevel}` },
  { id: "skipped", header: "Skipped", cell: (e) => e.skippedLevels || dash },
  { id: "trigger", header: "Trigger", cell: (e) => e.triggerCounters || dash },
  {
    id: "counts", header: "Counts",
    cell: (e) => <span className="whitespace-nowrap">{e.absenceCount} abs · {e.lateCount} late · {e.lateMinutesTotal} min</span>,
  },
  {
    id: "status", header: "Status",
    cell: (e) => {
      const status = EVENT_STATUS[e.status] ?? { label: e.status, tone: "neutral" as const };
      return <StatusBadge status={status.label} tone={status.tone} />;
    },
  },
  { id: "alert", header: "Level 4 alert", cell: (e) => (e.alertSentAt ? <span className="whitespace-nowrap">{dateTime(e.alertSentAt)}</span> : dash) },
];

/** Level events (old LevelEventsTable): each time the trainee entered a higher level, newest first. */
export function LevelEventsTab({ events }: { events: readonly EvrLevelEventDto[] }) {
  const rows = [...events].sort((a, b) => b.createdAt.localeCompare(a.createdAt) || b.levelEventId - a.levelEventId);
  return (
    <div className="space-y-3">
      <p className="text-sm text-muted-foreground">Raised when the trainee enters a higher level.</p>
      <SimpleTable
        caption="Level events" columns={COLUMNS} rows={rows} rowKey={(e) => e.levelEventId}
        emptyMessage="No level reached so far." pageSize={10} noun="events"
      />
    </div>
  );
}
