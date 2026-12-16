import { useState } from "react";
import { Input } from "@shared/components/ui/input";
import { useDebounce } from "@shared/hooks/useDebounce";
import { cn } from "@shared/lib/cn";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { useEvrHeadCandidates } from "@features/trainee-attendance/queries";
import type { EvrHeadCandidateDto } from "@features/trainee-attendance/types";

/**
 * Why a candidate cannot be chosen: the server's precheck needs an e-mail address and a CoreTrack login, and (ruling
 * R37) the head must be the default head or someone whose access covers the trainee (`canBeHead`).
 */
function unavailable(c: EvrHeadCandidateDto): string | null {
  if (!c.email) return "No email address";
  if (!c.hasLogin) return "No CoreTrack login";
  if (!c.canBeHead) return "Their access does not cover this trainee";
  return null;
}

/**
 * "Choose another" head for one EVR (GET signing/head-candidates?search=, at most 20): name or EID search, the
 * trainee's Team Roster lead and HRIS head tagged. Candidates without an e-mail or a login, or (R37) outside the
 * trainee's reach, are listed but cannot be picked; the send's own 409 text still shows in the dialog.
 */
export function HeadPicker({ reportId, onChoose }: { reportId: number; onChoose: (head: EvrHeadCandidateDto) => void }) {
  const [search, setSearch] = useState("");
  const term = useDebounce(search.trim(), 300);
  const candidates = useEvrHeadCandidates(reportId, term, true);
  const list = candidates.data ?? [];

  return (
    <div className="space-y-2 rounded-md border p-2">
      <Input
        value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Search by name or EID"
        aria-label="Search for a head by name or EID" autoFocus
        // Inside the send form: Enter searches, it must not send.
        onKeyDown={(e) => { if (e.key === "Enter") e.preventDefault(); }}
      />
      {candidates.isError ? <p role="alert" className="px-1 text-sm text-destructive">{candidates.error.message}</p> : null}
      <ul className="max-h-52 space-y-0.5 overflow-y-auto" aria-label="Head candidates" aria-busy={candidates.isFetching || undefined}>
        {list.map((c) => {
          const reason = unavailable(c);
          return (
            <li key={c.employeeId}>
              <button
                type="button" disabled={reason !== null} onClick={() => onChoose(c)}
                className={cn(
                  "w-full rounded-md px-2 py-1.5 text-left text-sm outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50",
                  "disabled:cursor-not-allowed disabled:opacity-60 disabled:hover:bg-transparent",
                )}
              >
                <span className="flex flex-wrap items-center gap-1.5">
                  <span className="font-medium">{c.name}</span>
                  {c.eid ? <span className="text-muted-foreground">{c.eid}</span> : null}
                  {c.isTeamLead ? <StatusBadge status="Team lead" tone="info" /> : null}
                  {c.isHrisHead ? <StatusBadge status="HRIS head" tone="neutral" /> : null}
                </span>
                <span className="block text-xs text-muted-foreground">
                  {[c.position, c.departmentName].filter(Boolean).join(" · ") || "—"}
                  {reason ? ` · ${reason}` : ""}
                </span>
              </button>
            </li>
          );
        })}
        {!candidates.isLoading && list.length === 0 ? <li className="px-2 py-1.5 text-sm text-muted-foreground">No matches.</li> : null}
        {candidates.isLoading ? <li className="px-2 py-1.5 text-sm text-muted-foreground">Searching…</li> : null}
      </ul>
    </div>
  );
}
