import { useId, type ReactNode } from "react";
import { cn } from "@shared/lib/cn";

interface PanelProps {
  title: string;
  hint?: ReactNode;
  /** Small right-aligned figure, e.g. "4 flagged". */
  meta?: ReactNode;
  children: ReactNode;
  className?: string;
}

/** The card every dashboard section sits in: a title, a one-line hint, then the content. */
export function Panel({ title, hint, meta, children, className }: PanelProps) {
  const titleId = useId();
  return (
    <section aria-labelledby={titleId} className={cn("min-w-0 rounded-xl bg-card p-4 text-card-foreground ring-1 ring-foreground/10", className)}>
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id={titleId} className="text-sm font-semibold">{title}</h2>
          {hint ? <p className="text-xs text-muted-foreground">{hint}</p> : null}
        </div>
        {meta ? <span className="shrink-0 pt-0.5 text-xs whitespace-nowrap text-muted-foreground tabular-nums">{meta}</span> : null}
      </div>
      <div className="mt-3">{children}</div>
    </section>
  );
}
