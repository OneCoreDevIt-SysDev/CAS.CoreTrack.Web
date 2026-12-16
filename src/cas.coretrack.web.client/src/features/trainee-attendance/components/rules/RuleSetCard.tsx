import { useId } from "react";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { cn } from "@shared/lib/cn";
import { SimpleTable, type SimpleColumn } from "@features/trainee-attendance/components/common/SimpleTable";
import { dateTime, plural, shortDate } from "@features/trainee-attendance/lib/format";
import { boundText } from "@features/trainee-attendance/lib/ruleSettings";
import type { EvrRuleLevelDto, EvrRuleSetDto } from "@features/trainee-attendance/types";

/** The old LEVEL_COLUMNS, plus the certification effect each level carries. */
const LEVEL_COLUMNS: readonly SimpleColumn<EvrRuleLevelDto>[] = [
  { id: "level", header: "Level", cell: (l) => l.level, className: "text-center" },
  { id: "absences", header: "Absences", cell: (l) => boundText(l.minAbsences, "≥"), className: "whitespace-nowrap" },
  { id: "tardiness", header: "Tardiness", cell: (l) => boundText(l.minLateCount, "≥"), className: "whitespace-nowrap" },
  { id: "late", header: "Late time", cell: (l) => boundText(l.minLateMinutesExclusive, ">", " min"), className: "whitespace-nowrap" },
  {
    id: "score", header: "Score", className: "whitespace-nowrap",
    cell: (l) => (l.scorePercent === null || l.scorePercent === undefined ? "Below Certification Threshold" : `${Number(l.scorePercent)}%`),
  },
  { id: "sanction", header: "Sanction", cell: (l) => <span className="inline-block min-w-40">{l.sanctionName}</span> },
  {
    id: "effect", header: "Certification effect",
    cell: (l) => <span className="inline-block min-w-64 text-muted-foreground">{l.certificationEffectText || "—"}</span>,
  },
];

/**
 * One rule set version: its settings, where it applies, and its levels. The version in effect today is marked and
 * ringed; a version whose effective date is still ahead is marked Scheduled. The campaign map is shown read-only
 * (ruling R12: no map editor in this plan); DraftOnSameLevelOccurrence is never shown (ruling R13 (bp)).
 */
export function RuleSetCard({ set, inEffect, today }: { set: EvrRuleSetDto; inEffect: boolean; today: string }) {
  const titleId = useId();
  const facts = [
    ["Effective", shortDate(set.effectiveDate)],
    ["Grace", `${set.graceMinutes} min`],
    ["Settlement", plural(set.settlementDays, "day")],
    ["Score weight", `${Number(set.scoreWeightPercent)}%`],
    ["Applies to", set.departmentIds.length === 0 ? "All campaigns (global)" : `${plural(set.departmentIds.length, "mapped campaign")}`],
    ["Created", dateTime(set.createdAt)],
  ] as const;

  return (
    <section
      aria-labelledby={titleId}
      className={cn("min-w-0 space-y-4 rounded-xl bg-card p-4 text-card-foreground ring-1 ring-foreground/10 sm:p-5", inEffect && "ring-2 ring-primary/30")}
    >
      <div className="flex flex-wrap items-center gap-2">
        <h2 id={titleId} className="text-base font-semibold">Version {set.version}</h2>
        {inEffect ? <StatusBadge status="In effect" tone="success" /> : null}
        {set.effectiveDate > today ? <StatusBadge status="Scheduled" tone="info" /> : null}
      </div>
      <dl className="grid grid-cols-2 gap-x-6 gap-y-2 text-sm sm:grid-cols-3 lg:grid-cols-6">
        {facts.map(([label, value]) => (
          <div key={label} className="min-w-0">
            <dt className="text-xs text-muted-foreground">{label}</dt>
            <dd className="break-words">{value}</dd>
          </div>
        ))}
      </dl>
      <SimpleTable
        caption={`Version ${set.version} levels`} columns={LEVEL_COLUMNS} rows={set.levels} rowKey={(l) => l.level}
        emptyMessage="This version has no levels."
      />
    </section>
  );
}
