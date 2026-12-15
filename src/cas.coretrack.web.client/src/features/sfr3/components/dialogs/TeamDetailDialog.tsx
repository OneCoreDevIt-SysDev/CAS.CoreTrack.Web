import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@shared/components/ui/dialog";
import { formatScore, NO_VALUE } from "@features/sfr3/lib/format";
import { HealthPill } from "@features/sfr3/components/charts/HealthPill";
import { StackedColumns } from "@features/sfr3/components/charts/StackedColumns";
import { TrendChart } from "@features/sfr3/components/charts/TrendChart";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface TeamDetailDialogProps {
  /** The team to show; null = closed. */
  team: string | null;
  dashboard: Sfr3DashboardDto | undefined;
  onClose: () => void;
}

const TH = "h-9 px-2 text-xs font-medium text-muted-foreground";

/**
 * One team (old TeamDetailDialog.jsx): members by health band in every period, the average score trend, the selected
 * period's sub-teams and, when the team reports Notes KPIs, a pointer to Deep Dives. All from the server's `teams`
 * section (and `deepDives` for the pointer).
 */
export function TeamDetailDialog({ team, dashboard, onClose }: TeamDetailDialogProps) {
  const card = team ? dashboard?.teams.teams.find((t) => t.team === team) : undefined;
  const kpiTeam = team ? dashboard?.deepDives.teams.find((t) => t.team === team) : undefined;
  const periods = dashboard?.periods ?? [];
  const description = card && dashboard
    ? [`${card.current.members} members`, dashboard.periodLabel, "health composition and trajectory"].filter(Boolean).join(" · ")
    : "";

  return (
    <Dialog open={card !== undefined} onOpenChange={(open) => { if (!open) onClose(); }}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-3xl">
        {card && dashboard ? (
          <>
            <DialogHeader>
              <DialogTitle>{card.team}</DialogTitle>
              <DialogDescription>{description}</DialogDescription>
            </DialogHeader>
            <div className="min-w-0 space-y-5">
              <section className="space-y-2">
                <h3 className="text-sm font-semibold">Members by health band</h3>
                <StackedColumns
                  label={`${card.team}: members by health band per period`}
                  highlightKey={dashboard.period}
                  columns={card.history.map((h) => {
                    const p = periods.find((x) => x.key === h.period);
                    return {
                      key: h.period, label: p?.shortLabel ?? h.period, longLabel: p?.label,
                      counts: { Green: h.green, Yellow: h.yellow, Red: h.red, Grey: h.grey },
                    };
                  })}
                />
              </section>
              <section className="space-y-2">
                <h3 className="text-sm font-semibold">Average score trend</h3>
                <TrendChart
                  label={`${card.team}: average score by period`}
                  categories={periods.map((p) => ({ key: p.key, label: p.shortLabel, longLabel: p.label }))}
                  highlightKey={dashboard.period}
                  series={[{
                    key: "average", name: "Average score",
                    values: periods.map((p) => card.history.find((h) => h.period === p.key)?.average),
                    bands: periods.map((p) => card.history.find((h) => h.period === p.key)?.band ?? "Grey"),
                  }]}
                />
              </section>
              {card.subTeams.length > 0 ? (
                <section className="space-y-2">
                  <h3 className="text-sm font-semibold">Sub-teams · {dashboard.periodLabel}</h3>
                  <div className="overflow-x-auto rounded-xl border">
                    <table className="w-full text-sm">
                      <thead>
                        <tr className="border-b">
                          <th className={`${TH} text-left`}>Sub-team</th>
                          <th className={`${TH} text-right`}>Avg score</th>
                          <th className={`${TH} text-right`}>Members</th>
                          <th className={`${TH} text-right`}>Health</th>
                        </tr>
                      </thead>
                      <tbody>
                        {card.subTeams.map((s) => (
                          <tr key={s.subTeam} className="border-b last:border-0">
                            <td className="px-2 py-2 font-medium">{s.subTeam}</td>
                            <td className="px-2 py-2 text-right tabular-nums">{s.average === undefined ? NO_VALUE : formatScore(s.average)}</td>
                            <td className="px-2 py-2 text-right tabular-nums">{s.members}</td>
                            <td className="px-2 py-2 text-right"><HealthPill score={s.average} band={s.band} showLabel /></td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </section>
              ) : null}
              {kpiTeam ? (
                <p className="rounded-md border-l-2 border-primary bg-primary/5 px-3 py-2 text-xs text-muted-foreground dark:border-sidebar-primary">
                  This team is natively measured on <span className="font-semibold text-foreground">{kpiTeam.primaryKpi}</span> — see the
                  Deep Dives tab for the full driver breakdown.
                </p>
              ) : null}
            </div>
          </>
        ) : null}
      </DialogContent>
    </Dialog>
  );
}
