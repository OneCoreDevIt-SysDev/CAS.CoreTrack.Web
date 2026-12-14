import { useState } from "react";
import { useSingleOptionDefault } from "@shared/coretrack/hooks/useSingleOptionDefault";
import { rememberNames } from "@features/policies/lib/options";
import { usePolicyBusinessUnits, usePolicyDepartments, usePolicyEmployees } from "@features/policies/queries";

/**
 * The Team Roster employee picker of Upload ("Specific Employees") and Add Employee (ISS-010, ADR 0011): Department →
 * Business Unit (a roster team) → that team's members. Department and Business Unit only choose which list is shown;
 * the selection itself belongs to the caller and survives switching either, so people can be picked across teams.
 * The names of picks are remembered here for the chips and the skipped list.
 *
 * `enabled` false (dialog closed, another level chosen) loads nothing and lets the single-option defaults fire
 * again next time.
 */
export function useRosterEmployeePicker(enabled: boolean) {
  const departments = usePolicyDepartments(enabled);
  const [departmentId, setDepartmentId] = useState<number | null>(null);
  const [businessUnitId, setBusinessUnitId] = useState<number | null>(null);
  const businessUnits = usePolicyBusinessUnits(enabled && departmentId ? [departmentId] : []);
  const employees = usePolicyEmployees(enabled ? departmentId : null, enabled ? businessUnitId : null);
  const [names, setNames] = useState<ReadonlyMap<number, string>>(new Map());

  function changeDepartment(id: number | null) {
    setDepartmentId(id);
    setBusinessUnitId(null);
  }

  // ADR 0011 decisions 1–2: a caller who reaches exactly one department (or one roster team) has it selected already.
  useSingleOptionDefault(enabled ? departments.data : undefined, departmentId, changeDepartment);
  useSingleOptionDefault(enabled && departmentId ? businessUnits.options : undefined, businessUnitId, setBusinessUnitId);

  /** Call with every new selection: learns the names of picks from the list on screen. */
  function remember(chosen: readonly number[]) {
    setNames((known) => rememberNames(known, chosen, employees.data ?? []));
  }

  function reset() {
    setDepartmentId(null);
    setBusinessUnitId(null);
    setNames(new Map());
  }

  return {
    departments, businessUnits, employees, departmentId, businessUnitId, names,
    changeDepartment, changeBusinessUnit: setBusinessUnitId, remember, reset,
  };
}

export type RosterEmployeePicker = ReturnType<typeof useRosterEmployeePicker>;
