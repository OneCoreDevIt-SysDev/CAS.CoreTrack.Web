import { Controller } from "react-hook-form";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { useLinkSfr3Form } from "@features/sfr3/hooks/useLinkSfr3Form";
import { SFR3_DATA_KINDS } from "@features/sfr3/lib/dataTabs";
import { distinctNames, unmatchedFacts } from "@features/sfr3/lib/imports";
import type { Sfr3UnmatchedRowDto } from "@features/sfr3/types";

interface LinkDialogProps {
  row: Sfr3UnmatchedRowDto | null;
  /** Back to the unmatched names, after a link or on Cancel. */
  onDone: () => void;
}

/** Link an unmatched name to an employee (BR-SFR3-004): that row only, never the Team Roster (ruling R11). */
export function LinkDialog({ row, onDone }: LinkDialogProps) {
  return row ? <LinkBody row={row} onDone={onDone} /> : null;
}

/** The Dialog lives inside the body so every dismissal goes through close(), which waits for a running link. */
function LinkBody({ row, onDone }: { row: Sfr3UnmatchedRowDto; onDone: () => void }) {
  const link = useLinkSfr3Form(row, onDone);
  const ready = link.departmentId !== null && link.departmentId > 0 && link.businessUnitId !== null && link.businessUnitId > 0;

  return (
    <Dialog open onOpenChange={(next) => !next && link.close()}>
      <DialogContent className="max-h-[92dvh] overflow-y-auto sm:max-w-lg" showCloseButton={!link.isSubmitting}>
        <form noValidate onSubmit={(event) => void link.submit(event)} aria-label={`Link ${row.systemName}`} className="min-w-0 space-y-4">
          <DialogHeader>
            <DialogTitle className="break-words">Link {row.systemName}</DialogTitle>
            <DialogDescription>
              {SFR3_DATA_KINDS[row.type === "aggregates" ? "aggregates" : "metrics"].label} row: {unmatchedFacts(row)}.
              Choose the employee this row belongs to. Only this row changes.
            </DialogDescription>
          </DialogHeader>

          <div className="grid gap-4 sm:grid-cols-2">
            <ChoiceField
              label="Department" required value={link.departmentId} options={link.departments.data}
              loading={link.departments.isLoading} disabled={link.isSubmitting} onChange={link.changeDepartment}
              error={link.departments.isError ? link.departments.error.message : undefined}
            />
            <ChoiceField
              label="Business Unit" required value={link.businessUnitId} options={link.businessUnits.data}
              loading={link.businessUnits.isFetching} disabled={link.isSubmitting || !(link.departmentId && link.departmentId > 0)}
              onChange={link.changeBusinessUnit}
            />
          </div>
          <Controller
            control={link.form.control}
            name="employeeId"
            render={({ field, fieldState }) => (
              <div className="space-y-1">
                <ChoiceField
                  label="Employee" required value={field.value} options={distinctNames(link.employees.data)}
                  loading={link.employees.isFetching} error={fieldState.error?.message}
                  disabled={link.isSubmitting || !ready} onChange={(id) => field.onChange(id ?? 0)}
                />
                <p className="text-xs text-muted-foreground">Active Team Roster members of the team. You are not listed: someone else links a row to you.</p>
              </div>
            )}
          />

          {link.failure ? <p role="alert" className="rounded-md border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive">{link.failure}</p> : null}

          <DialogFooter>
            <Button type="button" variant="outline" onClick={link.close} disabled={link.isSubmitting}>Cancel</Button>
            <Button type="submit" disabled={link.isSubmitting}>{link.isSubmitting ? "Linking…" : "Link"}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
