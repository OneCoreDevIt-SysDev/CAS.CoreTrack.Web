import { IconRefresh } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { cn } from "@shared/lib/cn";
import type { DropDownDto } from "@shared/types/api.types";
import { OptionSelect } from "@features/trainee-attendance/components/tracker/TrackerFilters";
import type { RosterFilters as Filters } from "@features/trainee-attendance/lib/roster";

interface RosterFiltersProps {
  filters: Filters;
  departments: readonly DropDownDto[];
  teams: readonly DropDownDto[];
  onChange: (next: Partial<Filters>) => void;
  onRefresh: () => void;
  isRefreshing: boolean;
}

/**
 * The Roster toolbar beside Search (old Roster.jsx): Department (HRIS), Team (Team Roster), and Refresh, which clears
 * both. Both lists come from the roster endpoints this page already needs evr.roster for.
 */
export function RosterFilters({ filters, departments, teams, onChange, onRefresh, isRefreshing }: RosterFiltersProps) {
  return (
    <>
      <OptionSelect
        label="Department" value={filters.department?.id ?? null} options={departments} allLabel="All departments"
        className="w-full sm:w-52" onChange={(department) => onChange({ department })}
      />
      <OptionSelect
        label="Team" value={filters.team?.id ?? null} options={teams} allLabel="All teams"
        className="w-full sm:w-44" onChange={(team) => onChange({ team })}
      />
      <Button
        type="button" variant="outline" size="icon" onClick={onRefresh} disabled={isRefreshing}
        aria-label="Clear the filters and reload" title="Clear the filters and reload"
      >
        <IconRefresh aria-hidden className={cn(isRefreshing && "animate-spin")} />
      </Button>
    </>
  );
}
