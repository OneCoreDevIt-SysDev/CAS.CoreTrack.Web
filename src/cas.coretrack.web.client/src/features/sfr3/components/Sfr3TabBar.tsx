import { Fragment } from "react";
import { IconChevronLeft, IconChevronRight } from "@tabler/icons-react";
import { TabsList, TabsTrigger } from "@shared/components/ui/tabs";
import { cn } from "@shared/lib/cn";
import { useScrollEdges } from "@features/sfr3/hooks/useScrollEdges";
import { ANALYTIC_TAB_KEYS, DATA_TAB_KEYS, SFR3_TAB_LABELS, type Sfr3Tab } from "@features/sfr3/lib/tabs";

/**
 * Overview, Teams, Employees, Trends, Deep Dives, Guide | Performance Metrics, Scorecard Aggregate (prototype §2): a
 * divider separates the analytic tabs from the two data tabs. When the bar is wider than the page (tablets, phones) it
 * scrolls sideways: the clipped edge fades and shows a chevron button that scrolls it, and the selected tab is kept in
 * view (a `?tab=` link to a data tab opens with that tab showing). Keyboard users move with the arrow keys as usual.
 */
export function Sfr3TabBar({ value }: { value: Sfr3Tab }) {
  const groups = [ANALYTIC_TAB_KEYS, DATA_TAB_KEYS];
  const { attach, update, scroll, left, right } = useScrollEdges<HTMLDivElement>(value);

  return (
    <div className="relative min-w-0">
      <div ref={attach} onScroll={update} className="max-w-full overflow-x-auto pb-1">
        <TabsList variant="line" className="w-max">
          {groups.map((keys, index) => (
            <Fragment key={keys[0]}>
              {index > 0 ? <span aria-hidden className="mx-1 h-4 w-px shrink-0 bg-border" /> : null}
              {keys.map((key) => (
                <TabsTrigger key={key} value={key} data-tab={key} className="px-2.5">{SFR3_TAB_LABELS[key]}</TabsTrigger>
              ))}
            </Fragment>
          ))}
        </TabsList>
      </div>
      <EdgeButton side="left" shown={left} onClick={() => scroll(-1)} />
      <EdgeButton side="right" shown={right} onClick={() => scroll(1)} />
    </div>
  );
}

/**
 * A fade over the clipped edge with a chevron that scrolls the bar; mouse and touch only (the tabs take the keys). The
 * fade ends in the page panel's colour (DashboardLayout's Card: bg-card, neutral-800 in dark).
 */
function EdgeButton({ side, shown, onClick }: { side: "left" | "right"; shown: boolean; onClick: () => void }) {
  if (!shown) return null;
  const Icon = side === "left" ? IconChevronLeft : IconChevronRight;
  return (
    <div
      className={cn(
        "pointer-events-none absolute top-0 bottom-1 flex w-14 items-center",
        side === "left"
          ? "left-0 justify-start bg-linear-to-r from-card from-45% to-transparent dark:from-neutral-800"
          : "right-0 justify-end bg-linear-to-l from-card from-45% to-transparent dark:from-neutral-800",
      )}
    >
      <button
        type="button"
        tabIndex={-1}
        aria-label={side === "left" ? "Scroll tabs left" : "Scroll tabs right"}
        onClick={onClick}
        className="pointer-events-auto flex size-7 items-center justify-center rounded-full border bg-background text-muted-foreground shadow-sm hover:text-foreground"
      >
        <Icon aria-hidden className="size-4" />
      </button>
    </div>
  );
}
