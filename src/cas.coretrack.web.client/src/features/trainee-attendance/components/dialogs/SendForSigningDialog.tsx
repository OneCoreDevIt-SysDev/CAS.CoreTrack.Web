import { useId } from "react";
import { FormProvider } from "react-hook-form";
import { Button } from "@shared/components/ui/button";
import { Input } from "@shared/components/ui/input";
import { Label } from "@shared/components/ui/label";
import { useSendForSigningForm, type SendForSigningForm } from "@features/trainee-attendance/hooks/useSendForSigningForm";
import type { EvrOutcome } from "@features/trainee-attendance/lib/bulk";
import { EVR_REPORT_LIMITS } from "@features/trainee-attendance/schema";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { HeadPicker } from "@features/trainee-attendance/components/dialogs/HeadPicker";

interface SendForSigningDialogProps {
  rows: EvrReportRowDto[];
  onClose: () => void;
  onResults: (title: string, outcomes: EvrOutcome[]) => void;
}

/** The single EVR: its head (default or chosen), the blocker, and the picker. */
function SingleHead({ send }: { send: SendForSigningForm }) {
  const p = send.previews[0];
  if (!p) return null;
  const head = send.chosen
    ? `${send.chosen.name} (${send.chosen.email ?? "no email"})`
    : p.headName ? `${p.headName} (${p.headEmail || "no email"})` : "No team lead or HRIS head";
  return (
    <div className="space-y-2 text-sm">
      <p><span className="text-muted-foreground">EVR:</span> <span className="font-medium">{p.referenceCode}</span> · {p.traineeName}</p>
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-muted-foreground">Head:</span>
        <span className="min-w-0 break-words">{head}</span>
        <Button type="button" size="sm" variant="outline" onClick={() => send.setPicking(!send.picking)} disabled={send.dialog.isSubmitting}>
          {send.picking ? "Hide search" : "Choose another"}
        </Button>
      </div>
      {send.singleBlocked ? <p role="alert" className="text-destructive">{p.blocker}</p> : null}
      {send.picking ? <HeadPicker reportId={p.reportId} onChoose={send.choose} /> : null}
    </div>
  );
}

/** Several EVRs: each with its default head, or why it will be skipped. */
function ManyHeads({ send }: { send: SendForSigningForm }) {
  return (
    <ul className="max-h-56 space-y-1 overflow-y-auto rounded-md border p-2 text-sm" aria-label="EVRs to send">
      {send.previews.map((p) => (
        <li key={p.reportId} className="break-words">
          <span className="font-medium">{p.referenceCode}</span> · {p.traineeName ?? "—"} → {p.headName || "no head"}
          {p.blocker ? <span className="text-destructive"> — skipped: {p.blocker}</span> : null}
        </li>
      ))}
    </ul>
  );
}

/**
 * Send for signing (prototype dialog; old SendForSigningDialog): the immediate head signs first, then the trainee is
 * asked to acknowledge; both sign in CoreTrack. Optional Cc (up to 10). Hook: useSendForSigningForm.
 */
export function SendForSigningDialog({ rows, onClose, onResults }: SendForSigningDialogProps) {
  const send = useSendForSigningForm(rows, onClose, onResults);
  const ccId = useId();
  const ccError = send.form.formState.errors.ccEmails?.message;

  return (
    <FormProvider {...send.form}>
      <EvrDialogShell
        title={send.single ? "Send for signing" : `Send ${rows.length} EVRs for signing`}
        description="The immediate head signs first, then the trainee is asked to acknowledge. Both sign in CoreTrack."
        submitLabel={send.single ? "Send" : `Send ${send.sendableCount}`} pendingLabel="Sending…"
        isSubmitting={send.dialog.isSubmitting} failure={send.dialog.failure} submitDisabled={send.cannotSend}
        onSubmit={send.dialog.submit} onClose={send.dialog.close}
      >
        {send.preview.isLoading ? <p className="text-sm text-muted-foreground" aria-busy="true">Loading the heads…</p> : null}
        {send.preview.isError ? <p role="alert" className="text-sm text-destructive">{send.preview.error.message}</p> : null}
        {send.single ? <SingleHead send={send} /> : <ManyHeads send={send} />}
        <div className="space-y-1.5">
          <Label htmlFor={ccId}>Cc (optional)</Label>
          <Input
            id={ccId} placeholder="name@company.com" disabled={send.dialog.isSubmitting}
            aria-invalid={ccError ? true : undefined} aria-describedby={`${ccId}-hint${ccError ? ` ${ccId}-error` : ""}`}
            {...send.form.register("ccEmails")}
          />
          <p id={`${ccId}-hint`} className="text-xs text-muted-foreground">Up to {EVR_REPORT_LIMITS.cc} addresses, separated by commas.</p>
          {ccError ? <p id={`${ccId}-error`} role="alert" className="text-sm text-destructive">{ccError}</p> : null}
        </div>
      </EvrDialogShell>
    </FormProvider>
  );
}
