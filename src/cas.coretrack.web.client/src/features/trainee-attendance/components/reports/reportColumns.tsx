import type { ColumnDef } from "@tanstack/react-table";
import { Checkbox } from "@shared/components/ui/checkbox";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { ReferenceCell } from "@features/trainee-attendance/components/reports/ReferenceCell";
import type { ReportSelection } from "@features/trainee-attendance/hooks/useReportSelection";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { REPORT_SORT_KEYS } from "@features/trainee-attendance/lib/reportFilters";
import { evrStatusTone, signingStateTone } from "@features/trainee-attendance/lib/reports";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

/** Column id → the field it sorts by (client-side; see lib/reportFilters.ts). */
export const reportSortKey = (columnId: string): string | undefined => REPORT_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;

/** The shared Checkbox draws its tick for "indeterminate" too; a part-selected page shows a bar instead. */
const MIXED = "data-[state=indeterminate]:border-primary data-[state=indeterminate]:bg-primary [&[data-state=indeterminate]_svg]:hidden "
  + "data-[state=indeterminate]:before:h-0.5 data-[state=indeterminate]:before:w-2 data-[state=indeterminate]:before:rounded-full "
  + "data-[state=indeterminate]:before:bg-primary-foreground";

/** What a select column reads from a selection (Violation Reports' and Team Violation Reports' selection hooks). */
export type SelectableRows = Pick<ReportSelection, "isSelected" | "toggle" | "togglePage">;

/**
 * The selection-mode checkbox column: one box per row and a page box (all / none / part). A row `selectable` rejects
 * shows a disabled box and is left out of the page box (Team Violation Reports: only rows a bulk action applies to).
 */
export function selectColumn<T extends { reportId: number; referenceCode: string }>(
  selection: SelectableRows, pageRows: readonly T[], selectable: (row: T) => boolean = () => true,
): ColumnDef<T, unknown> {
  const pageIds = pageRows.filter(selectable).map((r) => r.reportId);
  const onPage = pageIds.filter((id) => selection.isSelected(id)).length;
  return {
    id: "select",
    header: () => (
      <Checkbox
        checked={onPage === 0 ? false : onPage === pageIds.length ? true : "indeterminate"}
        disabled={pageIds.length === 0}
        className={MIXED}
        onCheckedChange={(value) => selection.togglePage(pageIds, value === true)}
        aria-label="Select every EVR on this page"
      />
    ),
    cell: ({ row }) => (
      <Checkbox
        checked={selection.isSelected(row.original.reportId)}
        disabled={!selectable(row.original)}
        onCheckedChange={(value) => selection.toggle(row.original.reportId, value === true)}
        aria-label={`Select ${row.original.referenceCode}`}
      />
    ),
  };
}

/**
 * (select, in selection mode), (untitled actions), Reference, EID, Employee, Department, Team, Level, Sanction,
 * Trigger, Dates, Status, Signing: the old EvrReportsTable's columns, with its inline buttons moved into the ⋯ menu.
 */
export function reportColumns(
  actionsFor: (row: EvrReportRowDto) => RowAction[],
  selection: ReportSelection | null,
  pageRows: readonly EvrReportRowDto[],
): ColumnDef<EvrReportRowDto, unknown>[] {
  return [
    ...(selection ? [selectColumn(selection, pageRows)] : []),
    {
      id: "actions",
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row }) => <RowActionsMenu label={row.original.referenceCode} actions={actionsFor(row.original)} />,
    },
    { id: "referenceCode", header: "Reference", cell: ({ row }) => <ReferenceCell row={row.original} /> },
    { id: "eid", header: "EID", cell: ({ row }) => row.original.eid || dash },
    { id: "employeeName", header: "Employee", cell: ({ row }) => <span className="whitespace-nowrap">{row.original.employeeName}</span> },
    { id: "departmentName", header: "Department", cell: ({ row }) => row.original.departmentName || dash },
    { id: "teamName", header: "Team", cell: ({ row }) => row.original.teamName || dash },
    { id: "level", header: "Level", cell: ({ row }) => <LevelBadge level={row.original.level} /> },
    {
      id: "effectiveSanction", header: "Sanction",
      cell: ({ row }) => (
        <span className="inline-block min-w-40">
          {row.original.effectiveSanction}
          {row.original.sanctionOverride ? <span className="text-muted-foreground"> (override)</span> : null}
        </span>
      ),
    },
    { id: "triggerCounters", header: "Trigger", cell: ({ row }) => row.original.triggerCounters || dash },
    {
      id: "occurrenceDates", header: "Dates",
      cell: ({ row }) => (row.original.occurrenceDates.length
        ? <span className="inline-block min-w-28">{row.original.occurrenceDates.map(shortDate).join(", ")}</span>
        : dash),
    },
    {
      id: "status", header: "Status",
      cell: ({ row }) => <StatusBadge status={row.original.status} tone={evrStatusTone(row.original.status)} />,
    },
    {
      id: "signingState", header: "Signing",
      cell: ({ row }) => (row.original.signingState
        ? <span title={row.original.headName ? `Head: ${row.original.headName}` : undefined}>
          <StatusBadge status={row.original.signingState} tone={signingStateTone(row.original.signingState)} />
        </span>
        : dash),
    },
  ];
}
