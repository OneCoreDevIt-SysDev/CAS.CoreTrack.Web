import { IconRefresh } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { Input } from "@shared/components/ui/input";
import {
  Select, SelectContent, SelectItem, SelectTrigger, SelectValue,
} from "@shared/components/ui/select";
import { cn } from "@shared/lib/cn";
import type { DropDownDto } from "@shared/types/api.types";
import { STAGE_OPTIONS, STATUS_OPTIONS, type TrackerFilters as Filters } from "@features/trainee-attendance/lib/tracker";
import type { EvrDayStage, EvrTrackerStatus } from "@features/trainee-attendance/types";

/** Radix Select cannot hold "", so "no filter" is this sentinel (as ScorecardFilters). */
export const ALL = "__all";

interface TrackerFiltersProps {
  filters: Filters;
  departments: readonly DropDownDto[];
  teams: readonly DropDownDto[];
  onChange: (next: Partial<Filters>) => void;
  onRefresh: () => void;
  isRefreshing: boolean;
}

export function OptionSelect({ label, value, options, onChange, allLabel, className }: {
  label: string; value: number | null; options: readonly DropDownDto[]; onChange: (option: DropDownDto | null) => void;
  allLabel: string; className: string;
}) {
  return (
    <Select
      value={value ? String(value) : ALL}
      onValueChange={(next) => onChange(next === ALL ? null : options.find((o) => String(o.id) === next) ?? null)}
    >
      <SelectTrigger className={className} aria-label={label} title={label}><SelectValue placeholder={allLabel} /></SelectTrigger>
      <SelectContent>
        <SelectItem value={ALL}>{allLabel}</SelectItem>
        {options.map((o) => <SelectItem key={o.id} value={String(o.id)}>{o.name}</SelectItem>)}
      </SelectContent>
    </Select>
  );
}

/**
 * The Tracker toolbar beside Search (old TraineeTracker.jsx): Department, Team (the Team Roster team), the start-date
 * range, Status (Active by default; Excluded reads Removed), Training stage, and Refresh, which clears them all.
 * Department and team list what the loaded rows hold (lib/tracker.ts, ruling R27).
 */
export function TrackerFilters({ filters, departments, teams, onChange, onRefresh, isRefreshing }: TrackerFiltersProps) {
  return (
    <>
      <OptionSelect
        label="Department" value={filters.department?.id ?? null} options={departments} allLabel="All departments"
        className="w-full sm:w-48" onChange={(department) => onChange({ department })}
      />
      <OptionSelect
        label="Team" value={filters.team?.id ?? null} options={teams} allLabel="All teams"
        className="w-full sm:w-44" onChange={(team) => onChange({ team })}
      />
      <div className="flex w-full items-center gap-1.5 sm:w-auto" role="group" aria-label="Start date range">
        <Input
          type="date" className="w-full sm:w-38" aria-label="Start date from" title="Start date from"
          value={filters.startFrom} max={filters.startTo || undefined} onChange={(e) => onChange({ startFrom: e.target.value })}
        />
        <span aria-hidden className="text-muted-foreground">–</span>
        <Input
          type="date" className="w-full sm:w-38" aria-label="Start date to" title="Start date to"
          value={filters.startTo} min={filters.startFrom || undefined} onChange={(e) => onChange({ startTo: e.target.value })}
        />
      </div>
      <Select value={filters.status} onValueChange={(status) => onChange({ status: status as EvrTrackerStatus })}>
        <SelectTrigger className="w-full sm:w-36" aria-label="Status" title="Status"><SelectValue /></SelectTrigger>
        <SelectContent>
          {STATUS_OPTIONS.map((o) => <SelectItem key={o.value} value={o.value}>{o.label}</SelectItem>)}
        </SelectContent>
      </Select>
      <Select value={filters.stage ?? ALL} onValueChange={(stage) => onChange({ stage: stage === ALL ? null : (stage as EvrDayStage) })}>
        <SelectTrigger className="w-full sm:w-52" aria-label="Training stage" title="Training stage"><SelectValue placeholder="All stages" /></SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All stages</SelectItem>
          {STAGE_OPTIONS.map((o) => <SelectItem key={o.value} value={o.value}>{o.label}</SelectItem>)}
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
