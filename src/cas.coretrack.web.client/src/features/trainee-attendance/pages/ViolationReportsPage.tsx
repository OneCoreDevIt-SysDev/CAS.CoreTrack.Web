import { DataTable } from "@shared/components/common/DataTable";
import { PageHeader } from "@shared/components/common/PageHeader";
import { LoadError } from "@features/scorecards/components/LoadError";
import { ReportDialogs } from "@features/trainee-attendance/components/dialogs/ReportDialogs";
import { BulkBar, SelectToggle } from "@features/trainee-attendance/components/reports/BulkBar";
import { ReportFilters } from "@features/trainee-attendance/components/reports/ReportFilters";
import { reportColumns, reportSortKey } from "@features/trainee-attendance/components/reports/reportColumns";
import { useViolationReportsPage } from "@features/trainee-attendance/hooks/useViolationReportsPage";

/**
 * Violation Reports (prototype §2; route `/trainee-attendance/violation-reports`, which the Signed notice e-mail links
 * to): the EVR review queue. Filters, selection mode (the "Select" pill becomes "× Done") with the floating bulk bar
 * Approve & issue (n) / Send for signing (n), and the status-aware row menu. Guarded by evr.view; the server scopes
 * the rows (an Agent gets none) and decides every action (403 / 404 / 409, its text shown).
 */
export default function ViolationReportsPage() {
  const page = useViolationReportsPage();
  const { table, reports, selection, dialogs } = page;
  const selecting = page.grants.canSelect && selection.selecting;

  return (
    <div className="min-w-0 space-y-6 pb-20">
      <PageHeader
        title="Violation Reports"
        description="Attendance EVRs for trainees: review, approve with your signature, issue, send for signing, revert or cancel."
        action={page.grants.canSelect ? <SelectToggle selection={selection} /> : null}
      />

      {reports.isError ? <LoadError error={reports.error} what="the violation reports" onRetry={() => void reports.refetch()} /> : null}

      <DataTable
        columns={reportColumns(page.actionsFor, selecting ? selection : null, page.pageRows)}
        data={page.pageRows}
        isLoading={reports.isLoading}
        total={page.total}
        page={table.page}
        pageSize={table.pageSize}
        onPageChange={table.onPageChange}
        sortColumn={table.sortColumn}
        sortDirection={table.sortDirection}
        onSort={table.onSort}
        sortKeyFor={reportSortKey}
        search={table.search}
        onSearchChange={(value) => { table.setSearch(value); table.onPageChange(1); }}
        searchLabel="Search by name, EID or reference"
        emptyMessage={page.emptyMessage}
        rowClassName={(row) => (selecting && selection.isSelected(row.reportId) ? "bg-muted/60" : undefined)}
        toolbar={
          <ReportFilters
            filters={page.filters} options={page.options} onChange={page.changeFilters}
            onRefresh={page.refresh} isRefreshing={page.isRefreshing}
          />
        }
      />

      <BulkBar
        selection={selection} grants={page.grants}
        onApprove={() => dialogs.open({ kind: "approve", rows: selection.approvable })}
        onSend={() => dialogs.open({ kind: "send", rows: selection.sendable })}
      />
      <ReportDialogs dialogs={dialogs} />
    </div>
  );
}
