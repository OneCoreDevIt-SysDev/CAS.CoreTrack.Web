import { IconInfoCircle, IconListNumbers, IconPlus } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { Skeleton } from "@shared/components/ui/skeleton";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { LoadError } from "@features/scorecards/components/LoadError";
import { RuleSetCard } from "@features/trainee-attendance/components/rules/RuleSetCard";
import type { RuleSettingsPage } from "@features/trainee-attendance/hooks/useRuleSettingsPage";
import { shortDate } from "@features/trainee-attendance/lib/format";

/** "No rule set yet" (ruling R23): detection refuses to run until the first version exists. */
function NoRuleSet({ page }: { page: RuleSettingsPage }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed px-6 py-12 text-center">
      <IconListNumbers aria-hidden className="size-8 text-muted-foreground" />
      <h2 className="text-base font-semibold">No rule set yet</h2>
      <p className="max-w-md text-sm text-muted-foreground">
        Detection needs a rule set before it can run. {page.canCreate ? "Create the first version to set the levels, bounds and sanctions." : "An administrator creates the first version."}
      </p>
      {page.canCreate ? <Button onClick={page.openNew}><IconPlus aria-hidden />New rule set version</Button> : null}
    </div>
  );
}

/** What is in effect today, said plainly: the version, or that none is (and the next one, if scheduled). */
function InEffect({ page }: { page: RuleSettingsPage }) {
  const { activeSet, upcoming, activeError } = page;
  const text = activeError ? `What is in effect today could not be loaded. ${apiErrorMessage(activeError, "")}`
    : activeSet ? `Version ${activeSet.version} is in effect today (since ${shortDate(activeSet.effectiveDate)}). Each trainee keeps the version in effect on their start date.`
    : `No rule set is in effect today.${upcoming ? ` Version ${upcoming.version} takes effect on ${shortDate(upcoming.effectiveDate)}.` : ""}`;
  return (
    <p role="status" className="flex items-start gap-2 rounded-lg border border-border bg-muted px-4 py-3 text-sm">
      <IconInfoCircle aria-hidden className="mt-0.5 size-4 shrink-0 text-muted-foreground" />
      {text}
    </p>
  );
}

/** The versions, newest first, the one in effect today marked; or the loading, error and empty states. */
export function RuleSettingsContent({ page }: { page: RuleSettingsPage }) {
  if (page.isLoading) {
    return (
      <div className="space-y-4" aria-busy="true" aria-label="Loading the rule sets">
        <Skeleton className="h-12 w-full rounded-lg" />
        <Skeleton className="h-64 w-full rounded-xl" />
      </div>
    );
  }
  if (page.sets.isError) return <LoadError error={page.sets.error} what="the rule sets" onRetry={() => void page.sets.refetch()} />;
  if (page.versions.length === 0) return <NoRuleSet page={page} />;

  return (
    <div className="space-y-4">
      <InEffect page={page} />
      {page.versions.map((set) => (
        <RuleSetCard key={set.ruleSetId} set={set} inEffect={set.ruleSetId === page.activeSet?.ruleSetId} today={page.today} />
      ))}
    </div>
  );
}
