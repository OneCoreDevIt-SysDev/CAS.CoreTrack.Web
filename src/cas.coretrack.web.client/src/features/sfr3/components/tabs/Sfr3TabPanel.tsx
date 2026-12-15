import type { ReactNode } from "react";
import { SFR3_TAB_LABELS, type Sfr3AnalyticTab, type Sfr3DataTab } from "@features/sfr3/lib/tabs";
import { GuideTab } from "@features/sfr3/components/guide/GuideTab";
import { DeepDivesTab } from "@features/sfr3/components/tabs/DeepDivesTab";
import { EmployeesTab } from "@features/sfr3/components/tabs/EmployeesTab";
import { OverviewTab } from "@features/sfr3/components/tabs/OverviewTab";
import { PlaceholderTab } from "@features/sfr3/components/tabs/PlaceholderTab";
import { TeamsTab } from "@features/sfr3/components/tabs/TeamsTab";
import { TrendsTab } from "@features/sfr3/components/tabs/TrendsTab";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

/** What an analytic tab gets: the server's read model and the two drill-downs (dialogs live on the page). */
export interface Sfr3TabContext {
  dashboard: Sfr3DashboardDto;
  openTeam: (team: string) => void;
  openEmployee: (key: string) => void;
}

/**
 * The tab registry. Add a tab by replacing its entry: analytic tabs render from the read model (shown only once it has
 * data; the page shows loading, error and empty states instead), data tabs render on their own (they page through the
 * imported rows and must work while the dashboard is empty, since that is where data gets uploaded).
 */
const ANALYTIC: Record<Sfr3AnalyticTab, (ctx: Sfr3TabContext) => ReactNode> = {
  overview: ({ dashboard, openTeam }) => <OverviewTab dashboard={dashboard} onOpenTeam={openTeam} />,
  teams: ({ dashboard, openTeam }) => <TeamsTab dashboard={dashboard} onOpenTeam={openTeam} />,
  employees: ({ dashboard, openEmployee }) => <EmployeesTab dashboard={dashboard} onOpenEmployee={openEmployee} />,
  trends: ({ dashboard, openEmployee }) => <TrendsTab dashboard={dashboard} onOpenEmployee={openEmployee} />,
  "deep-dives": ({ dashboard, openEmployee }) => <DeepDivesTab dashboard={dashboard} onOpenEmployee={openEmployee} />,
  guide: ({ dashboard }) => <GuideTab dashboard={dashboard} />,
};

const DATA: Record<Sfr3DataTab, () => ReactNode> = {
  "performance-metrics": () => <PlaceholderTab title={SFR3_TAB_LABELS["performance-metrics"]} />,
  "scorecard-aggregate": () => <PlaceholderTab title={SFR3_TAB_LABELS["scorecard-aggregate"]} />,
};

export function AnalyticTabPanel({ tab, context }: { tab: Sfr3AnalyticTab; context: Sfr3TabContext }) {
  return <>{ANALYTIC[tab](context)}</>;
}

export function DataTabPanel({ tab }: { tab: Sfr3DataTab }) {
  return <>{DATA[tab]()}</>;
}
