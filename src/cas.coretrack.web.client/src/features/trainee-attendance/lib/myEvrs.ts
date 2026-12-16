/**
 * My EVRs' search and sort (old EmployeeEvrDashboard.jsx / EmployeeEvrsTable.jsx). Pure. Both lists arrive whole from
 * GET api/evr/signing/my and /to-sign, so search, sort and paging happen here.
 */
import type { EvrMyReportDto } from "@features/trainee-attendance/types";

/** The two tabs: the caller's own EVRs, and the EVRs they sign (as the named head, or as trainee after the head). */
export type MyEvrsTab = "mine" | "to-sign";

/** Rows whose reference, trainee, EID, department or sanction holds the search text. */
export function searchMyEvrs(rows: readonly EvrMyReportDto[], search: string): EvrMyReportDto[] {
  const term = search.trim().toLowerCase();
  if (!term) return [...rows];
  return rows.filter((row) => [row.referenceCode, row.traineeName, row.eid, row.departmentName, row.sanction]
    .some((value) => (value ?? "").toLowerCase().includes(term)));
}

/**
 * The tab to open first, until the user picks one (old EmployeeEvrDashboard `defaultTab`): To sign when it has rows
 * and nothing of the caller's own waits on them; otherwise My EVRs.
 *
 * @example defaultMyEvrsTab([], [toSignRow]) // → "to-sign"
 */
export function defaultMyEvrsTab(mine: readonly EvrMyReportDto[], toSign: readonly EvrMyReportDto[]): MyEvrsTab {
  const mineWaiting = mine.some((row) => row.signingState === "Awaiting trainee");
  return toSign.length > 0 && !mineWaiting ? "to-sign" : "mine";
}

/** Column id → the field it sorts by (every sortable column of both tables). */
export const MY_EVR_SORT_KEYS: Record<string, string> = {
  referenceCode: "referenceCode",
  traineeName: "traineeName",
  departmentName: "departmentName",
  level: "level",
  sanction: "sanction",
  issuedDate: "issuedDate",
  signingState: "signingState",
};
