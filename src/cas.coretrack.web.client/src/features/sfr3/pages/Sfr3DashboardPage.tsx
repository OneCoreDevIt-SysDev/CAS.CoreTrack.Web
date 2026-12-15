import { Tabs, TabsContent } from "@shared/components/ui/tabs";
import { AnalyticsFallback } from "@features/sfr3/components/AnalyticsFallback";
import { PeriodFilter } from "@features/sfr3/components/PeriodFilter";
import { Sfr3Header } from "@features/sfr3/components/Sfr3Header";
import { Sfr3TabBar } from "@features/sfr3/components/Sfr3TabBar";
import { EmployeeDetailDialog } from "@features/sfr3/components/dialogs/EmployeeDetailDialog";
import { TeamDetailDialog } from "@features/sfr3/components/dialogs/TeamDetailDialog";
import { AnalyticTabPanel, DataTabPanel } from "@features/sfr3/components/tabs/Sfr3TabPanel";
import { useSfr3DashboardPage } from "@features/sfr3/hooks/useSfr3DashboardPage";
import { ANALYTIC_TAB_KEYS, DATA_TAB_KEYS } from "@features/sfr3/lib/tabs";

/**
 * SFR3 Analytic Dashboard (Plan 08; prototype §2): the reporting period in the header, then the analytic tabs and the
 * two data tabs. Guarded by `sfr3.view`; the server also refuses anyone outside Admin, OM and BPM (BR-SFR3-001).
 */
export default function Sfr3DashboardPage() {
  const page = useSfr3DashboardPage();
  const { dashboard, shown } = page;

  return (
    <div className="min-w-0">
      <Sfr3Header
        summary={shown?.summary}
        controls={
          // The data tabs page through raw rows with their own filters; a period picker above them would look like it
          // filters them (old AnalyticDashboard.jsx:182-183). After a failed request `shown` is the last answer that
          // worked, so the period can still be changed.
          !page.dataTab && shown?.period ? (
            <PeriodFilter
              grain={page.grain}
              onGrainChange={page.changeGrain}
              periods={shown.periods}
              period={shown.period}
              onPeriodChange={page.changePeriod}
              coverage={shown.coverage}
              disabled={page.isUpdating}
            />
          ) : null
        }
      />

      <Tabs value={page.tab} onValueChange={page.changeTab}>
        <Sfr3TabBar value={page.tab} />
        {ANALYTIC_TAB_KEYS.map((key) => (
          <TabsContent key={key} value={key} className="min-w-0 pt-3">
            {page.state === "ready" && dashboard ? (
              <AnalyticTabPanel
                tab={key}
                context={{ dashboard, openTeam: page.openTeam, openEmployee: page.openEmployee }}
              />
            ) : page.state !== "ready" ? (
              <AnalyticsFallback state={page.state} error={page.query.error} onRetry={() => void page.query.refetch()} back={page.back} />
            ) : null}
          </TabsContent>
        ))}
        {DATA_TAB_KEYS.map((key) => (
          <TabsContent key={key} value={key} className="min-w-0 pt-3">
            <DataTabPanel tab={key} />
          </TabsContent>
        ))}
      </Tabs>

      <TeamDetailDialog team={page.team} dashboard={dashboard} onClose={page.closeTeam} />
      <EmployeeDetailDialog employeeKey={page.employee} dashboard={dashboard} onClose={page.closeEmployee} />
    </div>
  );
}
