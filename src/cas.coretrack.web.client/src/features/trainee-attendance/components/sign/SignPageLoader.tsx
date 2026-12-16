import type { ReactNode } from "react";
import { IconLock } from "@tabler/icons-react";
import { Link, useParams } from "react-router-dom";
import { ApiError } from "@shared/api/httpClient";
import { Button } from "@shared/components/ui/button";
import { Skeleton } from "@shared/components/ui/skeleton";
import { RecordBoundary, RecordNotFound } from "@shared/coretrack/components/RecordBoundary";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { ROUTES } from "@app/routes/routes.config";
import { LoadError } from "@features/scorecards/components/LoadError";
import { parseRecordId } from "@features/scorecards/lib/recordView";
import { useEvrSignPage } from "@features/trainee-attendance/queries";
import type { EvrSignPageDto } from "@features/trainee-attendance/types";

/** The 403 the server gives a caller who can see the EVR but is not its head or trainee: said plainly, no form. */
function NotASigner({ error }: { error: unknown }) {
  return (
    <section role="alert" className="mx-auto max-w-xl space-y-3 rounded-xl bg-card p-6 text-card-foreground ring-1 ring-foreground/10">
      <div className="flex items-center gap-2">
        <IconLock aria-hidden className="size-5 text-muted-foreground" />
        <h1 className="text-lg font-semibold">You cannot sign this EVR</h1>
      </div>
      <p className="text-sm text-muted-foreground">{apiErrorMessage(error, "You are not the signer for this EVR.")}</p>
      <Button asChild variant="outline" size="sm"><Link to={ROUTES.traineeAttendanceMyEvrs}>Back to My EVRs</Link></Button>
    </section>
  );
}

/**
 * Loads the sign page named by the route's `:reportId` (GET api/evr/signing/{id}) and renders `children` with it. A
 * bad id or a 404 (out of reach, or not Issued / Signed; ADR 0006) shows the not-found page; a 403 (within reach but
 * not a signer) says so; other failures show the reason and a retry.
 */
export function SignPageLoader({ children }: { children: (page: EvrSignPageDto) => ReactNode }) {
  const id = parseRecordId(useParams().reportId);
  const query = useEvrSignPage(id);

  if (id === null) return <RecordNotFound />;
  if (query.error instanceof ApiError && query.error.status === 403) return <NotASigner error={query.error} />;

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
