import type { FormEvent, ReactNode } from "react";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { cn } from "@shared/lib/cn";

export interface EvrDialogShellProps {
  title: string;
  description?: ReactNode;
  /** The submit button, e.g. "Extend training"; `pendingLabel` while saving ("Extending…"). */
  submitLabel: string;
  pendingLabel: string;
  isSubmitting: boolean;
  /** A red submit button, for removing or cancelling something. */
  destructive?: boolean;
  /** The server's message for a failure that is not a field error (409, 404, 403). */
  failure?: string | null;
  /** Content shown under the fields, e.g. a detection run's result. */
  footerNote?: ReactNode;
  /** Cancel's text; "Close" once the dialog has shown a result. */
  cancelLabel?: string;
  /** Wider dialogs (Run detection). */
  wide?: boolean;
  /** Keeps the submit button off, e.g. while there is nothing to send or the result is on screen. */
  submitDisabled?: boolean;
  onSubmit: (event?: FormEvent) => void | Promise<void>;
  /** Cancel, Escape, an outside click or the X; the caller refuses it while saving. */
  onClose: () => void;
  children: ReactNode;
}

/**
 * The one dialog layout of Trainee Attendance: title, description, fields, the server's failure message, then Cancel
 * and the submit button. Always open while mounted: a page renders the dialog only while it is wanted, so every open
 * starts from fresh form state. Scrolls inside itself on short screens.
 */
export function EvrDialogShell({
  title, description, submitLabel, pendingLabel, isSubmitting, destructive = false, failure, footerNote,
  cancelLabel = "Cancel", wide = false, submitDisabled = false, onSubmit, onClose, children,
}: EvrDialogShellProps) {
  return (
    <Dialog open onOpenChange={(next) => !next && onClose()}>
      <DialogContent className={cn("max-h-[92dvh] overflow-y-auto", wide ? "sm:max-w-2xl" : "sm:max-w-lg")} showCloseButton={!isSubmitting}>
        <form noValidate onSubmit={(event) => void onSubmit(event)} aria-label={title} className="min-w-0 space-y-4">
          <DialogHeader>
            <DialogTitle className="break-words">{title}</DialogTitle>
            {description ? <DialogDescription>{description}</DialogDescription> : null}
          </DialogHeader>

          {children}

          {failure ? (
            <p role="alert" className="rounded-md border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive">
              {failure}
            </p>
          ) : null}
          {footerNote}

          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={isSubmitting}>{cancelLabel}</Button>
            <Button type="submit" variant={destructive ? "destructive" : "default"} disabled={isSubmitting || submitDisabled}>
              {isSubmitting ? pendingLabel : submitLabel}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
