import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import { anchorForGrainChange } from "@features/sfr3/lib/period";
import { DEFAULT_GRAIN } from "@features/sfr3/lib/grain";
import { isDataTab, sfr3TabFrom, type Sfr3Tab } from "@features/sfr3/lib/tabs";
import { useSfr3Dashboard } from "@features/sfr3/queries";
import type { AnalyticsState, FallbackAction } from "@features/sfr3/components/AnalyticsFallback";
import type { Sfr3DashboardDto, Sfr3DashboardRequest, Sfr3Grain } from "@features/sfr3/types";

/**
 * State behind the SFR3 dashboard: the tab (in `?tab=`, so a refresh or an empty-state link lands on it), the grain and
 * period sent to the server, the read model, and which team / employee dialog is open.
 *
 * When a period's request fails, TanStack drops the placeholder (the previous answer), so the page would lose its
 * period controls and "Try again" could only repeat the failing period. The hook keeps the last successful answer:
 * the controls keep showing it (any change starts from its grain), and the error offers a way back to it.
 */
export function useSfr3DashboardPage() {
  const [params, setParams] = useSearchParams();
  const tab = sfr3TabFrom(params.get("tab"));
  const [request, setRequest] = useState<Sfr3DashboardRequest>({ grain: DEFAULT_GRAIN });
  const query = useSfr3Dashboard(request);
  const dashboard = query.data;
  const [good, setGood] = useState<{ dashboard: Sfr3DashboardDto; request: Sfr3DashboardRequest }>();
  // Derived state, adjusted during render (React's "storing information from previous renders" pattern).
  // The request is kept with it, so going back hits the cache instead of asking again.
  if (dashboard && !query.isPlaceholderData && dashboard !== good?.dashboard) setGood({ dashboard, request });
  const lastGood = good?.dashboard;
  const [team, setTeam] = useState<string | null>(null);
  const [employee, setEmployee] = useState<string | null>(null);

  const failed = query.isError && !dashboard;
  const state: AnalyticsState = query.isLoading ? "loading" : failed ? "error" : !dashboard?.period ? "empty" : "ready";
  /** The answer the header controls show: the current one, or after a failure the last one that worked. */
  const shown = dashboard ?? (failed ? lastGood : undefined);
  const grain: Sfr3Grain = failed && lastGood ? lastGood.grain : (request.grain ?? DEFAULT_GRAIN);

  const back: FallbackAction | undefined = !failed
    ? undefined
    : good?.dashboard.period
      ? { label: `Back to ${good.dashboard.periodLabel ?? good.dashboard.period}`, run: () => setRequest(good.request) }
      : request.period !== undefined || request.grain !== DEFAULT_GRAIN
        ? { label: "Back to the latest period", run: () => setRequest({ grain: DEFAULT_GRAIN }) }
        : undefined;

  return {
    tab,
    dataTab: isDataTab(tab),
    changeTab: (value: string) => setParams({ tab: value as Sfr3Tab }, { replace: true }),
    grain,
    dashboard,
    shown,
    state,
    query,
    back,
    /** A new grain keeps the period on screen: its last month with data is sent as the anchor. */
    changeGrain: (next: Sfr3Grain) => setRequest({ grain: next, period: anchorForGrainChange(shown) }),
    changePeriod: (period: string) => setRequest({ grain, period }),
    isUpdating: query.isFetching && !query.isLoading,
    team, openTeam: setTeam, closeTeam: () => setTeam(null),
    employee, openEmployee: setEmployee, closeEmployee: () => setEmployee(null),
  };
}
