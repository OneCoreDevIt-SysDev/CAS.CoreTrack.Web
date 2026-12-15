import type { ReactNode } from "react";
import { cn } from "@shared/lib/cn";

interface StatCardProps {
  label: string;
  value: ReactNode;
  /** A delta badge or a hint line. */
  sub?: ReactNode;
  /** A sparkline beside the sub line (decorative; the value says the same). */
  spark?: ReactNode;
  valueClassName?: string;
  className?: string;
}

/** One KPI tile of the Overview row and the dialogs (old StatCard): label, the figure, then a sub line. */
export function StatCard({ label, value, sub, spark, valueClassName, className }: StatCardProps) {
  return (
    <div className={cn("flex min-w-0 flex-col rounded-xl bg-muted/60 px-4 py-3.5 ring-1 ring-foreground/5", className)}>
      <span className="text-[11px] font-semibold tracking-wide text-muted-foreground uppercase">{label}</span>
      <span className={cn("mt-1.5 text-3xl leading-none font-semibold tracking-tight break-words", valueClassName)}>
        {value === null || value === undefined || value === "" ? "–" : value}
      </span>
      {sub || spark ? (
        <span className="mt-auto flex items-end justify-between gap-2 pt-2">
          <span className="flex min-w-0 flex-wrap items-center gap-1 text-xs">{sub}</span>
          {spark ? <span className="shrink-0 text-foreground" aria-hidden>{spark}</span> : null}
        </span>
      ) : null}
    </div>
  );
}
