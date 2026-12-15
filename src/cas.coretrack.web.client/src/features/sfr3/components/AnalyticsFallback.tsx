import { Button } from "@shared/components/ui/button";
import { Skeleton } from "@shared/components/ui/skeleton";
import { LoadError } from "@features/scorecards/components/LoadError";
import { DATA_TAB_LINK } from "@features/sfr3/lib/tabs";
import { EmptyState } from "@features/sfr3/components/EmptyState";

export type AnalyticsState = "loading" | "error" | "empty" | "ready";

interface AnalyticsFallbackProps {
  state: Exclude<AnalyticsState, "ready">;
  error: unknown;
  onRetry: () => void;
}

/**
 * Loading, error and empty replace the ANALYTIC panels only (old `AnalyticDashboard.jsx:107-160`): the tab bar and the
 * data tabs stay usable, because an empty dashboard is fixed by uploading in the Scorecard Aggregate tab.
 */
export function AnalyticsFallback({ state, error, onRetry }: AnalyticsFallbackProps) {
  if (state === "loading") {
    return (
      <div className="space-y-4" aria-busy="true" aria-label="Loading SFR3 analytics">
        <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-6">
          {Array.from({ length: 6 }, (_, i) => <Skeleton key={i} className="h-24 rounded-xl" />)}
        </div>
        <div className="grid grid-cols-1 gap-3 lg:grid-cols-2">
          <Skeleton className="h-72 rounded-xl" />
          <Skeleton className="h-72 rounded-xl" />
        </div>
      </div>
    );
  }
  if (state === "error") return <LoadError error={error} what="the SFR3 analytics" onRetry={onRetry} />;
  return (
    <EmptyState
      title="No scorecard data available"
      description="Upload scorecard aggregates to populate the analytic dashboard."
      linkTo={DATA_TAB_LINK["scorecard-aggregate"]}
      linkLabel="Go to Scorecard Aggregate"
      action={<Button variant="outline" size="sm" onClick={onRetry}>Refresh</Button>}
    />
  );
}
