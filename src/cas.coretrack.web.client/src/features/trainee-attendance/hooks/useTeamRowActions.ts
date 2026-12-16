import { IconBan, IconEye, IconFileDownload, IconSignature } from "@tabler/icons-react";
import { useNavigate } from "react-router-dom";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { evrApi } from "@features/trainee-attendance/api";
import { useMemoDownload } from "@features/trainee-attendance/hooks/useMemoDownload";
import type { TeamDialogs } from "@features/trainee-attendance/hooks/useTeamDialogs";
import { reportPath } from "@features/trainee-attendance/lib/paths";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import type { EvrTeamReportDto } from "@features/trainee-attendance/types";

/**
 * The Team Violation Reports row menu (prototype §2): View EVR Detail, Sign as Immediate Head, Open Memo | Cancel EVR.
 * Sign and Cancel follow the server's per-row `canSign` / `canCancel` (R13 (br): the head named on the Active request
 * signs; team leads cancel Issued EVRs only), and RowActionsMenu drops them in a read-only view. View EVR Detail needs
 * evr.view (the detail's own guard), which a team lead may not hold in every role mix: without it the item is hidden
 * rather than linking to a 403. Every action here goes through EvrTeamController (evr.team).
 */
export function useTeamRowActions(dialogs: TeamDialogs) {
  const navigate = useNavigate();
  const openMemo = useMemoDownload((id) => evrApi.downloadTeamMemo(id));
  const { team, view } = EVR_PERMISSIONS;

  return (row: EvrTeamReportDto): RowAction[] => [
    {
      id: "view", label: "View EVR Detail", icon: IconEye, readonly: true, permission: view,
      onSelect: () => void navigate(reportPath(row.reportId)),
    },
    {
      id: "sign", label: "Sign as Immediate Head", icon: IconSignature, permission: team, when: row.canSign,
      onSelect: () => dialogs.open({ kind: "sign", rows: [row] }),
    },
    {
      id: "memo", label: "Open Memo", icon: IconFileDownload, readonly: true, permission: team, when: row.memoAvailable,
      onSelect: () => openMemo(row),
    },
    {
      // BR-EVR-008: cancelling is the only way an EVR leaves; its reason dialog is the confirmation.
      id: "cancel", label: "Cancel EVR", icon: IconBan, permission: team, destructive: true, opensDialog: true, when: row.canCancel,
      onSelect: () => dialogs.open({ kind: "cancel", rows: [row] }),
    },
  ];
}
