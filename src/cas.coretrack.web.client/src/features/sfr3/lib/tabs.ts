/**
 * The dashboard's tabs (prototype §2 SFR3; old `constants/analytics.js` ANALYTIC_TABS and DATA_TABS). The analytic
 * tabs read the dashboard read model and follow the reporting period; the two data tabs page through the imported rows
 * with their own filters, so the period controls hide on them. The tab content registry is
 * components/tabs/Sfr3TabPanel.tsx (5b and 5c replace its placeholder entries). Pure: no React.
 */

export const ANALYTIC_TAB_KEYS = ["overview", "teams", "employees", "trends", "deep-dives", "guide"] as const;
export const DATA_TAB_KEYS = ["performance-metrics", "scorecard-aggregate"] as const;

export type Sfr3AnalyticTab = (typeof ANALYTIC_TAB_KEYS)[number];
export type Sfr3DataTab = (typeof DATA_TAB_KEYS)[number];
export type Sfr3Tab = Sfr3AnalyticTab | Sfr3DataTab;

export const SFR3_TAB_LABELS: Record<Sfr3Tab, string> = {
  overview: "Overview",
  teams: "Teams",
  employees: "Employees",
  trends: "Trends",
  "deep-dives": "Deep Dives",
  guide: "Guide",
  "performance-metrics": "Performance Metrics",
  "scorecard-aggregate": "Scorecard Aggregate",
};

export const DEFAULT_SFR3_TAB: Sfr3Tab = "overview";

const ALL: readonly string[] = [...ANALYTIC_TAB_KEYS, ...DATA_TAB_KEYS];

/**
 * The tab named in `?tab=`, or Overview.
 *
 * @example
 * sfr3TabFrom("teams")   // → "teams"
 * sfr3TabFrom("nothing") // → "overview"
 */
export function sfr3TabFrom(value: string | null): Sfr3Tab {
  return value !== null && ALL.includes(value) ? (value as Sfr3Tab) : DEFAULT_SFR3_TAB;
}

export function isDataTab(tab: Sfr3Tab): tab is Sfr3DataTab {
  return (DATA_TAB_KEYS as readonly string[]).includes(tab);
}

/** Relative links that switch to a data tab, for empty states that point at the upload. */
export const DATA_TAB_LINK: Record<Sfr3DataTab, string> = {
  "performance-metrics": "?tab=performance-metrics",
  "scorecard-aggregate": "?tab=scorecard-aggregate",
};
