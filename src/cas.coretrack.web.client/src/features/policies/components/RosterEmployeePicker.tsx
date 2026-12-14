import { useId } from "react";
import { IconX } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { PickerLoadError } from "@features/policies/components/PickerLoadError";
import { PickList } from "@features/policies/components/PickList";
import type { RosterEmployeePicker as Picker } from "@features/policies/hooks/useRosterEmployeePicker";
import { selectedChips } from "@features/policies/lib/options";

interface RosterEmployeePickerProps {
  picker: Picker;
  /** The chosen employee ids, across every team visited. */
  value: readonly number[];
  onChange: (next: number[]) => void;
  disabled?: boolean;
  error?: string;
}

/**
 * Department → Business Unit → Employees from the Team Roster (ISS-010). The two selects only choose which team's
 * list is shown; ticks persist when either changes and are listed below as removable chips.
 */
export function RosterEmployeePicker({ picker, value, onChange, disabled = false, error }: RosterEmployeePickerProps) {
  const chipsId = useId();
  const { departments, businessUnits, employees, departmentId, businessUnitId } = picker;
  const chips = selectedChips(value, picker.names);

  return (
    <div className="min-w-0 space-y-3">
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="min-w-0">
          <ChoiceField
            label="Department" value={departmentId} options={departments.data} loading={departments.isLoading}
            onChange={picker.changeDepartment} disabled={disabled}
          />
          {departments.isError ? <PickerLoadError what="the departments" onRetry={() => void departments.refetch()} /> : null}
        </div>
        <div className="min-w-0">
          <ChoiceField
            label="Business Unit" value={businessUnitId} options={businessUnits.options} loading={businessUnits.isLoading}
            onChange={picker.changeBusinessUnit} disabled={disabled || !departmentId}
          />
          {businessUnits.isError ? <PickerLoadError what="the business units" onRetry={businessUnits.retry} /> : null}
        </div>
      </div>
      <PickList
        label="Select Employees"
        options={employees.data ?? []}
        isLoading={employees.isLoading}
        loadFailed={employees.isError}
        onRetry={() => void employees.refetch()}
        value={value}
        onChange={onChange}
        disabled={disabled}
        error={error}
        emptyMessage={businessUnitId ? "No employees on this business unit." : "Select a department and business unit first."}
      />
      {chips.length > 0 ? (
        <div className="space-y-1.5">
          <p id={chipsId} className="text-xs font-medium text-muted-foreground">Selected employees ({chips.length})</p>
          <ul aria-labelledby={chipsId} className="flex flex-wrap gap-1.5">
            {chips.map((chip) => (
              <li key={chip.id} className="inline-flex h-8 max-w-full items-center gap-0.5 rounded-full border border-border bg-muted pl-3 pr-0.5 text-sm">
                <span className="min-w-0 truncate" title={chip.name}>{chip.name}</span>
                <Button
                  type="button" variant="ghost" size="icon-sm" className="rounded-full" disabled={disabled}
                  aria-label={`Remove ${chip.name}`} onClick={() => onChange(value.filter((id) => id !== chip.id))}
                >
                  <IconX aria-hidden />
                </Button>
              </li>
            ))}
          </ul>
        </div>
      ) : null}
    </div>
  );
}
