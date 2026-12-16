import { IconRefresh, IconSignature, IconBan } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import {
  Select, SelectContent, SelectItem, SelectTrigger, SelectValue,
} from "@shared/components/ui/select";
import { SummaryTiles } from "@shared/coretrack/components/SummaryTiles";
import { cn } from "@shared/lib/cn";
import { FloatingBulkBar } from "@features/trainee-attendance/components/reports/BulkBar";
import type { TeamSelection } from "@features/trainee-attendance/hooks/useTeamSelection";
import { REPORT_STATUS_OPTIONS, type ReportStatusChoice } from "@features/trainee-attendance/lib/reportFilters";
import { TEAM_VIEWS, type TeamView } from "@features/trainee-attendance/lib/teamReports";
import type { EvrTeamReportDto } from "@features/trainee-attendance/types";

/** The toolbar beside Search: Status (cancelled EVRs hidden by default, ruling R11) and Refresh, which clears both. */
export function TeamFilters({ status, onStatus, onRefresh, isRefreshing }: {
  status: ReportStatusChoice; onStatus: (status: ReportStatusChoice) => void; onRefresh: () => void; isRefreshing: boolean;
}) {
  return (
    <>
      <Select value={status} onValueChange={(next) => onStatus(next as ReportStatusChoice)}>
        <SelectTrigger className="w-full sm:w-44" aria-label="Status" title="Status"><SelectValue /></SelectTrigger>
        <SelectContent>
          {REPORT_STATUS_OPTIONS.map((o) => <SelectItem key={o.value} value={o.value}>{o.label}</SelectItem>)}
        </SelectContent>
      </Select>
      <Button
        type="button" variant="outline" size="icon" onClick={onRefresh} disabled={isRefreshing}
        aria-label="Clear the filters and reload" title="Clear the filters and reload"
      >
        <IconRefresh aria-hidden className={cn(isRefreshing && "animate-spin")} />
      </Button>
    </>
  );
}

/**
 * The quick-view tiles (old TeamViolationReports.jsx "Summary tiles double as quick filters"): each counts the loaded
 * rows it matches, and selecting one filters the table. A viewer who cannot sign has no "Awaiting my signature" tile.
 */
export function TeamTiles({ rows, view, onView, canSign, isLoading }: {
  rows: readonly EvrTeamReportDto[]; view: TeamView; onView: (view: TeamView) => void; canSign: boolean; isLoading: boolean;
}) {
  const views = TEAM_VIEWS.filter((v) => canSign || v.key !== "toSign");
  return (
    <SummaryTiles
      label="Filter by stage" isLoading={isLoading} placeholderCount={views.length} className="sm:grid-cols-3 lg:grid-cols-5"
      tiles={views.map((v) => ({
        key: v.key, label: v.label, value: String(rows.filter(v.match).length),
        tone: v.key === "toSign" ? "warning" : "default", selected: view === v.key, onSelect: () => onView(v.key),
      }))}
    />
  );
}

/** The floating bulk bar: "Sign as head (n)" and "Cancel (n)", each counting the selected EVRs it applies to. */
export function TeamBulkBar({ selection, onSign, onCancel }: { selection: TeamSelection; onSign: () => void; onCancel: () => void }) {
  if (!selection.selecting || selection.selected.length === 0) return null;
  const sign = selection.signable.length;
  const cancel = selection.cancellable.length;
  return (
    <FloatingBulkBar count={selection.selected.length} onClear={selection.clear} onDone={() => selection.setSelecting(false)}>
      <Button size="sm" onClick={onSign} disabled={sign === 0} title={sign === 0 ? "Only EVRs waiting for your signature can be signed." : undefined}>
        <IconSignature aria-hidden />Sign as head ({sign})
      </Button>
      <Button
        size="sm" variant="destructive" onClick={onCancel} disabled={cancel === 0}
        title={cancel === 0 ? "Only issued EVRs can be cancelled here." : undefined}
      >
        <IconBan aria-hidden />Cancel ({cancel})
      </Button>
    </FloatingBulkBar>
  );
}
