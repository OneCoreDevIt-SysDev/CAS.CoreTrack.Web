import type { ReactNode } from "react";
import { IconCalendarPlus, IconUserMinus } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { RecordPageShell } from "@shared/coretrack/components/RecordPageShell";
import { LevelBadge, TrackerStatusBadge } from "@features/trainee-attendance/components/EvrBadges";
import { shortDate } from "@features/trainee-attendance/lib/format";
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

interface TraineeHeaderProps {
  detail: EvrTraineeDetailDto;
  canExtend: boolean;
  canRemove: boolean;
  onExtend: () => void;
  onRemove: () => void;
  children: ReactNode;
}

function Notice({ children }: { children: ReactNode }) {
  return <p role="status" className="rounded-lg border border-border bg-muted px-4 py-2.5 text-sm text-muted-foreground">{children}</p>;
}

/**
 * The record page frame for one trainee: name with the Tracker status and level, the facts strip, a notice when the
 * trainee was removed or the period is finalising, and the actions Extend training and Remove from Tracker (last, red).
 */
export function TraineeHeader({ detail, canExtend, canRemove, onExtend, onRemove, children }: TraineeHeaderProps) {
  const t = detail.trainee;
  const removed = t.trackerStatus === "Excluded";

  return (
    <RecordPageShell
      recordLabel="Trainee Detail"
      person={{
        name: t.employeeName,
        subtitle: (
          <span className="flex flex-wrap items-center gap-2">
            <TrackerStatusBadge status={t.trackerStatus} endReason={t.endReason} />
            {t.hasBeenEvaluated ? <LevelBadge level={t.currentLevel} /> : null}
            <span>{[t.eid, t.departmentName, t.teamName].filter(Boolean).join(" · ")}</span>
          </span>
        ),
      }}
      notice={
        // The removal reason is not in the DTO (endReason is an early end's reason): the notice names no reason.
        removed ? <Notice>Removed from the Tracker. Attendance is no longer tracked.</Notice>
          : t.trackerStatus === "Finalising" ? <Notice>Period ended. The summary is recorded {detail.finaliseOn ? `on ${shortDate(detail.finaliseOn)}` : "on the next detection run"}.</Notice>
          : null
      }
      actions={
        canExtend || canRemove ? (
          <>
            {canExtend ? <Button variant="outline" size="sm" onClick={onExtend}><IconCalendarPlus aria-hidden />Extend training</Button> : null}
            {canRemove ? (
              <Button variant="outline" size="sm" className="text-destructive" onClick={onRemove}><IconUserMinus aria-hidden />Remove from Tracker</Button>
            ) : null}
          </>
        ) : null
      }
      facts={[
        { label: "Date hired", value: shortDate(t.dateHired) },
        { label: "Start date", value: shortDate(t.windowStart) },
        // An early end (resigned, inactive) replaces the window's end.
        { label: t.periodEndDate ? "Ended early on" : "Window end", value: shortDate(t.periodEndDate ?? t.windowEnd) },
        { label: "Source", value: t.source === "Manual" ? "Added by hand" : "Automatic" },
        { label: "Rule set", value: `Version ${detail.ruleSetVersion}` },
      ]}
    >
      {children}
    </RecordPageShell>
  );
}
