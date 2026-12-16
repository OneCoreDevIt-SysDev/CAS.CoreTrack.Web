import type { ColumnDef } from "@tanstack/react-table";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import type { StatusTone } from "@shared/coretrack/lib/status";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { CERTIFICATION_SORT_KEYS } from "@features/trainee-attendance/lib/certificationSummary";
import { formatScore, shortDate } from "@features/trainee-attendance/lib/format";
import { levelLabel } from "@features/trainee-attendance/lib/levels";
import type { EvrCertificationRowDto } from "@features/trainee-attendance/types";

/** Column id → the field it sorts by (client-side; see lib/certificationSummary.ts). */
export const certificationSortKey = (columnId: string): string | undefined => CERTIFICATION_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;
const num = (value: number) => <span className="tabular-nums">{value}</span>;
const nowrap = (text: string) => <span className="whitespace-nowrap">{text}</span>;

/** End type as the server sends it: live rows (In training, Finalising) read apart from the frozen ones. */
const END_TYPE_TONE: Record<string, StatusTone> = {
  Completed: "success", "Ended early": "neutral", "In training": "info", Finalising: "warning",
};

function endTypeCell(row: EvrCertificationRowDto) {
  return (
    <span title={row.endReason ?? undefined}>
      <StatusBadge status={row.endType} tone={END_TYPE_TONE[row.endType] ?? "neutral"} />
    </span>
  );
}

/**
 * (untitled actions), EID, Trainee, Department / Team, Date hired, Day, Window, Period end, End type, Level, Score,
 * Absences, Lates, Late min, EVRs issued / signed / open, Highest issued, Finalised: the old CertificationTable.
 */
export function certificationColumns(actionsFor: (row: EvrCertificationRowDto) => RowAction[]): ColumnDef<EvrCertificationRowDto, unknown>[] {
  return [
    {
      id: "actions",
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row }) => <RowActionsMenu label={row.original.traineeName} actions={actionsFor(row.original)} />,
    },
    { id: "eid", header: "EID", cell: ({ row }) => row.original.eid || dash },
    {
      id: "traineeName", header: "Trainee",
      cell: ({ row }) => (
        <span className="flex items-center gap-2 whitespace-nowrap">
          <span className="font-medium">{row.original.traineeName}</span>
          {row.original.recomputeCount > 0 ? (
            <span title={row.original.lastRecomputeReason ?? undefined}><StatusBadge status="Recomputed" tone="neutral" /></span>
          ) : null}
        </span>
      ),
    },
    {
      id: "departmentName", header: "Department / Team",
      cell: ({ row }) => [row.original.departmentName, row.original.teamName].filter(Boolean).join(" / ") || dash,
    },
    { id: "dateHired", header: "Date hired", cell: ({ row }) => (row.original.dateHired ? nowrap(shortDate(row.original.dateHired)) : dash) },
    { id: "dayNumber", header: "Day", cell: ({ row }) => nowrap(`${row.original.dayNumber} / ${row.original.windowDays}`) },
    {
      id: "windowStart", header: "Window",
      cell: ({ row }) => nowrap(`${shortDate(row.original.windowStart)} – ${shortDate(row.original.windowEnd)}`),
    },
    { id: "periodEnd", header: "Period end", cell: ({ row }) => nowrap(shortDate(row.original.periodEnd)) },
    { id: "endType", header: "End type", cell: ({ row }) => endTypeCell(row.original) },
    {
      id: "finalLevel", header: "Level",
      cell: ({ row }) => (row.original.hasBeenEvaluated
        ? <LevelBadge level={row.original.finalLevel} />
        : <span className="whitespace-nowrap text-muted-foreground">Not evaluated</span>),
    },
    { id: "scorePercent", header: "Score", cell: ({ row }) => nowrap(formatScore(row.original)) },
    { id: "absenceCount", header: "Absences", cell: ({ row }) => num(row.original.absenceCount) },
    { id: "lateCount", header: "Lates", cell: ({ row }) => num(row.original.lateCount) },
    { id: "lateMinutesTotal", header: "Late min", cell: ({ row }) => num(row.original.lateMinutesTotal) },
    {
      id: "evrsIssued", header: "EVRs issued / signed / open",
      cell: ({ row }) => (
        <span className="whitespace-nowrap tabular-nums">
          {row.original.evrsIssued} / {row.original.evrsSigned} / {row.original.evrsOpen}
        </span>
      ),
    },
    {
      id: "highestLevelIssued", header: "Highest issued",
      cell: ({ row }) => (row.original.highestLevelIssued ? nowrap(levelLabel(row.original.highestLevelIssued)) : dash),
    },
    { id: "finalisedAt", header: "Finalised", cell: ({ row }) => (row.original.finalisedAt ? nowrap(shortDate(row.original.finalisedAt)) : dash) },
  ];
}
