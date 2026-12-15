import { useState } from "react";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@shared/components/ui/select";
import { cn } from "@shared/lib/cn";
import { formatScore } from "@features/sfr3/lib/format";
import { grainCopy } from "@features/sfr3/lib/grain";
import { cohortOf, highlightLast, pickTeam } from "@features/sfr3/lib/trends";
import { HeatmapGrid, type HeatmapColumn } from "@features/sfr3/components/charts/HeatmapGrid";
import { TrendChart, type TrendCategory } from "@features/sfr3/components/charts/TrendChart";
import { Panel } from "@features/sfr3/components/Panel";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

/**
 * Every team's average in every period (old "Team trajectories"). The CORE charts keep series neutral, and the repo's
 * chart tokens are all reds (which would read as the Red band), so instead of one colour per team the lines are
 * neutral and the legend highlights one team at a time: dark, thicker and with its points in the server's band.
 * It opens on the server's default cohort team (the first watchlist entry's team).
 */
export function TeamTrajectoriesPanel({ dashboard, categories }: { dashboard: Sfr3DashboardDto; categories: readonly TrendCategory[] }) {
  const { trends } = dashboard;
  const teams = trends.teamTrajectories.map((t) => t.team);
  const [chosen, setChosen] = useState<string | null | undefined>(undefined);
  // `null` = the user cleared the highlight; `undefined` = never chose (the server's default team).
  const focus = chosen === null ? undefined : pickTeam(teams, chosen, trends.defaultCohortTeam);
  const copy = grainCopy(dashboard.grain);

  return (
    <Panel title="Team trajectories" hint={`Average score per team by ${copy.noun} · select a team to highlight it`}>
      <TrendChart
        label={`Average score per team by ${copy.noun}`}
        categories={categories}
        highlightKey={dashboard.period}
        height={280}
        series={highlightLast(trends.teamTrajectories, focus).map((t) => {
          const on = t.team === focus;
          return {
            key: t.team,
            name: t.team,
            values: t.points.map((p) => p.score),
            bands: on ? t.points.map((p) => p.band) : undefined,
            colorClassName: on ? "text-foreground" : "text-muted-foreground",
            strokeWidth: on ? 2.5 : 1.5,
            points: on,
          };
        })}
      />
      <ul aria-label="Highlight a team" className="mt-3 flex flex-wrap gap-1.5">
        {trends.teamTrajectories.map((t) => {
          const on = t.team === focus;
          return (
            <li key={t.team}>
              <button
                type="button"
                aria-pressed={on}
                onClick={() => setChosen(on ? null : t.team)}
                className={cn(
                  "inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-xs outline-none focus-visible:ring-2 focus-visible:ring-ring",
                  on ? "border-foreground bg-foreground text-background" : "text-muted-foreground hover:bg-muted hover:text-foreground",
                )}
              >
                <span aria-hidden className={cn("h-0.5 w-3 rounded bg-current", !on && "opacity-60")} />
                <span className="font-medium">{t.team}</span>
                <span className="tabular-nums opacity-80">{formatScore(t.latestAverage)}</span>
                <span className="sr-only"> latest average</span>
              </button>
            </li>
          );
        })}
      </ul>
    </Panel>
  );
}

/**
 * One team's members × every period (old "Red-streak cohort", TrendsTab.jsx:148-184): consecutive Red cells stand
 * out. The server orders the members (selected-period score, highest first, unscored last) and picks the default team.
 */
export function CohortPanel({ dashboard, columns, onOpenEmployee }: {
  dashboard: Sfr3DashboardDto; columns: readonly HeatmapColumn[]; onOpenEmployee: (key: string) => void;
}) {
  const { trends } = dashboard;
  const teams = trends.cohorts.map((c) => c.team);
  const [chosen, setChosen] = useState<string>();
  const team = pickTeam(teams, chosen, trends.defaultCohortTeam);
  const cohort = cohortOf(trends, team);
  const copy = grainCopy(dashboard.grain);

  return (
    <Panel
      title="Red-streak cohort"
      hint={`Every member's health per ${copy.noun} for one team · consecutive Red ${copy.plural} stand out · select a name`}
    >
      <Select value={team ?? ""} onValueChange={setChosen}>
        <SelectTrigger className="mb-3 w-full sm:w-56" aria-label="Cohort team">
          <SelectValue placeholder="Team" />
        </SelectTrigger>
        <SelectContent>
          {teams.map((t) => <SelectItem key={t} value={t}>{t}</SelectItem>)}
        </SelectContent>
      </Select>
      {cohort && cohort.members.length > 0 ? (
        <HeatmapGrid
          label={`${cohort.team}: each member's score by ${copy.noun}`}
          columns={columns}
          highlightKey={dashboard.period}
          rows={cohort.members.map((m) => ({
            key: m.key,
            label: m.name,
            onSelect: () => onOpenEmployee(m.key),
            cells: new Map(m.cells.map((c) => [c.period, { score: c.score, band: c.band }])),
          }))}
        />
      ) : (
        <p className="py-2 text-sm text-muted-foreground">No employees are assigned to this team.</p>
      )}
    </Panel>
  );
}
