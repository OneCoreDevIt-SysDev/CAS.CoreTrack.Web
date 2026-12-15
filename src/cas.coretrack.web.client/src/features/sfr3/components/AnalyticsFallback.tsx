import { Button } from "@shared/components/ui/button";
import { Skeleton } from "@shared/components/ui/skeleton";
import { LoadError } from "@features/scorecards/components/LoadError";
import { DATA_TAB_LINK } from "@features/sfr3/lib/tabs";
import { EmptyState } from "@features/sfr3/components/EmptyState";
import { GuideTab } from "@features/sfr3/components/guide/GuideTab";

export type AnalyticsState = "loading" | "error" | "empty" | "ready";

/** A second way out of a failed load, e.g. back to the last period that worked. */
export interface FallbackAction {
  label: string;
  run: () => void;
}

interface AnalyticsFallbackProps {
  state: Exclude<AnalyticsState, "ready">;
  error: unknown;
  onRetry: () => void;
  back?: FallbackAction;
}

/**
 * Loading, error and empty replace the ANALYTIC panels only (old `AnalyticDashboard.jsx:107-160`): the tab bar and the
 * data tabs stay usable, because an empty dashboard is fixed by uploading in the Scorecard Aggregate tab. The error and
 * empty states show the Guide underneath, as the old page did: it explains the page to the person facing an empty one.
 */
export function AnalyticsFallback({ state, error, onRetry, back }: AnalyticsFallbackProps) {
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
  return (
    <div className="space-y-6">
      {state === "error" ? (
        <div className="space-y-2">
          <LoadError error={error} what="the SFR3 analytics" onRetry={onRetry} />
          {back ? (
            <Button type="button" variant="outline" size="sm" onClick={back.run}>{back.label}</Button>
          ) : null}
        </div>
      ) : (
        <EmptyState
          title="No scorecard data available"
          description="Upload scorecard aggregates to populate the analytic dashboard."
          linkTo={DATA_TAB_LINK["scorecard-aggregate"]}
          linkLabel="Go to Scorecard Aggregate"
          action={<Button variant="outline" size="sm" onClick={onRetry}>Refresh</Button>}
        />
      )}
      <GuideTab />
    </div>
  );
}
