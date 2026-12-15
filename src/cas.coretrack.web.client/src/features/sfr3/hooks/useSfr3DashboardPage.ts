import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import { anchorForGrainChange } from "@features/sfr3/lib/period";
import { DEFAULT_GRAIN } from "@features/sfr3/lib/grain";
import { isDataTab, sfr3TabFrom, type Sfr3Tab } from "@features/sfr3/lib/tabs";
import { useSfr3Dashboard } from "@features/sfr3/queries";
import type { AnalyticsState } from "@features/sfr3/components/AnalyticsFallback";
import type { Sfr3DashboardRequest, Sfr3Grain } from "@features/sfr3/types";

/**
 * State behind the SFR3 dashboard: the tab (in `?tab=`, so a refresh or an empty-state link lands on it), the grain and
 * period sent to the server, the read model, and which team / employee dialog is open.
 */
export function useSfr3DashboardPage() {
  const [params, setParams] = useSearchParams();
  const tab = sfr3TabFrom(params.get("tab"));
  const [request, setRequest] = useState<Sfr3DashboardRequest>({ grain: DEFAULT_GRAIN });
  const query = useSfr3Dashboard(request);
  const dashboard = query.data;
  const [team, setTeam] = useState<string | null>(null);
  const [employee, setEmployee] = useState<string | null>(null);

  const state: AnalyticsState = query.isLoading ? "loading" : query.isError && !dashboard ? "error" : !dashboard?.period ? "empty" : "ready";

  return {
    tab,
    dataTab: isDataTab(tab),
    changeTab: (value: string) => setParams({ tab: value as Sfr3Tab }, { replace: true }),
    grain: request.grain ?? DEFAULT_GRAIN,
    dashboard,
    state,
    query,
    /** A new grain keeps the period on screen: its last month with data is sent as the anchor. */
    changeGrain: (grain: Sfr3Grain) => setRequest({ grain, period: anchorForGrainChange(dashboard) }),
    changePeriod: (period: string) => setRequest((current) => ({ ...current, period })),
    isUpdating: query.isFetching && !query.isLoading,
    team, openTeam: setTeam, closeTeam: () => setTeam(null),
    employee, openEmployee: setEmployee, closeEmployee: () => setEmployee(null),
  };
}
