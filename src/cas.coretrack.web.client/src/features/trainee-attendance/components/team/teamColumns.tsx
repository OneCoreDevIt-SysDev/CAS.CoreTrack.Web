import type { ColumnDef } from "@tanstack/react-table";
import { Link } from "react-router-dom";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { selectColumn, type SelectableRows } from "@features/trainee-attendance/components/reports/reportColumns";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { reportPath } from "@features/trainee-attendance/lib/paths";
import { evrStatusTone, signingStateTone } from "@features/trainee-attendance/lib/reports";
import { TEAM_SORT_KEYS, isTeamActionable } from "@features/trainee-attendance/lib/teamReports";
import type { EvrTeamReportDto } from "@features/trainee-attendance/types";

/** Column id → the field it sorts by (client-side; see lib/teamReports.ts). */
export const teamSortKey = (columnId: string): string | undefined => TEAM_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;

/** "Awaiting you" when the caller is the head to sign; an EVR waiting on another head says whom it waits on. */
function signingCell(row: EvrTeamReportDto) {
  if (!row.signingState) return dash;
  const waitingOnOther = row.signingState === "Awaiting head" && !row.canSign && row.headName;
  return (
    <span className="inline-flex min-w-32 flex-col gap-0.5">
      <StatusBadge
        status={row.canSign ? "Awaiting you" : row.signingState}
        tone={row.canSign ? "warning" : signingStateTone(row.signingState)}
      />
      {waitingOnOther ? <span className="text-xs text-muted-foreground">Waiting on {row.headName}</span> : null}
    </span>
  );
}

interface TeamColumnsOptions {
  actionsFor: (row: EvrTeamReportDto) => RowAction[];
  /** Selection mode on: the checkbox column, for rows a bulk action applies to. */
  selection: SelectableRows | null;
  pageRows: readonly EvrTeamReportDto[];
  /** evr.view: the reference links to the EVR detail; without it, plain text (no link to a 403). */
  canView: boolean;
}

/**
 * (select, in selection mode), (untitled actions), Reference, EID, Employee, Team, Team lead, Level, Sanction, Status,
 * Signing, Issued: the old TeamEvrReportsTable's columns, with its icon buttons moved into the ⋯ menu.
 */
export function teamColumns({ actionsFor, selection, pageRows, canView }: TeamColumnsOptions): ColumnDef<EvrTeamReportDto, unknown>[] {
  return [
    ...(selection ? [selectColumn(selection, pageRows, isTeamActionable)] : []),
    {
      id: "actions",
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row }) => <RowActionsMenu label={row.original.referenceCode} actions={actionsFor(row.original)} />,
    },
    {
      id: "referenceCode", header: "Reference",
      cell: ({ row }) => (canView
        ? <Link to={reportPath(row.original.reportId)} className="font-medium whitespace-nowrap underline-offset-4 hover:underline focus-visible:underline">{row.original.referenceCode}</Link>
        : <span className="font-medium whitespace-nowrap">{row.original.referenceCode}</span>),
    },
    { id: "eid", header: "EID", cell: ({ row }) => row.original.eid || dash },
    { id: "traineeName", header: "Employee", cell: ({ row }) => <span className="whitespace-nowrap">{row.original.traineeName}</span> },
    { id: "teamName", header: "Team", cell: ({ row }) => row.original.teamName || dash },
    { id: "teamLeadName", header: "Team lead", cell: ({ row }) => <span className="whitespace-nowrap">{row.original.teamLeadName || "—"}</span> },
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
    { id: "status", header: "Status", cell: ({ row }) => <StatusBadge status={row.original.status} tone={evrStatusTone(row.original.status)} /> },
    { id: "signingState", header: "Signing", cell: ({ row }) => signingCell(row.original) },
    { id: "issuedDate", header: "Issued", cell: ({ row }) => (row.original.issuedDate ? shortDate(row.original.issuedDate) : dash) },
  ];
}
