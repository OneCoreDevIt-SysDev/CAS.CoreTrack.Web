import type { ReactNode } from "react";
import { IconCircleCheck, IconListCheck, IconSend, IconX } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { PILL_CLASS, SELECTED_CLASS } from "@shared/coretrack/lib/pill";
import { cn } from "@shared/lib/cn";
import type { ReportSelection } from "@features/trainee-attendance/hooks/useReportSelection";
import type { ReportGrants } from "@features/trainee-attendance/lib/reports";

/** The selection-mode pill: "Select" turns it on, "× Done" turns it off and clears the selection. */
export function SelectToggle({ selection }: { selection: Pick<ReportSelection, "selecting" | "setSelecting"> }) {
  const on = selection.selecting;
  return (
    <button
      type="button" className={cn(PILL_CLASS, SELECTED_CLASS)} aria-pressed={on} data-selected={on || undefined}
      onClick={() => selection.setSelecting(!on)}
    >
      {on ? <><IconX aria-hidden className="size-4" />Done</> : <><IconListCheck aria-hidden className="size-4" />Select</>}
    </button>
  );
}

interface BulkBarProps {
  selection: ReportSelection;
  grants: ReportGrants;
  onApprove: () => void;
  onSend: () => void;
}

/**
 * The floating bulk bar (prototype): Approve & issue (n), Send for signing (n), Clear and ×. Each count is the
 * selected EVRs the action applies to; a button with nothing to act on stays visible but off, with the reason.
 */
export function BulkBar({ selection, grants, onApprove, onSend }: BulkBarProps) {
  if (!selection.selecting || selection.selected.length === 0) return null;
  const approve = selection.approvable.length;
  const send = selection.sendable.length;

  return (
    <FloatingBulkBar count={selection.selected.length} onClear={selection.clear} onDone={() => selection.setSelecting(false)}>
      {grants.approve ? (
        <Button
          size="sm" onClick={onApprove} disabled={approve === 0}
          title={approve === 0 ? "Only Draft Ready EVRs that do not need review can be approved." : undefined}
        >
          <IconCircleCheck aria-hidden />Approve &amp; issue ({approve})
        </Button>
      ) : null}
      {grants.edit ? (
        <Button
          size="sm" variant="outline" onClick={onSend} disabled={send === 0}
          title={send === 0 ? "Only issued EVRs not yet sent can be sent for signing." : undefined}
        >
          <IconSend aria-hidden />Send for signing ({send})
        </Button>
      ) : null}
    </FloatingBulkBar>
  );
}

/**
 * The floating bar's frame, shared by Violation Reports and Team Violation Reports: "n selected", the page's action
 * buttons, Clear and ×. A spacer under the table keeps the bar off the last row and the pager.
 */
export function FloatingBulkBar({ count, onClear, onDone, children }: {
  count: number; onClear: () => void; onDone: () => void; children: ReactNode;
}) {
  return (
    <>
      {/* Room under the table, so the floating bar never covers the last row or the pager. */}
      <div aria-hidden className="h-24 sm:h-16" />
      <div className="pointer-events-none fixed inset-x-0 bottom-4 z-40 flex justify-center px-4">
        <div
          role="region" aria-label="Bulk actions for the selected EVRs"
          className="pointer-events-auto flex max-w-full flex-wrap items-center gap-2 rounded-xl border bg-popover px-3 py-2 text-popover-foreground shadow-lg"
        >
          <span className="px-1 text-sm font-medium tabular-nums" aria-live="polite">{count} selected</span>
          {children}
          <Button size="sm" variant="ghost" onClick={onClear}>Clear</Button>
          <Button size="icon-sm" variant="ghost" onClick={onDone} aria-label="Done selecting" title="Done selecting">
            <IconX aria-hidden />
          </Button>
        </div>
      </div>
    </>
  );
}
