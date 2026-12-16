import { useState } from "react";
import { reportAbilities, type ReportGrants } from "@features/trainee-attendance/lib/reports";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

/**
 * Violation Reports' selection mode (prototype: the "Select" pill becomes "× Done"). The selection is read through
 * the rows on screen, so a row a filter or a reload hides drops out of it at once: a bulk action never acts on an EVR
 * the user cannot see. Each bulk action counts only the selected rows it applies to (the same rules as the row menu).
 */
export function useReportSelection(visible: readonly EvrReportRowDto[], grants: ReportGrants) {
  const [selecting, setSelecting] = useState(false);
  const [ids, setIds] = useState<ReadonlySet<number>>(new Set());

  const selected = visible.filter((row) => ids.has(row.reportId));
  const approvable = selected.filter((row) => reportAbilities(row, grants).approve);
  const sendable = selected.filter((row) => reportAbilities(row, grants).send);

  function toggle(reportId: number, on: boolean) {
    setIds((current) => {
      const next = new Set(current);
      if (on) next.add(reportId);
      else next.delete(reportId);
      return next;
    });
  }

  function togglePage(pageIds: readonly number[], on: boolean) {
    setIds((current) => {
      const next = new Set(current);
      for (const id of pageIds) {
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
    selected, approvable, sendable, toggle, togglePage, clear,
  };
}

export type ReportSelection = ReturnType<typeof useReportSelection>;
