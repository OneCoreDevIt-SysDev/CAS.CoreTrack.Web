import { Skeleton } from "@shared/components/ui/skeleton";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@shared/components/ui/dialog";
import { DateField } from "@features/pips/components/DateField";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { useRunDetectionForm } from "@features/trainee-attendance/hooks/useRunDetectionForm";
import { plural, shortDate } from "@features/trainee-attendance/lib/format";
import { useActiveEvrRuleSet } from "@features/trainee-attendance/queries";
import { DetectionResult } from "@features/trainee-attendance/components/dialogs/DetectionResult";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";

interface RunDetectionDialogProps {
  /** Offer the department and team pickers (evr.roster). */
  withPickers: boolean;
  onClose: () => void;
}

/**
 * Run detection (old RunDetectionDialog without the CWD rows, ruling R2). Reads the active rule set first, so the
 * default range ends on its last settled day.
 */
export function RunDetectionDialog({ withPickers, onClose }: RunDetectionDialogProps) {
  const ruleSet = useActiveEvrRuleSet();
  if (ruleSet.isPending) {
    return (
      <Dialog open onOpenChange={(next) => !next && onClose()}>
        <DialogContent className="sm:max-w-2xl" aria-busy="true">
          <DialogHeader><DialogTitle>Run detection</DialogTitle></DialogHeader>
          <Skeleton className="h-40 w-full" />
        </DialogContent>
      </Dialog>
    );
  }
  return <RunDetectionBody settlementDays={ruleSet.data?.settlementDays} withPickers={withPickers} onClose={onClose} />;
}

function RunDetectionBody({ settlementDays, withPickers, onClose }: RunDetectionDialogProps & { settlementDays: number | undefined }) {
  const run = useRunDetectionForm(settlementDays, withPickers, onClose);
  const { errors } = run.form.formState;

  return (
    <EvrDialogShell
      title="Run detection" wide
      description="Re-scores every trainee whose training window overlaps the range, and enrols new trainees from it. Safe to repeat."
      submitLabel={run.result ? "Run again" : "Run"} pendingLabel="Running…" cancelLabel={run.result ? "Close" : "Cancel"}
      isSubmitting={run.isRunning} failure={run.failure} onSubmit={run.submit} onClose={run.close}
      footerNote={run.result ? <DetectionResult run={run.result} /> : null}
    >
      <div className="grid gap-4 sm:grid-cols-2">
        <DateField label="Start date" required registration={run.form.register("rangeStart")} error={errors.rangeStart?.message} disabled={run.isRunning} />
        <DateField label="End date" required registration={run.form.register("rangeEnd")} error={errors.rangeEnd?.message} disabled={run.isRunning} />
        <p className="text-xs text-muted-foreground sm:col-span-2">
          {settlementDays === undefined
            ? "No global rule set is effective today. The run still ends on the last settled day of the rule set it applies."
            : `Attendance from the last ${plural(settlementDays, "day")} is left for HR to process; the run evaluates through ${shortDate(run.lastSettled)}.`}
        </p>
        {withPickers ? (
          <>
            <ChoiceField
              label="Department" value={run.departmentId} options={run.departments.data} clearLabel="All departments"
              loading={run.departments.isLoading} disabled={run.isRunning} onChange={run.changeDepartment}
              error={run.departments.isError ? run.departments.error.message : undefined}
            />
            <ChoiceField
              label="Team" value={run.teamId} options={run.teamOptions} clearLabel="All teams"
              loading={run.teams.isLoading} disabled={run.isRunning} onChange={run.changeTeam}
              error={run.teams.isError ? run.teams.error.message : undefined}
            />
          </>
        ) : null}
      </div>
    </EvrDialogShell>
  );
}
