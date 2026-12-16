import { DataTable } from "@shared/components/common/DataTable";
import { PageHeader } from "@shared/components/common/PageHeader";
import { LoadError } from "@features/scorecards/components/LoadError";
import { CertificationFilters } from "@features/trainee-attendance/components/certification/CertificationFilters";
import {
  certificationColumns, certificationSortKey,
} from "@features/trainee-attendance/components/certification/certificationColumns";
import { RecomputeSummaryDialog } from "@features/trainee-attendance/components/dialogs/RecomputeSummaryDialog";
import { useCertificationPage } from "@features/trainee-attendance/hooks/useCertificationPage";
import { useCertificationRowActions } from "@features/trainee-attendance/hooks/useCertificationRowActions";

/**
 * Certification Summary (prototype §2): each trainee's attendance result, frozen once their period has ended and live
 * while still in training. Row menu View Trainee Detail, Recompute Summary (evr.settings). Guarded by evr.view; the
 * server scopes the rows. The Excel export is deferred (ruling R24).
 */
export default function CertificationSummaryPage() {
  const page = useCertificationPage();
  const actionsFor = useCertificationRowActions({ canRecompute: page.canRecompute, onRecompute: page.setRecomputing });
  const { table, certifications } = page;

  return (
    <div className="min-w-0 space-y-6">
      <PageHeader
        title="Certification Summary"
        description="Attendance results of trainees whose certification period has ended, plus trainees still in training (their numbers so far)."
      />

      {certifications.isError ? (
        <LoadError error={certifications.error} what="the certification summaries" onRetry={() => void certifications.refetch()} />
      ) : null}

      <DataTable
        columns={certificationColumns(actionsFor)}
        data={page.pageRows}
        isLoading={certifications.isLoading}
        total={page.total}
        page={table.page}
        pageSize={table.pageSize}
        onPageChange={table.onPageChange}
        sortColumn={table.sortColumn}
        sortDirection={table.sortDirection}
        onSort={table.onSort}
        sortKeyFor={certificationSortKey}
        search={table.search}
        onSearchChange={(value) => { table.setSearch(value); table.onPageChange(1); }}
        searchLabel="Search trainees by name or EID"
        emptyMessage={page.emptyMessage}
        toolbar={
          <CertificationFilters
            filters={page.filters} departments={page.departments} teams={page.teams}
            onChange={page.changeFilters} onRefresh={page.refresh} isRefreshing={page.isRefreshing}
          />
        }
      />

      <RecomputeSummaryDialog row={page.recomputing} onClose={() => page.setRecomputing(null)} />
    </div>
  );
}
