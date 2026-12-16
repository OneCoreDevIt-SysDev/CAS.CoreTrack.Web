import type { ReactNode } from "react";
import { IconDownload, IconFileOff, IconInfoCircle, IconSignature } from "@tabler/icons-react";
import { FormProvider } from "react-hook-form";
import { Button } from "@shared/components/ui/button";
import { Skeleton } from "@shared/components/ui/skeleton";
import { SignatureDialog } from "@shared/coretrack/components/SignatureDialog";
import { useIsReadOnlyView } from "@shared/coretrack/lib/readOnlyView";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { Panel } from "@features/scorecards/components/RecordPanels";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";
import { useEvrSigning } from "@features/trainee-attendance/hooks/useEvrSigning";
import type { SignMemo } from "@features/trainee-attendance/hooks/useSignMemo";
import { plural, shortDate } from "@features/trainee-attendance/lib/format";
import { EVR_EXPLANATION_LIMIT } from "@features/trainee-attendance/schema";
import type { EvrSignPageDto } from "@features/trainee-attendance/types";

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid gap-0.5 sm:grid-cols-[12rem_minmax(0,1fr)] sm:gap-3">
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="min-w-0 text-sm break-words whitespace-pre-wrap">{children || "—"}</dd>
    </div>
  );
}

function Note({ children }: { children: ReactNode }) {
  return (
    <p role="status" className="flex items-start gap-2 rounded-lg border border-border bg-muted px-4 py-3 text-sm">
      <IconInfoCircle aria-hidden className="mt-0.5 size-4 shrink-0 text-muted-foreground" />
      {children}
    </p>
  );
}

/**
 * Sign as immediate head, or acknowledge as the trainee with an optional explanation (BR-EVR-004: the head signs
 * first). Offered only when the server says `canSign`; otherwise its waiting message is shown as is. A read-only view
 * (an Admin preview) is never offered the signature.
 */
export function SignActionPanel({ page }: { page: EvrSignPageDto }) {
  const readOnly = useIsReadOnlyView();
  const signing = useEvrSigning(page);
  const { isTrainee } = signing;

  return (
    <Panel title={isTrainee ? "Acknowledge this EVR" : "Sign as immediate head"}>
      {!page.canSign ? (
        <Note>{page.waitingMessage || "This EVR cannot be signed now."}</Note>
      ) : readOnly ? (
        <Note>Signing is not available in a read-only view.</Note>
      ) : (
        <FormProvider {...signing.form}>
          <form noValidate onSubmit={(event) => void signing.begin(event)} className="space-y-4" aria-label={isTrainee ? "Acknowledge this EVR" : "Sign as immediate head"}>
            <p className="text-sm text-muted-foreground">
              {isTrainee
                ? "Read the memo below. Signing confirms you received and read this EVR. You may add an explanation."
                : `Read the memo below, then sign as ${page.traineeName}'s immediate head. The trainee is then asked to acknowledge it.`}
            </p>
            {isTrainee ? (
              <LimitedTextArea
                name="explanation" label="Your explanation (optional)" maxLength={EVR_EXPLANATION_LIMIT} rows={4}
                required={false} disabled={signing.isSigning}
              />
            ) : null}
            <div className="flex justify-end border-t border-border pt-4">
              <Button type="submit" disabled={signing.isSigning}>
                <IconSignature aria-hidden />{isTrainee ? "Sign and acknowledge" : "Sign"}
              </Button>
            </div>
          </form>
        </FormProvider>
      )}
      <SignatureDialog
        open={signing.dialogOpen} onOpenChange={signing.setDialogOpen} onSign={signing.submit}
        title={isTrainee ? `Acknowledge ${page.referenceCode}` : `Sign ${page.referenceCode} as immediate head`}
        confirmLabel={isTrainee ? "Sign and acknowledge" : "Sign"}
      />
    </Panel>
  );
}

/** The EVR as issued (old memo facts): sanction, policy basis, counts, the occurrence dates and the explanation. */
export function SignDetailsPanel({ page: p }: { page: EvrSignPageDto }) {
  return (
    <Panel title="Violation">
      <dl className="space-y-2.5">
        <Row label="Sanction">{p.sanction}</Row>
        <Row label="Policy basis">{p.policyBasis}</Row>
        <Row label="Counts">{`${plural(p.absenceCount, "absence")} · ${plural(p.lateCount, "late")} · ${p.lateMinutesTotal} late minutes`}</Row>
        <Row label="Occurrence dates">
          {p.occurrenceDates.length ? (
            <ul className="flex flex-wrap gap-1.5" aria-label="Occurrence dates">
              {p.occurrenceDates.map((d) => <li key={d} className="rounded-full border px-2 py-0.5 text-xs tabular-nums">{shortDate(d)}</li>)}
            </ul>
          ) : null}
        </Row>
        {p.traineeExplanation ? <Row label="Trainee's explanation">{p.traineeExplanation}</Row> : null}
      </dl>
    </Panel>
  );
}

/** The memo, previewed in a frame (it carries the signatures so far), with Download for phones that cannot show it. */
export function SignMemoPanel({ memo }: { memo: SignMemo }) {
  const { query, url } = memo;
  return (
    <Panel title="Memo">
      {!memo.available ? <Note>The memo is not available yet.</Note> : (
        <>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-sm text-muted-foreground">If the memo does not show here, download it.</p>
            <Button type="button" variant="outline" size="sm" onClick={memo.download}><IconDownload aria-hidden />Download memo</Button>
          </div>
          <div className="overflow-hidden rounded-lg border bg-muted/30">
            {query.isLoading ? (
              <div role="status" aria-label="Loading the memo" className="space-y-3 p-6">
                <Skeleton className="mx-auto h-6 w-2/3" /><Skeleton className="mx-auto h-4 w-5/6" /><Skeleton className="mx-auto h-4 w-4/6" />
              </div>
            ) : query.isError || !url ? (
              <div role="alert" className="flex min-h-48 flex-col items-center justify-center gap-2 p-6 text-center text-sm">
                <IconFileOff aria-hidden className="size-8 text-muted-foreground" />
                {apiErrorMessage(query.error, "The memo could not be loaded.")}
              </div>
            ) : (
              // No sandbox: Chrome's PDF viewer refuses any sandboxed frame. Safe because the blob was retyped as a PDF
              // (useSignMemo), so the browser's PDF viewer, never the page, reads the bytes (as File Manager's viewer).
              <iframe src={url} referrerPolicy="no-referrer" title="EVR memo" className="h-[70vh] min-h-96 w-full bg-background" />
            )}
          </div>
        </>
      )}
    </Panel>
  );
}
