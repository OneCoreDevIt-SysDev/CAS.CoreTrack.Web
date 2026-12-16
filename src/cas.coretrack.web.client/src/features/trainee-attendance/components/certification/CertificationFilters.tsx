import { IconRefresh } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { Input } from "@shared/components/ui/input";
import {
  Select, SelectContent, SelectItem, SelectTrigger, SelectValue,
} from "@shared/components/ui/select";
import { cn } from "@shared/lib/cn";
import type { DropDownDto } from "@shared/types/api.types";
import { ALL, OptionSelect } from "@features/trainee-attendance/components/tracker/TrackerFilters";
import {
  END_TYPE_OPTIONS, LEVEL_OPTIONS, type CertificationFilters as Filters,
} from "@features/trainee-attendance/lib/certificationSummary";
import { STAGE_OPTIONS } from "@features/trainee-attendance/lib/tracker";
import type { EvrDayStage, EvrEndType } from "@features/trainee-attendance/types";

interface CertificationFiltersProps {
  filters: Filters;
  departments: readonly DropDownDto[];
  teams: readonly DropDownDto[];
  onChange: (next: Partial<Filters>) => void;
  onRefresh: () => void;
  isRefreshing: boolean;
}

/** A from–to pair of date inputs, each bounded by the other. */
function DateRange({ label, from, to, onFrom, onTo }: {
  label: string; from: string; to: string; onFrom: (value: string) => void; onTo: (value: string) => void;
}) {
  return (
    <div className="flex w-full flex-wrap items-center gap-1.5 sm:w-auto sm:flex-nowrap" role="group" aria-label={`${label} range`}>
      <span aria-hidden className="w-full text-xs whitespace-nowrap text-muted-foreground sm:w-auto">{label}</span>
      <Input
        type="date" className="min-w-0 flex-1 sm:w-38 sm:flex-none" aria-label={`${label} from`} title={`${label} from`}
        value={from} max={to || undefined} onChange={(e) => onFrom(e.target.value)}
      />
      <span aria-hidden className="text-muted-foreground">–</span>
      <Input
        type="date" className="min-w-0 flex-1 sm:w-38 sm:flex-none" aria-label={`${label} to`} title={`${label} to`}
        value={to} min={from || undefined} onChange={(e) => onTo(e.target.value)}
      />
    </div>
  );
}

/**
 * The Certification Summary toolbar beside Search (old CertificationSummary.jsx): Department, Team (the Team Roster
 * team), Date hired, End type, Period end, Level, Training stage, and Refresh, which clears them all. Department and
 * team list what the loaded rows hold (ruling R27).
 */
export function CertificationFilters({ filters, departments, teams, onChange, onRefresh, isRefreshing }: CertificationFiltersProps) {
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
      <DateRange
        label="Date hired" from={filters.hiredFrom} to={filters.hiredTo}
        onFrom={(hiredFrom) => onChange({ hiredFrom })} onTo={(hiredTo) => onChange({ hiredTo })}
      />
      <DateRange
        label="Period end" from={filters.periodEndFrom} to={filters.periodEndTo}
        onFrom={(periodEndFrom) => onChange({ periodEndFrom })} onTo={(periodEndTo) => onChange({ periodEndTo })}
      />
      <Select value={filters.endType ?? ALL} onValueChange={(v) => onChange({ endType: v === ALL ? null : (v as EvrEndType) })}>
        <SelectTrigger className="w-full sm:w-40" aria-label="End type" title="End type"><SelectValue placeholder="All end types" /></SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All end types</SelectItem>
          {END_TYPE_OPTIONS.map((type) => <SelectItem key={type} value={type}>{type}</SelectItem>)}
        </SelectContent>
      </Select>
      <Select value={filters.level === null ? ALL : String(filters.level)} onValueChange={(v) => onChange({ level: v === ALL ? null : Number(v) })}>
        <SelectTrigger className="w-full sm:w-36" aria-label="Level" title="Level"><SelectValue placeholder="All levels" /></SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All levels</SelectItem>
          {LEVEL_OPTIONS.map((o) => <SelectItem key={o.value} value={String(o.value)}>{o.label}</SelectItem>)}
        </SelectContent>
      </Select>
      <Select value={filters.stage ?? ALL} onValueChange={(v) => onChange({ stage: v === ALL ? null : (v as EvrDayStage) })}>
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
