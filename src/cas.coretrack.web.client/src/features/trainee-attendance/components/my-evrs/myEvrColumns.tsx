import type { ColumnDef } from "@tanstack/react-table";
import { Link } from "react-router-dom";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { dateTime, shortDate } from "@features/trainee-attendance/lib/format";
import { MY_EVR_SORT_KEYS } from "@features/trainee-attendance/lib/myEvrs";
import { signPath } from "@features/trainee-attendance/lib/paths";
import { signingStateTone } from "@features/trainee-attendance/lib/reports";
import type { EvrMyReportDto } from "@features/trainee-attendance/types";

/** Column id → the field it sorts by (client-side; see lib/myEvrs.ts). */
export const myEvrSortKey = (columnId: string): string | undefined => MY_EVR_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;

/** The signing state, with when the head and the trainee signed in its title. */
function signingCell(row: EvrMyReportDto) {
  if (!row.signingState) return dash;
  const title = [
    row.headSignedAt ? `Head signed ${dateTime(row.headSignedAt)}` : null,
    row.traineeSignedAt ? `Trainee signed ${dateTime(row.traineeSignedAt)}` : null,
  ].filter(Boolean).join(" · ");
  return <span title={title || undefined}><StatusBadge status={row.signingState} tone={signingStateTone(row.signingState)} /></span>;
}

/**
 * (untitled actions), Reference, [Employee, Department on To sign], Level, Sanction, Issued, Signing: the old
 * EmployeeEvrsTable's columns, with its Open and Memo buttons moved into the ⋯ menu. The reference opens the sign page.
 */
export function myEvrColumns(actionsFor: (row: EvrMyReportDto) => RowAction[], showTrainee: boolean): ColumnDef<EvrMyReportDto, unknown>[] {
  return [
    {
      id: "actions",
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row }) => <RowActionsMenu label={row.original.referenceCode} actions={actionsFor(row.original)} />,
    },
    {
      id: "referenceCode", header: "Reference",
      cell: ({ row }) => (
        <Link to={signPath(row.original.reportId)} className="font-medium whitespace-nowrap underline-offset-4 hover:underline focus-visible:underline">
          {row.original.referenceCode}
        </Link>
      ),
    },
    ...(showTrainee
      ? [
        { id: "traineeName", header: "Employee", cell: ({ row }) => <span className="whitespace-nowrap">{row.original.traineeName}</span> },
        { id: "departmentName", header: "Department", cell: ({ row }) => row.original.departmentName || dash },
      ] satisfies ColumnDef<EvrMyReportDto, unknown>[]
      : []),
    { id: "level", header: "Level", cell: ({ row }) => <LevelBadge level={row.original.level} /> },
    { id: "sanction", header: "Sanction", cell: ({ row }) => <span className="inline-block min-w-40">{row.original.sanction}</span> },
    { id: "issuedDate", header: "Issued", cell: ({ row }) => (row.original.issuedDate ? shortDate(row.original.issuedDate) : dash) },
    { id: "signingState", header: "Signing", cell: ({ row }) => signingCell(row.original) },
  ];
}
