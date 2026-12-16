import { useState } from "react";
import { useEvrAccess } from "@features/trainee-attendance/hooks/useEvrAccess";
import { manilaToday } from "@features/trainee-attendance/lib/dates";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { baseRuleSet } from "@features/trainee-attendance/lib/ruleSettings";
import { useActiveEvrRuleSet, useEvrRuleSets } from "@features/trainee-attendance/queries";

/**
 * State and data behind Rule Settings (old RuleSettings.jsx): every version (GET api/evr/rule-sets) and the global one
 * in effect today (GET api/evr/rule-sets/active). No rule set yet is an empty state, not an error (ruling R23): the
 * list is empty and /active answers 404, which here means "nothing in effect today". New version needs evr.settings
 * and a writable view.
 */
export function useRuleSettingsPage() {
  const { can } = useEvrAccess();
  const sets = useEvrRuleSets();
  const active = useActiveEvrRuleSet();
  const [creating, setCreating] = useState(false);

  const versions = sets.data ?? [];
  const activeSet = active.data ?? null;
  /** A 404 is "none in effect today"; any other failure is worth saying. */
  const activeError = active.isError && active.error.status !== 404 ? active.error : null;
  const today = manilaToday();
  const upcoming = [...versions].filter((v) => v.effectiveDate > today && v.departmentIds.length === 0)
    .sort((a, b) => a.effectiveDate.localeCompare(b.effectiveDate))[0] ?? null;

  return {
    sets, versions, activeSet, activeError, upcoming, today,
    isLoading: sets.isLoading || active.isLoading,
    canCreate: can(EVR_PERMISSIONS.settings),
    creating,
    base: baseRuleSet(versions, activeSet),
    openNew: () => setCreating(true),
    closeNew: () => setCreating(false),
  };
}

export type RuleSettingsPage = ReturnType<typeof useRuleSettingsPage>;
