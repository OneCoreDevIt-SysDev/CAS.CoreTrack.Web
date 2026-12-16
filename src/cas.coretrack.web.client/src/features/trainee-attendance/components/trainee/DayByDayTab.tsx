import { useState } from "react";
import { Skeleton } from "@shared/components/ui/skeleton";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { PILL_CLASS, SELECTED_CLASS } from "@shared/coretrack/lib/pill";
import { cn } from "@shared/lib/cn";
import { LoadError } from "@features/scorecards/components/LoadError";
import { SimpleTable, type SimpleColumn } from "@features/trainee-attendance/components/common/SimpleTable";
import {
  DAY_FILTERS, classificationLabel, classificationTone, filterDays, type DayFilterKey,
} from "@features/trainee-attendance/lib/days";
import { clockTime, shortDate } from "@features/trainee-attendance/lib/format";
import { useEvrDays } from "@features/trainee-attendance/queries";
import type { EvrTraineeDayDto } from "@features/trainee-attendance/types";

const dash = <span className="text-muted-foreground">—</span>;

const COLUMNS: SimpleColumn<EvrTraineeDayDto>[] = [
  { id: "date", header: "Date", cell: (d) => <span className="whitespace-nowrap">{shortDate(d.shiftDate)}</span> },
  { id: "mnl", header: "Manila date", cell: (d) => (d.mnlShiftDate ? <span className="whitespace-nowrap">{shortDate(d.mnlShiftDate)}</span> : dash) },
  { id: "schedule", header: "Schedule", cell: (d) => <span className="whitespace-nowrap">{clockTime(d.scheduledStart)}</span> },
  { id: "effective", header: "Effective start", cell: (d) => <span className="whitespace-nowrap">{clockTime(d.effectiveStart)}</span> },
  { id: "clockIn", header: "Clock-in", cell: (d) => <span className="whitespace-nowrap">{clockTime(d.actualClockIn)}</span> },
  { id: "late", header: "Min late", className: "text-right", cell: (d) => (d.minutesLate ?? null) === null ? dash : <span className="tabular-nums">{d.minutesLate}</span> },
  {
    id: "classification", header: "Classification",
    cell: (d) => (
      <span className="flex flex-wrap items-center gap-2 whitespace-nowrap">
        <StatusBadge status={classificationLabel(d.classification)} tone={classificationTone(d.classification)} />
        {!d.isSettled ? <span className="text-xs text-muted-foreground">not settled yet</span> : null}
      </span>
    ),
  },
  { id: "tag", header: "Source tag", cell: (d) => d.scheduleTagName || dash },
];

/** Day by day (old TraineeDetail "days" tab): pill filters with counts, newest day first, 15 a page. */
export function DayByDayTab({ enrolmentId }: { enrolmentId: number }) {
  const days = useEvrDays(enrolmentId);
  const [filter, setFilter] = useState<DayFilterKey>("violations");
  const { rows, counts, empty } = filterDays(days.data ?? [], filter);

  if (days.isLoading) return <Skeleton className="h-40 w-full" aria-label="Loading the days" />;
  if (days.isError) return <LoadError error={days.error} what="the days" onRetry={() => void days.refetch()} />;

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        <div className="flex flex-wrap gap-2" role="group" aria-label="Filter days">
          {DAY_FILTERS.map((f) => (
            <button
              key={f.key} type="button" aria-pressed={filter === f.key} data-selected={filter === f.key || undefined}
              className={cn(PILL_CLASS, SELECTED_CLASS)} onClick={() => setFilter(f.key)}
            >
              {f.label} <span className="tabular-nums">({counts[f.key]})</span>
            </button>
          ))}
        </div>
        <span className="text-xs text-muted-foreground sm:ml-auto">Days in the last few days count once they settle.</span>
      </div>
      <SimpleTable
        key={filter} caption="Day by day" columns={COLUMNS} rows={rows} rowKey={(d) => d.shiftDate}
        emptyMessage={empty} pageSize={15} noun="days"
      />
    </div>
  );
}
