import {
  IconArrowBackUp, IconBan, IconCircleCheck, IconEye, IconFileDownload, IconFileSpark, IconMailForward, IconListCheck,
  IconCertificate, IconSend, IconSendOff,
} from "@tabler/icons-react";
import { useNavigate } from "react-router-dom";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { useEvrAccess } from "@features/trainee-attendance/hooks/useEvrAccess";
import type { ReportCommands } from "@features/trainee-attendance/hooks/useReportCommands";
import type { ReportDialogs } from "@features/trainee-attendance/hooks/useReportDialogs";
import { reportPath } from "@features/trainee-attendance/lib/paths";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { reportAbilities, type ReportGrants } from "@features/trainee-attendance/lib/reports";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

/** The caller's EVR grants for the lifecycle actions (permission, capability flag, writable view). */
export function useReportGrants(): ReportGrants & { note: boolean; canSelect: boolean } {
  const { can } = useEvrAccess();
  const approve = can(EVR_PERMISSIONS.approve);
  const edit = can(EVR_PERMISSIONS.edit);
  return { approve, edit, note: can(EVR_PERMISSIONS.note), canSelect: approve || edit };
}

/**
 * The Violation Reports row menu (prototype §2): View EVR Detail, Approve & Issue, Open Memo, Regenerate Memo, Issue
 * EVR, Revert to Draft, Send / Resend / Void Signing Request, Mark Reviewed | Cancel EVR. Each action shows only when
 * it applies to the row's state (lib/reports.ts `reportAbilities`, BR-EVR-002/003/004) and the caller holds its
 * permission; RowActionsMenu also drops writes in a read-only view. The EVR detail reuses the same list without View.
 */
export function useReportRowActions({ dialogs, commands, withView = true }: {
  dialogs: ReportDialogs; commands: ReportCommands; withView?: boolean;
}) {
  const navigate = useNavigate();
  const grants = useReportGrants();
  const { approve: A, edit: E } = EVR_PERMISSIONS;

  return (row: EvrReportRowDto): RowAction[] => {
    const can = reportAbilities(row, grants);
    return [
      {
        id: "view", label: "View EVR Detail", icon: IconEye, readonly: true, when: withView,
        onSelect: () => void navigate(reportPath(row.reportId)),
      },
      {
        id: "approve", label: "Approve & Issue", icon: IconCircleCheck, permission: A, when: can.approve,
        onSelect: () => dialogs.open({ kind: "approve", rows: [row] }),
      },
      { id: "memo", label: "Open Memo", icon: IconFileDownload, readonly: true, when: can.openMemo, onSelect: () => commands.openMemo(row) },
      {
        id: "regenerate", label: "Regenerate Memo", icon: IconFileSpark, permission: E, when: can.regenerateMemo,
        onSelect: () => commands.regenerateMemo(row),
      },
      {
        id: "issue", label: "Issue EVR", icon: IconCertificate, permission: A, when: can.issue,
        confirm: {
          title: `Issue ${row.referenceCode}?`,
          description: "Marks the EVR as issued and stamps today's date on the memo. It can then be sent for signing.",
          confirmLabel: "Issue EVR",
        },
        onSelect: () => commands.issue(row),
      },
      {
        id: "revert", label: "Revert to Draft", icon: IconArrowBackUp, permission: A, when: can.revert,
        onSelect: () => dialogs.open({ kind: "revert", row }),
      },
      {
        id: "send", label: "Send Signing Request", icon: IconSend, permission: E, when: can.send,
        onSelect: () => dialogs.open({ kind: "send", rows: [row] }),
      },
      { id: "resend", label: "Resend Signing Request", icon: IconMailForward, permission: E, when: can.resend, onSelect: () => commands.resend(row) },
      {
        id: "void", label: "Void Signing Request", icon: IconSendOff, permission: E, when: can.voidSigning,
        onSelect: () => dialogs.open({ kind: "void", row }),
      },
      {
        id: "review", label: "Mark Reviewed", icon: IconListCheck, permission: E, when: can.markReviewed,
        onSelect: () => dialogs.open({ kind: "review", row }),
      },
      {
        // BR-EVR-008: cancelling is the only way an EVR leaves; its reason dialog is the confirmation.
        id: "cancel", label: "Cancel EVR", icon: IconBan, permission: A, destructive: true, opensDialog: true, when: can.cancel,
        onSelect: () => dialogs.open({ kind: "cancel", row }),
      },
    ];
  };
}
