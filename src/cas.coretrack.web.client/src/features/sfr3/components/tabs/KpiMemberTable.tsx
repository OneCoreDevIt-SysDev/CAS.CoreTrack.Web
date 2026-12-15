import { cn } from "@shared/lib/cn";
import { formatScore } from "@features/sfr3/lib/format";
import { latestKpiPeriod } from "@features/sfr3/lib/trends";
import type { Sfr3KpiTeamDto } from "@features/sfr3/types";

const TH = "h-9 px-2 text-left align-middle text-xs font-medium whitespace-nowrap text-muted-foreground";
const TD = "px-2 py-2 align-middle";

/**
 * The team's members with their Notes KPIs at their own latest metric period (old DeepDivesTab.jsx:224-293), in the
 * server's order (primary KPI highest first). Only someone who also has Scorecard Aggregate rows can open the employee
 * dialog; a metrics-only member is a plain row. A member last reported in an older period shows that period's label.
 */
export function KpiMemberTable({ team, onOpenEmployee }: { team: Sfr3KpiTeamDto; onOpenEmployee: (key: string) => void }) {
  if (team.members.length === 0) return <p className="text-sm text-muted-foreground">No members with parsed metrics.</p>;
  const latest = latestKpiPeriod(team);

  return (
    <div className="max-h-[28rem] overflow-auto">
      <table className="w-full caption-bottom text-sm">
        <thead className="[&_th]:sticky [&_th]:top-0 [&_th]:z-10 [&_th]:border-b [&_th]:bg-card">
          <tr>
            <th className={TH}>Employee</th>
            {team.memberLabels.map((label) => (
              <th key={label} className={cn(TH, "text-right")}>{label}</th>
            ))}
          </tr>
        </thead>
        <tbody className="[&_tr:last-child]:border-0">
          {team.members.map((member) => {
            const values = new Map(member.values.map((v) => [v.label, v.value]));
            const open = member.hasScoreHistory ? () => onOpenEmployee(member.key) : undefined;
            return (
              <tr key={member.key} className={cn("border-b", open && "cursor-pointer transition-colors hover:bg-muted/50")} onClick={open}>
                <td className={cn(TD, "min-w-36 font-medium")}>
                  {open ? (
                    <button
                      type="button"
                      onClick={(event) => { event.stopPropagation(); open(); }}
                      className="rounded-sm text-left outline-none hover:text-primary focus-visible:ring-2 focus-visible:ring-ring dark:hover:text-sidebar-primary"
                    >
                      {member.name}
                    </button>
                  ) : (
                    <span>{member.name}</span>
                  )}
                  {member.period !== latest ? (
                    <span className="block text-[11px] font-normal text-muted-foreground">as of {member.periodLabel}</span>
                  ) : null}
                </td>
                {team.memberLabels.map((label) => (
                  <td key={label} className={cn(TD, "text-right tabular-nums")}>{formatScore(values.get(label))}</td>
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
