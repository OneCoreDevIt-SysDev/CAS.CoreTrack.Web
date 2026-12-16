import type { ReactNode } from "react";
import {
  Select, SelectContent, SelectItem, SelectTrigger, SelectValue,
} from "@shared/components/ui/select";
import type { DropDownDto } from "@shared/types/api.types";
import { ALL, OptionSelect } from "@features/trainee-attendance/components/tracker/TrackerFilters";
import type { EmployeeRosterFilters as Filters } from "@features/trainee-attendance/lib/teamRoster";

const UNASSIGNED = "unassigned";

interface EmployeeRosterFiltersProps {
  filters: Filters;
  departments: readonly DropDownDto[];
  teams: readonly DropDownDto[];
  leads: readonly DropDownDto[];
  onChange: (next: Partial<Filters>) => void;
  /** The refresh button, shared with the Teams tab. */
  refresh: ReactNode;
}

/**
 * The Employees tab toolbar beside Search (old TeamRoster.jsx): Department, Team (with "Unassigned"), Team lead (the
 * leads set on an assignment), and Refresh.
 */
export function EmployeeRosterFilters({ filters, departments, teams, leads, onChange, refresh }: EmployeeRosterFiltersProps) {
  const teamValue = filters.team === null ? ALL : String(filters.team);
  return (
    <>
      <OptionSelect
        label="Department" value={filters.department?.id ?? null} options={departments} allLabel="All departments"
        className="w-full sm:w-48" onChange={(department) => onChange({ department })}
      />
      <Select
        value={teamValue}
        onValueChange={(v) => onChange({ team: v === ALL ? null : v === UNASSIGNED ? "unassigned" : Number(v) })}
      >
        <SelectTrigger className="w-full sm:w-44" aria-label="Team" title="Team"><SelectValue placeholder="All teams" /></SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All teams</SelectItem>
          <SelectItem value={UNASSIGNED}>Unassigned</SelectItem>
          {teams.map((team) => <SelectItem key={team.id} value={String(team.id)}>{team.name}</SelectItem>)}
        </SelectContent>
      </Select>
      <OptionSelect
        label="Team Lead" value={filters.lead?.id ?? null} options={leads} allLabel="All team leads"
        className="w-full sm:w-48" onChange={(lead) => onChange({ lead })}
      />
      {refresh}
    </>
  );
}
