import { useReportCommands } from "@features/trainee-attendance/hooks/useReportCommands";
import { useReportDialogs } from "@features/trainee-attendance/hooks/useReportDialogs";
import { useReportGrants, useReportRowActions } from "@features/trainee-attendance/hooks/useReportRowActions";
import { reportAbilities } from "@features/trainee-attendance/lib/reports";
import type { EvrReportDetailDto } from "@features/trainee-attendance/types";

/**
 * What the EVR detail offers this viewer: the same status-aware actions as the Violation Reports row menu (without
 * View), Open memo, Regenerate memo from the failed-memo notice, Add note (evr.note, any status) and Override on the
 * Violation panel (evr.edit, Draft Ready; as the old EvrDetailDialog, not in the row menu).
 */
export function useReportDetail(report: EvrReportDetailDto) {
  const grants = useReportGrants();
  const dialogs = useReportDialogs();
  const commands = useReportCommands();
  const actionsFor = useReportRowActions({ dialogs, commands, withView: false });

  return {
    dialogs,
    can: reportAbilities(report, grants),
    actions: actionsFor(report),
    canAddNote: grants.note,
    openMemo: () => void commands.openMemo(report),
    regenerateMemo: () => void commands.regenerateMemo(report),
    addNote: () => dialogs.open({ kind: "note", row: report }),
    override: () => dialogs.open({ kind: "override", row: report }),
  };
}
