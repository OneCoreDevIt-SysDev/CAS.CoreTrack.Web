import { useState } from "react";
import { isTeamActionable } from "@features/trainee-attendance/lib/teamReports";
import type { EvrTeamReportDto } from "@features/trainee-attendance/types";

/**
 * Team Violation Reports' selection mode, as Violation Reports' (useReportSelection): read through the rows on screen,
 * so a row a filter or a reload hides drops out of it, and each bulk action counts only the selected rows the server
 * says it applies to (old TeamViolationReports.jsx: "Sign n of m", "Cancel n of m").
 */
export function useTeamSelection(visible: readonly EvrTeamReportDto[]) {
  const [selecting, setSelecting] = useState(false);
  const [ids, setIds] = useState<ReadonlySet<number>>(new Set());

  const selected = visible.filter((row) => ids.has(row.reportId) && isTeamActionable(row));
  const signable = selected.filter((row) => row.canSign);
  const cancellable = selected.filter((row) => row.canCancel);

  function change(target: readonly number[], on: boolean) {
    setIds((current) => {
      const next = new Set(current);
      for (const id of target) {
        if (on) next.add(id);
        else next.delete(id);
      }
      return next;
    });
  }

  const clear = () => setIds(new Set());

  return {
    selecting,
    /** The pill: turning selection off also clears it. */
    setSelecting: (on: boolean) => {
      setSelecting(on);
      if (!on) clear();
    },
    isSelected: (reportId: number) => ids.has(reportId),
    toggle: (reportId: number, on: boolean) => change([reportId], on),
    togglePage: (pageIds: readonly number[], on: boolean) => change(pageIds, on),
    /** After a bulk action: the EVRs it was applied to leave the selection; the refused ones stay selected for a retry. */
    deselect: (reportIds: readonly number[]) => change(reportIds, false),
    selected, signable, cancellable, clear,
  };
}

export type TeamSelection = ReturnType<typeof useTeamSelection>;
