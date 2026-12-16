import type { ReactNode } from "react";
import { useParams } from "react-router-dom";
import { Skeleton } from "@shared/components/ui/skeleton";
import { RecordBoundary, RecordNotFound } from "@shared/coretrack/components/RecordBoundary";
import { LoadError } from "@features/scorecards/components/LoadError";
import { parseRecordId } from "@features/scorecards/lib/recordView";
import { evrQueries } from "@features/trainee-attendance/queries";
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

/**
 * Loads the enrolment named by the route's `:enrolmentId` (GET api/evr/trainees/{id}, ruling R21) and renders
 * `children` with it. A bad id or a 404 (missing OR out of scope, ADR 0006; an Agent always gets 404 here) shows the
 * not-found page; other failures show the reason and a retry.
 */
export function TraineeLoader({ children }: { children: (detail: EvrTraineeDetailDto) => ReactNode }) {
  const id = parseRecordId(useParams().enrolmentId);
  const query = evrQueries.useDetail(id ?? undefined);

  if (id === null) return <RecordNotFound />;

  return (
    <RecordBoundary error={query.error}>
      {query.isLoading ? (
        <div className="space-y-4" aria-busy="true" aria-label="Loading the trainee">
          <Skeleton className="h-36 w-full rounded-xl" />
          <Skeleton className="h-24 w-full rounded-xl" />
          <Skeleton className="h-64 w-full rounded-xl" />
        </div>
      ) : query.isError ? (
        <LoadError error={query.error} what="the trainee" onRetry={() => void query.refetch()} />
      ) : query.data ? (
        children(query.data)
      ) : null}
    </RecordBoundary>
  );
}
