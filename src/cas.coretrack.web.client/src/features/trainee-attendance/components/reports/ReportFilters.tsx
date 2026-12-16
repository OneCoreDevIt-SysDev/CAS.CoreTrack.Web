import { IconRefresh } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { Input } from "@shared/components/ui/input";
import {
  Select, SelectContent, SelectItem, SelectTrigger, SelectValue,
} from "@shared/components/ui/select";
import { PILL_CLASS, SELECTED_CLASS } from "@shared/coretrack/lib/pill";
import { cn } from "@shared/lib/cn";
import {
  REPORT_LEVEL_OPTIONS, REPORT_STATUS_OPTIONS, SIGNING_STATE_OPTIONS, type ReportFilters as Filters, type ReportStatusChoice,
} from "@features/trainee-attendance/lib/reportFilters";
import type { EvrSigningState } from "@features/trainee-attendance/types";

/** Radix Select cannot hold "", so "no filter" is this sentinel (as TrackerFilters). */
const ALL = "__all";

interface ReportFiltersProps {
  filters: Filters;
  options: { sanctions: readonly string[]; departments: readonly string[]; teams: readonly string[] };
  onChange: (next: Partial<Filters>) => void;
  onRefresh: () => void;
  isRefreshing: boolean;
}

function TextSelect({ label, value, options, allLabel, className, onChange }: {
  label: string; value: string | null; options: readonly { value: string; label: string }[]; allLabel: string;
  className: string; onChange: (value: string | null) => void;
}) {
  return (
    <Select value={value ?? ALL} onValueChange={(next) => onChange(next === ALL ? null : next)}>
      <SelectTrigger className={className} aria-label={label} title={label}><SelectValue placeholder={allLabel} /></SelectTrigger>
      <SelectContent>
        <SelectItem value={ALL}>{allLabel}</SelectItem>
        {options.map((o) => <SelectItem key={o.value} value={o.value}>{o.label}</SelectItem>)}
      </SelectContent>
    </Select>
  );
}

const asOptions = (values: readonly string[]) => values.map((value) => ({ value, label: value }));

/**
 * The Violation Reports toolbar beside Search (old ViolationReports.jsx, Training policy only): Status (cancelled
 * EVRs hidden by default, ruling R11), Level, Sanction, Department, Team, Signing, the created range, "Needs review
 * only", and Refresh, which clears them all. Sanction, department and team list what the loaded EVRs hold (R27).
 */
export function ReportFilters({ filters, options, onChange, onRefresh, isRefreshing }: ReportFiltersProps) {
  return (
    <>
      <Select value={filters.status} onValueChange={(status) => onChange({ status: status as ReportStatusChoice })}>
        <SelectTrigger className="w-full sm:w-44" aria-label="Status" title="Status"><SelectValue /></SelectTrigger>
        <SelectContent>
          {REPORT_STATUS_OPTIONS.map((o) => <SelectItem key={o.value} value={o.value}>{o.label}</SelectItem>)}
        </SelectContent>
      </Select>
      <TextSelect
        label="Level" value={filters.level ? String(filters.level) : null} allLabel="All levels" className="w-full sm:w-32"
        options={REPORT_LEVEL_OPTIONS.map((l) => ({ value: String(l), label: `Level ${l}` }))}
        onChange={(level) => onChange({ level: level ? Number(level) : null })}
      />
      <TextSelect
        label="Sanction" value={filters.sanction} allLabel="All sanctions" className="w-full sm:w-48"
        options={asOptions(options.sanctions)} onChange={(sanction) => onChange({ sanction })}
      />
      <TextSelect
        label="Department" value={filters.department} allLabel="All departments" className="w-full sm:w-48"
        options={asOptions(options.departments)} onChange={(department) => onChange({ department })}
      />
      <TextSelect
        label="Team" value={filters.team} allLabel="All teams" className="w-full sm:w-40"
        options={asOptions(options.teams)} onChange={(team) => onChange({ team })}
      />
      <TextSelect
        label="Signing" value={filters.signingState} allLabel="All signing states" className="w-full sm:w-44"
        options={asOptions(SIGNING_STATE_OPTIONS)} onChange={(state) => onChange({ signingState: state as EvrSigningState | null })}
      />
      <div className="flex w-full items-center gap-1.5 sm:w-auto" role="group" aria-label="Created date range">
        <Input
          type="date" className="w-full sm:w-38" aria-label="Created from" title="Created from"
          value={filters.from} max={filters.to || undefined} onChange={(e) => onChange({ from: e.target.value })}
        />
        <span aria-hidden className="text-muted-foreground">–</span>
        <Input
          type="date" className="w-full sm:w-38" aria-label="Created to" title="Created to"
          value={filters.to} min={filters.from || undefined} onChange={(e) => onChange({ to: e.target.value })}
        />
      </div>
      <button
        type="button" className={cn(PILL_CLASS, SELECTED_CLASS)} aria-pressed={filters.needsReview}
        data-selected={filters.needsReview || undefined} onClick={() => onChange({ needsReview: !filters.needsReview })}
      >
        Needs review only
      </button>
      <Button
        type="button" variant="outline" size="icon" onClick={onRefresh} disabled={isRefreshing}
        aria-label="Clear the filters and reload" title="Clear the filters and reload"
      >
        <IconRefresh aria-hidden className={cn(isRefreshing && "animate-spin")} />
      </Button>
    </>
  );
}
