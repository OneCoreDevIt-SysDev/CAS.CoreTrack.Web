import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@shared/components/ui/dialog";
import { cn } from "@shared/lib/cn";
import { BAND_TEXT_CLASSES, bandTone } from "@features/sfr3/lib/bands";
import { formatScore, initialsOf } from "@features/sfr3/lib/format";
import { HeatmapGrid } from "@features/sfr3/components/charts/HeatmapGrid";
import { TrendChart } from "@features/sfr3/components/charts/TrendChart";
import { StatCard } from "@features/sfr3/components/StatCard";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface EmployeeDetailDialogProps {
  /** The person's key (BR-SFR3-004: the trimmed, lower-cased system name); null = closed. */
  employeeKey: string | null;
  dashboard: Sfr3DashboardDto | undefined;
  onClose: () => void;
}

/**
 * One employee (old EmployeeDrillDialog.jsx): the selected period's score with the team rank, lifetime average and
 * volatility, the health history strip, the score trend and, when they report Notes KPIs, their latest KPIs. From the
 * server's `employees.people` (and `deepDives` for the KPIs); a period the person has no row in shows as a gap.
 */
export function EmployeeDetailDialog({ employeeKey, dashboard, onClose }: EmployeeDetailDialogProps) {
  const person = employeeKey ? dashboard?.employees.people.find((p) => p.key === employeeKey) : undefined;
  const kpis = employeeKey ? dashboard?.deepDives.teams.flatMap((t) => t.members).find((m) => m.key === employeeKey) : undefined;
  const periods = dashboard?.periods ?? [];
  const history = new Map((person?.history ?? []).map((h) => [h.period, h]));
  const rank = person?.teamRank !== undefined && person.teamScoredCount !== undefined
    ? ` · rank ${person.teamRank} of ${person.teamScoredCount} in team` : "";

  return (
    <Dialog open={person !== undefined} onOpenChange={(open) => { if (!open) onClose(); }}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-3xl">
        {person && dashboard ? (
          <>
            <DialogHeader>
              <div className="flex items-center gap-3 pr-8">
                <span aria-hidden className="flex size-12 shrink-0 items-center justify-center rounded-full bg-primary/10 font-semibold text-primary dark:bg-sidebar-primary/15 dark:text-sidebar-primary">
                  {initialsOf(person.name)}
                </span>
                <div className="min-w-0">
                  <DialogTitle>{person.name}</DialogTitle>
                  <DialogDescription>
                    {person.team}{person.subTeam ? ` · ${person.subTeam}` : ""}{rank} ({dashboard.periodLabel})
                  </DialogDescription>
                </div>
              </div>
            </DialogHeader>
            <div className="min-w-0 space-y-5">
              <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
                <StatCard
                  label="Latest score"
                  value={person.score === undefined ? "n/a" : formatScore(person.score)}
                  valueClassName={cn("tabular-nums", BAND_TEXT_CLASSES[bandTone(person.band)])}
                  sub={<span className="text-muted-foreground">{person.band}</span>}
                />
                <StatCard label="Average" value={formatScore(person.mean)} valueClassName="tabular-nums" />
                <StatCard label="Volatility" value={formatScore(person.volatility)} valueClassName="tabular-nums" />
                <StatCard label="Months tracked" value={person.monthsTracked} valueClassName="tabular-nums" />
              </div>
              <section className="space-y-2">
                <h3 className="text-sm font-semibold">Health history</h3>
                <HeatmapGrid
                  label={`${person.name}: score by period`}
                  columns={periods.map((p) => ({ key: p.key, label: p.shortLabel, longLabel: p.label }))}
                  highlightKey={dashboard.period}
                  rows={[{ key: person.key, label: "Score", cells: new Map([...history].map(([k, h]) => [k, { score: h.score, band: h.band }])) }]}
                />
              </section>
              <section className="space-y-2">
                <h3 className="text-sm font-semibold">Score trend</h3>
                <TrendChart
                  label={`${person.name}: score by period`}
                  categories={periods.map((p) => ({ key: p.key, label: p.shortLabel, longLabel: p.label }))}
                  highlightKey={dashboard.period}
                  series={[{
                    key: "score", name: "Score",
                    values: periods.map((p) => history.get(p.key)?.score),
                    bands: periods.map((p) => history.get(p.key)?.band ?? "Grey"),
                  }]}
                />
              </section>
              {kpis && kpis.values.length > 0 ? (
                <section className="space-y-2">
                  <div className="flex items-baseline justify-between gap-3">
                    <h3 className="text-sm font-semibold">Native KPIs · latest period</h3>
                    <span className="text-xs text-muted-foreground">{kpis.periodLabel}</span>
                  </div>
                  <ul className="grid grid-cols-2 gap-3 md:grid-cols-4">
                    {kpis.values.map((v) => (
                      <li key={v.label} className="rounded-lg bg-muted/60 px-3 py-2">
                        <span className="block text-[11px] font-semibold text-muted-foreground uppercase">{v.label}</span>
                        <span className="block text-lg font-semibold tabular-nums">{formatScore(v.value)}</span>
                      </li>
                    ))}
                  </ul>
                  <p className="text-xs text-muted-foreground">{dashboard.deepDives.sourceNote}</p>
                </section>
              ) : null}
            </div>
          </>
        ) : null}
      </DialogContent>
    </Dialog>
  );
}
