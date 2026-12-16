import { IconAlertTriangle, IconCircleCheck, IconCircleX } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { cn } from "@shared/lib/cn";
import { outcomeSummary, type EvrOutcome } from "@features/trainee-attendance/lib/bulk";

const TONE = {
  success: { icon: IconCircleCheck, className: "text-emerald-700 dark:text-emerald-400", sr: "Done" },
  warning: { icon: IconAlertTriangle, className: "text-amber-700 dark:text-amber-400", sr: "Needs a follow-up" },
  danger: { icon: IconCircleX, className: "text-destructive", sr: "Not done" },
} as const;

/**
 * The per-EVR result of a bulk action (Approve & issue, Send for signing): one line per EVR with the server's own
 * text, so one failure never hides the others' success. Icons and words carry the outcome; colour only repeats it.
 */
export function OutcomeDialog({ title, outcomes, onClose }: { title: string; outcomes: readonly EvrOutcome[]; onClose: () => void }) {
  return (
    <Dialog open onOpenChange={(next) => !next && onClose()}>
      <DialogContent className="max-h-[92dvh] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="break-words">{title}</DialogTitle>
          <DialogDescription>{outcomeSummary(outcomes)}.</DialogDescription>
        </DialogHeader>
        <ul className="divide-y rounded-md border" aria-label="Results per EVR">
          {outcomes.map((outcome) => {
            const tone = TONE[outcome.tone];
            const Icon = tone.icon;
            return (
              <li key={outcome.reportId} className="flex items-start gap-2.5 p-3 text-sm">
                <Icon aria-hidden className={cn("mt-0.5 size-4 shrink-0", tone.className)} />
                <div className="min-w-0 space-y-0.5">
                  <p className="font-medium break-words">
                    {outcome.label}
                    <span className="sr-only">: {tone.sr}</span>
                  </p>
                  <p className="break-words text-muted-foreground">{outcome.text}</p>
                </div>
              </li>
            );
          })}
        </ul>
        <DialogFooter>
          <Button type="button" onClick={onClose}>Close</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
