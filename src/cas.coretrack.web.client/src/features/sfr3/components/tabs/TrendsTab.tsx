import { grainCopy } from "@features/sfr3/lib/grain";
import { comparisonRows } from "@features/sfr3/lib/trends";
import { ComparisonBars } from "@features/sfr3/components/charts/ComparisonBars";
import { TrendChart } from "@features/sfr3/components/charts/TrendChart";
import { EmptyState } from "@features/sfr3/components/EmptyState";
import { Panel } from "@features/sfr3/components/Panel";
import { CohortPanel, TeamTrajectoriesPanel } from "@features/sfr3/components/tabs/TrendPanels";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface TrendsTabProps {
  dashboard: Sfr3DashboardDto;
  onOpenEmployee: (key: string) => void;
}

/**
 * Trends (old TrendsTab.jsx): full-history views over the whole scored population. Only the period-over-period card
 * and the cohort's order follow the selected period; everything else spans every period. All from the server's
 * `trends` section; bands and averages are never worked out here (BR-SFR3-002).
 */
export function TrendsTab({ dashboard, onOpenEmployee }: TrendsTabProps) {
  const { trends, summary } = dashboard;
  const copy = grainCopy(dashboard.grain);
  if (dashboard.periods.length === 0) {
    return <EmptyState title="No trend data" description="No scorecard history is available to chart yet." />;
  }

  const columns = dashboard.periods.map((p) => ({ key: p.key, label: p.shortLabel, longLabel: p.label }));
  const comparison = trends.periodOverPeriod;
  const previousLabel = dashboard.previousPeriodLabel ?? comparison?.previousPeriod ?? "";
  const currentLabel = dashboard.periodLabel ?? comparison?.period ?? "";

  return (
    <div className="space-y-4">
      <Panel title="Organisation trend" hint={`Average score across all scored employees · ${summary.span}`}>
        <TrendChart
          label={`Organisation average score by ${copy.noun}`}
          categories={columns}
          highlightKey={dashboard.period}
          height={240}
          area
          series={[{
            key: "org",
            name: "Organisation average",
            values: trends.organisationTrend.map((p) => p.score),
            bands: trends.organisationTrend.map((p) => p.band),
          }]}
        />
      </Panel>

      <TeamTrajectoriesPanel dashboard={dashboard} categories={columns} />

      <Panel
        title={`${copy.deltaLong} by team`}
        hint={comparison ? `${currentLabel} vs ${previousLabel}` : `No prior ${copy.noun}`}
      >
        {comparison && comparison.teams.length > 0 ? (
          <ComparisonBars
            label={`Average score by team, ${currentLabel} against ${previousLabel}`}
            previousLabel={previousLabel}
            currentLabel={currentLabel}
            rows={comparisonRows(comparison, dashboard.teams.teams).map((r) => ({ key: r.team, label: r.team, ...r }))}
          />
        ) : (
          <p className="py-2 text-sm text-muted-foreground">No prior {copy.noun} is available to compare against.</p>
        )}
      </Panel>

      <CohortPanel dashboard={dashboard} columns={columns} onOpenEmployee={onOpenEmployee} />
    </div>
  );
}
