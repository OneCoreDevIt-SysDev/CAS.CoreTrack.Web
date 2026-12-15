import { Fragment } from "react";
import { TabsList, TabsTrigger } from "@shared/components/ui/tabs";
import { ANALYTIC_TAB_KEYS, DATA_TAB_KEYS, SFR3_TAB_LABELS } from "@features/sfr3/lib/tabs";

/**
 * Overview, Teams, Employees, Trends, Deep Dives, Guide | Performance Metrics, Scorecard Aggregate (prototype §2): a
 * divider separates the analytic tabs from the two data tabs. Scrolls sideways when it does not fit.
 */
export function Sfr3TabBar() {
  const groups = [ANALYTIC_TAB_KEYS, DATA_TAB_KEYS];
  return (
    <div className="max-w-full overflow-x-auto pb-1">
      <TabsList variant="line" className="w-max">
        {groups.map((keys, index) => (
          <Fragment key={keys[0]}>
            {index > 0 ? <span aria-hidden className="mx-1 h-4 w-px shrink-0 bg-border" /> : null}
            {keys.map((key) => <TabsTrigger key={key} value={key} className="px-2.5">{SFR3_TAB_LABELS[key]}</TabsTrigger>)}
          </Fragment>
        ))}
      </TabsList>
    </div>
  );
}
