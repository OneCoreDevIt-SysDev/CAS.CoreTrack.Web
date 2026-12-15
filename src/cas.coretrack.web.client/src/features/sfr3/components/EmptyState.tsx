import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { IconChartLine } from "@tabler/icons-react";

interface EmptyStateProps {
  title: string;
  description?: string;
  /** A relative link, e.g. to a data tab (`?tab=scorecard-aggregate`). */
  linkTo?: string;
  linkLabel?: string;
  action?: ReactNode;
}

/** A friendly empty panel (old EmptyState) with an optional link to the upload that would fill it. */
export function EmptyState({ title, description, linkTo, linkLabel, action }: EmptyStateProps) {
  return (
    <div className="flex flex-col items-center justify-center gap-2 rounded-xl border border-dashed px-6 py-12 text-center">
      <IconChartLine aria-hidden className="size-9 text-muted-foreground/60" />
      <p className="text-sm font-semibold">{title}</p>
      {description ? <p className="max-w-sm text-xs text-muted-foreground">{description}</p> : null}
      {linkTo ? (
        <Link to={linkTo} className="mt-1 text-xs font-semibold text-primary hover:underline dark:text-sidebar-primary">
          {linkLabel ?? "Go to upload"}
        </Link>
      ) : null}
      {action ? <div className="mt-1">{action}</div> : null}
    </div>
  );
}
