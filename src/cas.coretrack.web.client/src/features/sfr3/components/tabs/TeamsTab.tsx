import { cn } from "@shared/lib/cn";
import { BAND_TEXT_CLASSES, bandTone } from "@features/sfr3/lib/bands";
import { formatScore } from "@features/sfr3/lib/format";
import { grainCopy } from "@features/sfr3/lib/grain";
import { DeltaBadge } from "@features/sfr3/components/charts/DeltaBadge";
import { RagBar } from "@features/sfr3/components/charts/RagBar";
import { SparkLine } from "@features/sfr3/components/charts/SparkLine";
import { EmptyState } from "@features/sfr3/components/EmptyState";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface TeamsTabProps {
  dashboard: Sfr3DashboardDto;
  onOpenTeam: (team: string) => void;
}

/**
 * Teams (old TeamsTab.jsx): one card per team in the server's order (highest average first, teams without one last),
 * each with its average, health mix, change against the previous period and its run of averages. A card opens the
 * team dialog.
 */
export function TeamsTab({ dashboard, onOpenTeam }: TeamsTabProps) {
  const copy = grainCopy(dashboard.grain);
  const cards = dashboard.teams.teams;
  if (cards.length === 0) {
    return <EmptyState title="No team data" description="No teams have scorecard aggregates for this period yet." />;
  }

  return (
    <ul className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
      {cards.map((card) => {
        const tone = bandTone(card.current.band);
        return (
          <li key={card.team} className="min-w-0">
            <button
              type="button"
              onClick={() => onOpenTeam(card.team)}
              className="group flex h-full w-full flex-col rounded-xl bg-card p-4 text-left ring-1 ring-foreground/10 transition outline-none hover:shadow-md hover:ring-primary/40 focus-visible:ring-3 focus-visible:ring-ring/50 dark:hover:ring-sidebar-primary/50"
            >
              <span className="flex w-full items-start justify-between gap-3">
                <span className="min-w-0">
                  <span className="block truncate text-sm font-semibold group-hover:text-primary dark:group-hover:text-sidebar-primary">{card.team}</span>
                  <span className="block text-xs text-muted-foreground">{card.current.members} member(s) · {dashboard.periodLabel}</span>
                </span>
                <span className={cn("text-2xl font-semibold tabular-nums", BAND_TEXT_CLASSES[tone])}>
                  {formatScore(card.current.average)}
                  <span className="sr-only"> average ({card.current.band})</span>
                </span>
              </span>
              <RagBar mix={card.current} heightClassName="h-2" showLegend={false} className="mt-3 w-full" />
              <span className="mt-2 flex w-full items-center justify-between gap-3">
                <DeltaBadge delta={card.delta} suffix={` ${copy.deltaAbbr}`} />
                {/* Band-coloured on purpose: the card has no other trend cue (old TeamsTab.jsx:62-67). */}
                <SparkLine values={card.history.map((h) => h.average)} colorClassName={tone === "grey" ? "text-muted-foreground" : BAND_TEXT_CLASSES[tone]} />
              </span>
            </button>
          </li>
        );
      })}
    </ul>
  );
}
