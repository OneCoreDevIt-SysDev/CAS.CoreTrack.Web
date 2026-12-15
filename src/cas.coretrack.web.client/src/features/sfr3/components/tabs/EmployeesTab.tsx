import { useMemo, useState } from "react";
import { Input } from "@shared/components/ui/input";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@shared/components/ui/select";
import { useDebounce } from "@shared/hooks/useDebounce";
import { ALL_TEAMS, WATCHLIST_DROP_POINTS, WATCHLIST_RED_STREAK, filterEmployees } from "@features/sfr3/lib/employees";
import { grainCopy } from "@features/sfr3/lib/grain";
import { ScatterPlot } from "@features/sfr3/components/charts/ScatterPlot";
import { Panel } from "@features/sfr3/components/Panel";
import { MoverTable, TopPerformerTable, WatchlistTable } from "@features/sfr3/components/tabs/EmployeeTables";
import type { Sfr3DashboardDto } from "@features/sfr3/types";

interface EmployeesTabProps {
  dashboard: Sfr3DashboardDto;
  onOpenEmployee: (key: string) => void;
}

/**
 * Employees (old EmployeesTab.jsx): a name search and a team filter over the at-risk watchlist (every trigger that
 * fired, BR-SFR3-003), the top performers, the most improved and steepest declines, and the consistency map. A row or
 * a point opens the employee dialog.
 */
export function EmployeesTab({ dashboard, onOpenEmployee }: EmployeesTabProps) {
  const [search, setSearch] = useState("");
  const [team, setTeam] = useState(ALL_TEAMS);
  const query = useDebounce(search, 300);
  const lists = useMemo(() => filterEmployees(dashboard.employees, { query, team }), [dashboard.employees, query, team]);

  const copy = grainCopy(dashboard.grain);
  const period = dashboard.periodLabel ?? "";
  const previous = dashboard.previousPeriodLabel ?? copy.previous;
  const filtered = query.trim() !== "" || team !== ALL_TEAMS;
  // The rule is spelled out per grain: a coarser grain smooths the series, so a short list explains itself (old :178-181).
  const watchHint = `Red this ${copy.noun}, on a ${WATCHLIST_RED_STREAK}-${copy.noun} Red streak, or down ${WATCHLIST_DROP_POINTS}+ points vs ${previous} · ${period}`;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-2">
        <Input
          type="search"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          placeholder="Search employee…"
          aria-label="Search employee"
          className="h-8 w-full sm:w-60"
        />
        <Select value={team} onValueChange={setTeam}>
          <SelectTrigger className="w-full sm:w-48" aria-label="Filter by team">
            <SelectValue placeholder="All teams" />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value={ALL_TEAMS}>All teams</SelectItem>
            {dashboard.summary.teams.map((t) => <SelectItem key={t} value={t}>{t}</SelectItem>)}
          </SelectContent>
        </Select>
      </div>

      <div className="grid grid-cols-1 gap-3 lg:grid-cols-2">
        <Panel title="At-risk watchlist" hint={watchHint} meta={lists.watchlist.length > 0 ? `${lists.watchlist.length} flagged` : null}>
          <WatchlistTable rows={lists.watchlist} deltaLabel={copy.deltaAbbr} noun={copy.noun} onOpen={onOpenEmployee} />
        </Panel>
        <Panel title="Top performers" hint={`Highest scores · ${period}`} meta={lists.topPerformers.length > 0 ? `Top ${lists.topPerformers.length}` : null}>
          <TopPerformerTable rows={lists.topPerformers} onOpen={onOpenEmployee} />
        </Panel>
      </div>

      <div className="grid grid-cols-1 gap-3 lg:grid-cols-2">
        <Panel title="Most improved" hint={`Largest gains vs ${previous}`}>
          <MoverTable rows={lists.mostImproved} deltaLabel={copy.deltaAbbr} emptyText={filtered ? "No gains for this filter." : `No gains vs ${previous}.`} onOpen={onOpenEmployee} />
        </Panel>
        <Panel title="Steepest declines" hint={`Largest drops vs ${previous}`}>
          <MoverTable rows={lists.steepestDeclines} deltaLabel={copy.deltaAbbr} emptyText={filtered ? "No declines for this filter." : `No declines vs ${previous}.`} onOpen={onOpenEmployee} />
        </Panel>
      </div>

      <Panel title="Consistency map" hint="Average score (x) vs volatility (y) across all months · select a point">
        {lists.consistencyMap.length > 0 ? (
          <ScatterPlot
            label="Consistency map: average score against volatility"
            xLabel="Average score"
            yLabel="Volatility (std dev)"
            points={lists.consistencyMap.map((p) => ({ key: p.key, name: p.name, x: p.mean, y: p.volatility, band: p.band }))}
            onSelect={onOpenEmployee}
          />
        ) : (
          <p className="py-8 text-center text-sm text-muted-foreground">No employees to plot for this filter.</p>
        )}
      </Panel>
    </div>
  );
}
