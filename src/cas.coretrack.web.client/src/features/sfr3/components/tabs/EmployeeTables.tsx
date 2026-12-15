import type { ReactNode } from "react";
import { cn } from "@shared/lib/cn";
import { BAND_TEXT_CLASSES } from "@features/sfr3/lib/bands";
import { WATCHLIST_RED_STREAK } from "@features/sfr3/lib/employees";
import { DeltaBadge } from "@features/sfr3/components/charts/DeltaBadge";
import { HealthPill } from "@features/sfr3/components/charts/HealthPill";
import { TeamTag } from "@features/sfr3/components/TeamTag";
import type { Sfr3EmployeeRankDto, Sfr3WatchlistEntryDto } from "@features/sfr3/types";

/**
 * Every Employees table opens as the same five-row window with a pinned header (old EmployeesTab.jsx:41-53), so the
 * side-by-side panels line up and the sliver of a sixth row says the list goes on.
 */
function WindowTable({ head, children }: { head: ReactNode; children: ReactNode }) {
  return (
    <div className="max-h-72 overflow-auto">
      <table className="w-full caption-bottom text-sm">
        <thead className="[&_th]:sticky [&_th]:top-0 [&_th]:z-10 [&_th]:border-b [&_th]:bg-card">
          <tr>{head}</tr>
        </thead>
        <tbody className="[&_tr:last-child]:border-0">{children}</tbody>
      </table>
    </div>
  );
}

const TH = "h-9 px-2 text-left align-middle text-xs font-medium whitespace-nowrap text-muted-foreground";
const TD = "px-2 py-2 align-middle";

/** A row that opens the employee dialog: the name is the keyboard target; the whole row answers a click. */
function PersonRow({ person, onOpen, children, lead, extra }: {
  person: Sfr3EmployeeRankDto; onOpen: (key: string) => void; children: ReactNode; lead?: ReactNode; extra?: ReactNode;
}) {
  return (
    <tr className="cursor-pointer border-b transition-colors hover:bg-muted/50" onClick={() => onOpen(person.key)}>
      {lead}
      {/* A floor under the name (and the watchlist triggers): on a phone the table scrolls sideways instead. */}
      <td className={cn(TD, "min-w-36 font-medium")}>
        <button
          type="button"
          onClick={(event) => { event.stopPropagation(); onOpen(person.key); }}
          className="rounded-sm text-left outline-none hover:text-primary focus-visible:ring-2 focus-visible:ring-ring dark:hover:text-sidebar-primary"
        >
          {person.name}
        </button>
        {extra}
      </td>
      <td className={TD}><TeamTag team={person.team} /></td>
      {children}
    </tr>
  );
}

function Empty({ text }: { text: string }) {
  return <p className="text-sm text-muted-foreground">{text}</p>;
}

/** BR-SFR3-003: the server's watchlist with EVERY trigger that fired (ruling R10), score, delta and Red streak. */
export function WatchlistTable({ rows, deltaLabel, noun, onOpen }: {
  rows: readonly Sfr3WatchlistEntryDto[]; deltaLabel: string; noun: string; onOpen: (key: string) => void;
}) {
  if (rows.length === 0) return <Empty text={`No one flagged this ${noun}.`} />;
  return (
    <WindowTable
      head={<>
        <th className={TH}>Employee</th><th className={TH}>Team</th>
        <th className={cn(TH, "text-right")}>Score</th><th className={cn(TH, "text-right")}>{deltaLabel}</th>
        <th className={cn(TH, "text-right")}>Red streak</th>
      </>}
    >
      {rows.map((row) => (
        <PersonRow
          key={row.key}
          person={row}
          onOpen={onOpen}
          extra={
            <span className="mt-0.5 block text-[11px] leading-snug font-normal text-destructive">
              <span className="sr-only">Flagged: </span>{row.triggers.map((t) => t.label).join(" · ")}
            </span>
          }
        >
          <td className={cn(TD, "text-right")}><HealthPill score={row.score} band={row.band} /></td>
          <td className={cn(TD, "text-right")}><DeltaBadge delta={row.delta} /></td>
          <td className={cn(TD, "text-right font-semibold tabular-nums", row.consecutiveRed >= WATCHLIST_RED_STREAK ? BAND_TEXT_CLASSES.red : "text-muted-foreground")}>
            {row.consecutiveRed > 0 ? row.consecutiveRed : "–"}
          </td>
        </PersonRow>
      ))}
    </WindowTable>
  );
}

/** The top performers: rank, name, team, score. */
export function TopPerformerTable({ rows, onOpen }: { rows: readonly Sfr3EmployeeRankDto[]; onOpen: (key: string) => void }) {
  if (rows.length === 0) return <Empty text="No employees to show." />;
  return (
    <WindowTable head={<><th className={cn(TH, "w-8 text-right")}>#</th><th className={TH}>Employee</th><th className={TH}>Team</th><th className={cn(TH, "text-right")}>Score</th></>}>
      {rows.map((row, index) => (
        <PersonRow key={row.key} person={row} onOpen={onOpen} lead={<td className={cn(TD, "text-right text-muted-foreground tabular-nums")}>{index + 1}</td>}>
          <td className={cn(TD, "text-right")}><HealthPill score={row.score} band={row.band} /></td>
        </PersonRow>
      ))}
    </WindowTable>
  );
}

/** Most improved / steepest declines: name, team, delta. `emptyText` says why there is nobody, as the sibling tables do. */
export function MoverTable({ rows, deltaLabel, emptyText, onOpen }: {
  rows: readonly Sfr3EmployeeRankDto[]; deltaLabel: string; emptyText: string; onOpen: (key: string) => void;
}) {
  if (rows.length === 0) return <Empty text={emptyText} />;
  return (
    <WindowTable head={<><th className={TH}>Employee</th><th className={TH}>Team</th><th className={cn(TH, "text-right")}>{deltaLabel}</th></>}>
      {rows.map((row) => (
        <PersonRow key={row.key} person={row} onOpen={onOpen}>
          <td className={cn(TD, "text-right")}><DeltaBadge delta={row.delta} /></td>
        </PersonRow>
      ))}
    </WindowTable>
  );
}
