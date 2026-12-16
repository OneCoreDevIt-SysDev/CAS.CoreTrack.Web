import type { ReactNode } from "react";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { certificationScore, historyLine } from "@features/trainee-attendance/lib/certification";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { useEvrCertification } from "@features/trainee-attendance/queries";
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid grid-cols-[minmax(0,10rem)_minmax(0,1fr)] gap-2 text-sm">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="min-w-0 break-words">{children ?? "—"}</dd>
    </div>
  );
}

function Note({ children }: { children: ReactNode }) {
  return <p className="rounded-md border border-dashed px-4 py-8 text-center text-sm text-muted-foreground">{children}</p>;
}

/**
 * Certification (old CertificationCard): the frozen summary once the period is Completed, with its finalisation and
 * recompute history (GET api/evr/certifications/{id}); a note while Finalising or still in training. Recompute lives on
 * the Certification Summary page (Task 4a, evr.settings).
 */
export function CertificationTab({ detail }: { detail: EvrTraineeDetailDto }) {
  const { trainee } = detail;
  const completed = trainee.trackerStatus === "Completed" && Boolean(detail.certification);
  const history = useEvrCertification(trainee.enrolmentId, completed);
  const s = history.data ?? detail.certification;

  if (trainee.trackerStatus === "Finalising") {
    return <Note>Period ended. The summary is recorded {detail.finaliseOn ? `on ${shortDate(detail.finaliseOn)}` : "on the next detection run"}.</Note>;
  }
  if (!completed || !s) {
    return trainee.trackerStatus === "Excluded"
      ? <Note>This trainee was removed from the Tracker, so no certification summary is recorded.</Note>
      : <Note>The certification summary is recorded when the training period ends on {shortDate(trainee.periodEndDate ?? trainee.windowEnd)}.</Note>;
  }

  return (
    <section aria-labelledby="certification-title" className="space-y-4 rounded-lg border p-4">
      <div className="space-y-1">
        <h2 id="certification-title" className="flex flex-wrap items-center gap-2 text-base font-semibold">
          Certification summary <LevelBadge level={s.finalLevel} />
        </h2>
        <p className="text-sm text-muted-foreground">
          {s.endType}{s.endReason ? ` — ${s.endReason}` : ""}{s.finalisedAt ? ` · finalised ${shortDate(s.finalisedAt)}` : ""}
        </p>
      </div>
      <dl className="grid gap-x-8 gap-y-1.5 md:grid-cols-2">
        <Row label="Period">{`${shortDate(s.windowStart)} – ${shortDate(s.periodEnd)}`}</Row>
        <Row label="Sanction">{s.sanctionName}</Row>
        <Row label="Score / Points">{certificationScore(s)}</Row>
        <Row label="Counts">{`${s.absenceCount} absences · ${s.lateCount} lates · ${s.lateMinutesTotal} late minutes`}</Row>
        <Row label="EVRs issued / signed / open">{`${s.evrsIssued} / ${s.evrsSigned} / ${s.evrsOpen}`}</Row>
        <Row label="Rule set">{`Version ${s.ruleSetVersion}`}</Row>
      </dl>
      {history.data && history.data.history.length > 0 ? (
        <div className="space-y-1">
          <h3 className="text-sm font-medium">History</h3>
          <ul className="space-y-0.5 text-xs text-muted-foreground">
            {history.data.history.map((h, index) => <li key={`${h.action}-${index}`}>{shortDate(h.performedAt)} · {historyLine(h)}</li>)}
          </ul>
        </div>
      ) : null}
    </section>
  );
}
