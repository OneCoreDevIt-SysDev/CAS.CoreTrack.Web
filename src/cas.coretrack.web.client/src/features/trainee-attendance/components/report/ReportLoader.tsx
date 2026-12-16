import type { ReactNode } from "react";
import { useParams } from "react-router-dom";
import { Skeleton } from "@shared/components/ui/skeleton";
import { RecordBoundary, RecordNotFound } from "@shared/coretrack/components/RecordBoundary";
import { LoadError } from "@features/scorecards/components/LoadError";
import { parseRecordId } from "@features/scorecards/lib/recordView";
import { useEvrReport } from "@features/trainee-attendance/queries";
import type { EvrReportDetailDto } from "@features/trainee-attendance/types";

/**
 * Loads the EVR named by the route's `:reportId` (GET api/evr/reports/{id}) and renders `children` with it. A bad id
 * or a 404 (missing OR out of scope, ADR 0006; an Agent always gets 404 here) shows the not-found page; other failures
 * show the reason and a retry.
 */
export function ReportLoader({ children }: { children: (report: EvrReportDetailDto) => ReactNode }) {
  const id = parseRecordId(useParams().reportId);
  const query = useEvrReport(id);

  if (id === null) return <RecordNotFound />;

  return (
    <RecordBoundary error={query.error}>
      {query.isLoading ? (
        <div className="space-y-4" aria-busy="true" aria-label="Loading the EVR">
          <Skeleton className="h-36 w-full rounded-xl" />
          <Skeleton className="h-64 w-full rounded-xl" />
        </div>
      ) : query.isError ? (
        <LoadError error={query.error} what="the EVR" onRetry={() => void query.refetch()} />
      ) : query.data ? (
        children(query.data)
      ) : null}
    </RecordBoundary>
  );
}
