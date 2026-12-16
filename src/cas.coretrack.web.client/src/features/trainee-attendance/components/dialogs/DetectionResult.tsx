import { IconAlertTriangle, IconCircleCheck, IconCircleX } from "@tabler/icons-react";
import { STATUS_TONE_CLASSES } from "@shared/coretrack/lib/status";
import { cn } from "@shared/lib/cn";
import { detectionCounts, detectionOutcome } from "@features/trainee-attendance/lib/detection";
import { shortDate } from "@features/trainee-attendance/lib/format";
import type { EvrDetectionRunDto } from "@features/trainee-attendance/types";

const ICON = { success: IconCircleCheck, warning: IconAlertTriangle, danger: IconCircleX } as const;

/**
 * A finished detection run (ruling R26): Completed shows the counters; CompletedWithErrors the counters and the
 * per-trainee errors; Failed the errors only. Announced politely when it appears.
 */
export function DetectionResult({ run }: { run: EvrDetectionRunDto }) {
  const outcome = detectionOutcome(run);
  const Icon = ICON[outcome.tone];

  return (
    <section aria-live="polite" aria-label="Detection result" className={cn("space-y-3 rounded-lg border p-3 text-sm", STATUS_TONE_CLASSES[outcome.tone])}>
      <p className="flex items-start gap-2 font-medium">
        <Icon aria-hidden className="mt-0.5 size-4 shrink-0" />
        <span>
          {outcome.title}{" "}
          <span className="font-normal opacity-80">Run #{run.detectionRunId}, {shortDate(run.rangeStart)} – {shortDate(run.rangeEnd)}.</span>
        </span>
      </p>
      {outcome.showCounts ? (
        <dl className="grid grid-cols-2 gap-x-4 gap-y-1 sm:grid-cols-3">
          {detectionCounts(run).map((count) => (
            <div key={count.label} className="flex items-baseline justify-between gap-2 sm:block">
              <dt className="opacity-80">{count.label}</dt>
              <dd className="font-semibold tabular-nums">{count.value}</dd>
            </div>
          ))}
        </dl>
      ) : null}
      {run.errors.length > 0 ? (
        <ul className="max-h-40 list-disc space-y-0.5 overflow-y-auto ps-5 break-words">
          {run.errors.map((error, index) => <li key={`${index}-${error}`}>{error}</li>)}
        </ul>
      ) : null}
    </section>
  );
}
