import { useState } from "react";
import { IconInfoCircle } from "@tabler/icons-react";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@shared/components/ui/select";
import { cn } from "@shared/lib/cn";
import { formatScore } from "@features/sfr3/lib/format";
import { DATA_TAB_LINK } from "@features/sfr3/lib/tabs";
import { kpiValues, pickTeam, primaryKpi } from "@features/sfr3/lib/trends";
import { niceAxis } from "@features/sfr3/components/charts/scale";
import { TrendChart } from "@features/sfr3/components/charts/TrendChart";
import { EmptyState } from "@features/sfr3/components/EmptyState";
import { Panel } from "@features/sfr3/components/Panel";
import { StatCard } from "@features/sfr3/components/StatCard";
import { KpiMemberTable } from "@features/sfr3/components/tabs/KpiMemberTable";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface DeepDivesTabProps {
  dashboard: Sfr3DashboardDto;
  onOpenEmployee: (key: string) => void;
}

/**
 * Deep Dives (old DeepDivesTab.jsx): a team's own measures read from the Notes of its Performance Metric rows, with the
 * primary KPI (the one the team reports most) leading the cards, the trend and the member table. Labelled with the
 * server's source note: these are derived from Notes and are not part of the SFR3 score (ruling R14). Full history at
 * the grain; not scoped to the selected period.
 */
export function DeepDivesTab({ dashboard, onOpenEmployee }: DeepDivesTabProps) {
  const { deepDives } = dashboard;
  const [chosen, setChosen] = useState<string>();
  const names = deepDives.teams.map((t) => t.team);
  const team = deepDives.teams.find((t) => t.team === pickTeam(names, chosen));

  if (!team) {
    return (
      <EmptyState
        title="No native KPI data"
        description="No numeric KPI values were found in the Notes of the Performance Metric rows."
        linkTo={DATA_TAB_LINK["performance-metrics"]}
        linkLabel="Go to Performance Metrics"
      />
    );
  }

  // The picker lists only teams whose Notes hold numbers, so say why it is shorter than the rest of the dashboard
  // (old :69-84). The server counts the covered teams among the scorecard teams.
  const missing = deepDives.scorecardTeamCount - deepDives.coveredTeamCount;
  const primary = primaryKpi(team);
  const values = kpiValues(primary, team.periods);
  const axis = niceAxis(Math.max(0, ...values.map((v) => v ?? 0)));

  return (
    <div className="space-y-4">
      <div className="space-y-2">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5">
          <span className="text-[11px] font-semibold tracking-wide text-muted-foreground uppercase">Team</span>
          <Select value={team.team} onValueChange={setChosen}>
            <SelectTrigger className="w-full sm:w-64" aria-label="Team">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {names.map((t) => <SelectItem key={t} value={t}>{t}</SelectItem>)}
            </SelectContent>
          </Select>
          {missing > 0 ? (
            <span className="text-xs text-muted-foreground">
              {deepDives.coveredTeamCount} of {deepDives.scorecardTeamCount} teams listed: {missing === 1 ? "the other has" : "the others have"} no
              numeric values in their Performance Metric notes.
            </span>
          ) : null}
        </div>
        <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
          <IconInfoCircle aria-hidden className="mt-px size-3.5 shrink-0" />
          {deepDives.sourceNote}
        </p>
      </div>

      <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-5">
        {team.kpis.map((kpi) => {
          const isPrimary = kpi.label === team.primaryKpi;
          return (
            <StatCard
              key={kpi.label}
              label={kpi.label}
              value={formatScore(kpi.latest)}
              valueClassName="tabular-nums"
              className={cn(isPrimary && "ring-foreground/25")}
              sub={<>
                {isPrimary ? <span className="rounded-full border border-foreground/25 px-2 py-0.5 text-[11px] font-semibold">Primary</span> : null}
                <span className="text-muted-foreground">team avg · latest period</span>
              </>}
            />
          );
        })}
      </div>

      {primary ? (
        // KPI values are averaged per month inside each period, so the label holds at every grain (old :189-191).
        <Panel title={`${primary.label} over time`} meta="Team average per month">
          <TrendChart
            label={`${team.team}: ${primary.label}, team average per month, by period`}
            categories={team.periods.map((p) => ({ key: p.key, label: p.shortLabel, longLabel: p.label }))}
            yDomain={[0, axis.max]}
            yTicks={Math.round(axis.max / axis.step)}
            series={[{ key: primary.label, name: primary.label, values }]}
          />
        </Panel>
      ) : null}

      <Panel title="Member KPIs · latest period" meta={`${team.members.length} with parsed metrics`}>
        <KpiMemberTable team={team} onOpenEmployee={onOpenEmployee} />
      </Panel>
    </div>
  );
}
