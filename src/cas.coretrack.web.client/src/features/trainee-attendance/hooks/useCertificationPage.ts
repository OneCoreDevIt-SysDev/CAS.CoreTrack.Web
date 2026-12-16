import { useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import { useEvrAccess } from "@features/trainee-attendance/hooks/useEvrAccess";
import {
  DEFAULT_CERTIFICATION_FILTERS, certificationServerFilter, filterCertificationRows, hasCertificationFilters,
  type CertificationFilters,
} from "@features/trainee-attendance/lib/certificationSummary";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { departmentOptions, sortRows, teamOptions } from "@features/trainee-attendance/lib/tracker";
import { useEvrCertifications, useInvalidateEvr } from "@features/trainee-attendance/queries";
import type { EvrCertificationRowDto } from "@features/trainee-attendance/types";

const PAGE_SIZE = 10;

/**
 * State and data behind the Certification Summary (old CertificationSummary.jsx): frozen results of trainees whose
 * period has ended, plus live rows for trainees still in training. GET api/evr/certifications answers every scoped row
 * at once, so search, department, team, sort and paging happen here (newest period end first, as the old page).
 */
export function useCertificationPage() {
  const access = useEvrAccess();
  const invalidate = useInvalidateEvr();
  const table = useDataTable({ defaultSort: "periodEnd", defaultDirection: "desc", defaultPageSize: PAGE_SIZE });
  const [filters, setFilters] = useState<CertificationFilters>(DEFAULT_CERTIFICATION_FILTERS);
  const [recomputing, setRecomputing] = useState<EvrCertificationRowDto | null>(null);

  const certifications = useEvrCertifications(certificationServerFilter(filters));
  const rows = certifications.data ?? [];
  const visible = filterCertificationRows(rows, table.request.search ?? "", filters);
  const sorted = sortRows(visible, table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;

  function changeFilters(next: Partial<CertificationFilters>) {
    setFilters((current) => {
      const merged = { ...current, ...next };
      // A team of another department would empty the table.
      if ("department" in next && next.department?.id !== current.department?.id) merged.team = null;
      return merged;
    });
    table.onPageChange(1);
  }

  /** Clears every filter and the search, then reloads. */
  function refresh() {
    setFilters(DEFAULT_CERTIFICATION_FILTERS);
    table.setSearch("");
    table.onPageChange(1);
    void invalidate();
  }

  const filtered = hasCertificationFilters(filters) || Boolean(table.search.trim());

  return {
    table, certifications, filters, changeFilters, refresh,
    departments: departmentOptions(rows, filters.department),
    teams: teamOptions(rows, filters.department, filters.team),
    pageRows: sorted.slice(start, start + table.pageSize),
    total: sorted.length,
    isRefreshing: certifications.isFetching && !certifications.isLoading,
    emptyMessage: certifications.isError ? "Nothing to show until the summaries load." : filtered ? "No trainees match these filters." : "No certification summaries to show.",
    // BR-EVR-006: recompute is evr.settings (Admin); the server also requires reach All.
    canRecompute: access.can(EVR_PERMISSIONS.settings),
    recomputing, setRecomputing,
  };
}
