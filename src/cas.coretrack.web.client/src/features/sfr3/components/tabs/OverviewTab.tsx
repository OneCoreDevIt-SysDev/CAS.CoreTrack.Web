import { BAND_TEXT_CLASSES } from "@features/sfr3/lib/bands";
import { formatScore, percentOf } from "@features/sfr3/lib/format";
import { grainCopy } from "@features/sfr3/lib/grain";
import { BarList } from "@features/sfr3/components/charts/BarList";
import { DeltaBadge } from "@features/sfr3/components/charts/DeltaBadge";
import { HeatmapGrid } from "@features/sfr3/components/charts/HeatmapGrid";
import { RagBar } from "@features/sfr3/components/charts/RagBar";
import { SparkLine } from "@features/sfr3/components/charts/SparkLine";
import { Panel } from "@features/sfr3/components/Panel";
import { StatCard } from "@features/sfr3/components/StatCard";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface OverviewTabProps {
  dashboard: Sfr3DashboardDto;
  onOpenTeam: (team: string) => void;
}

/**
 * Overview (old OverviewTab.jsx): the organisation KPI row, the team ranking with the organisation average, the health
 * mix and the team movers, then the team × period heatmap. Every figure is the server's `overview` section.
 */
export function OverviewTab({ dashboard, onOpenTeam }: OverviewTabProps) {
  const { overview, periodLabel, previousPeriodLabel } = dashboard;
  const org = overview.organisation;
  const copy = grainCopy(dashboard.grain);
  const versus = previousPeriodLabel ? `vs ${previousPeriodLabel}` : `no prior ${copy.noun}`;
  const columns = dashboard.periods.map((p) => ({ key: p.key, label: p.shortLabel, longLabel: p.label }));
  // A team with no scored member has no rank: a 0-length bar would read as a rock-bottom score (old :54-60).
  const ranked = overview.teamRanking.flatMap((t) => (t.average === undefined ? [] : [{ key: t.team, label: t.team, value: t.average, band: t.band }]));
  const move = overview.biggestMove;

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-6">
        <StatCard
          label="Org average score"
          value={formatScore(org.average)}
          valueClassName="tabular-nums"
          sub={<><DeltaBadge delta={overview.organisationDelta} /><span className="text-muted-foreground">{versus}</span></>}
          spark={<SparkLine values={overview.organisationTrend.map((p) => p.score)} width={64} height={22} area />}
        />
        <StatCard
          label="Healthy · Green"
          value={`${percentOf(org.green, org.scored)}%`}
          valueClassName="tabular-nums"
          sub={<span className="text-muted-foreground">{org.green} of {org.scored} scored</span>}
        />
        <StatCard
          label="At risk · Red"
          value={`${percentOf(org.red, org.scored)}%`}
          valueClassName={`tabular-nums ${BAND_TEXT_CLASSES.red}`}
          sub={<span className="text-muted-foreground">{org.red} people{overview.previousOrganisation ? ` (was ${overview.previousOrganisation.red})` : ""}</span>}
        />
        <StatCard
          label="Scored coverage"
          value={`${org.scored}/${org.members}`}
          valueClassName="tabular-nums"
          sub={<span className="text-muted-foreground">{org.grey} not finalized</span>}
        />
        <StatCard
          label="Top team"
          value={overview.topTeam?.team}
          valueClassName="text-lg leading-snug"
          sub={<span className="text-muted-foreground tabular-nums">{overview.topTeam?.average !== undefined ? `${formatScore(overview.topTeam.average)} avg` : "no data"}</span>}
        />
        <StatCard
          label={move && move.delta < 0 ? "Biggest drop" : "Biggest gain"}
          value={move?.team}
          valueClassName="text-lg leading-snug"
          sub={<DeltaBadge delta={move?.delta} suffix=" pts" />}
        />
      </div>

      <div className="grid grid-cols-1 gap-3 lg:grid-cols-5">
        <Panel title="Team ranking" hint={`Average score by team · dashed line = org average (${formatScore(org.average)})`} className="lg:col-span-3">
          {ranked.length > 0 ? (
            <BarList
              items={ranked}
              label={`Average score by team, ${periodLabel ?? ""}`}
              reference={org.average !== undefined ? { value: org.average, label: "Org average" } : undefined}
            />
          ) : (
            <p className="py-8 text-center text-sm text-muted-foreground">No team scores for {periodLabel}.</p>
          )}
        </Panel>

        <div className="space-y-3 lg:col-span-2">
          <Panel title="Health mix" hint={periodLabel}>
            <RagBar mix={org} heightClassName="h-6" />
          </Panel>
          <Panel title={`${copy.deltaLong} movers`} hint={versus}>
            {overview.movers.length > 0 ? (
              <ul className="max-h-72 overflow-y-auto">
                {overview.movers.map((m) => (
                  <li key={m.team} className="flex items-center justify-between gap-3 border-b py-1.5 text-sm last:border-0">
                    <span className="truncate font-medium">{m.team}</span>
                    <DeltaBadge delta={m.delta} />
                  </li>
                ))}
              </ul>
            ) : (
              <p className="py-2 text-sm text-muted-foreground">No comparable {copy.plural} yet.</p>
            )}
          </Panel>
        </div>
      </div>

      <Panel title={`Team × ${copy.noun} heatmap`} hint="Average score by team over time · select a team for detail">
        <HeatmapGrid
          label={`Team average score by ${copy.noun}`}
          columns={columns}
          highlightKey={dashboard.period}
          rows={overview.heatmap.map((row) => ({
            key: row.team,
            label: row.team,
            onSelect: () => onOpenTeam(row.team),
            cells: new Map(row.cells.map((c) => [c.period, { score: c.score, band: c.band }])),
          }))}
        />
      </Panel>
    </div>
  );
}

