/**
 * Team Violation Reports' quick views, search and sort (old TeamViolationReports.jsx). Pure.
 *
 * GET api/evr/team/reports answers every EVR in the caller's team reach at once, already filtered by status on the
 * server (no status hides Cancelled, ruling R11). The tiles, search, sort and paging work on those rows here. Whether
 * a row can be signed or cancelled is the server's per-row `canSign` / `canCancel`, never worked out on the client.
 */
import type { ReportStatusChoice } from "@features/trainee-attendance/lib/reportFilters";
import type { EvrTeamReportDto, EvrTeamReportFilter } from "@features/trainee-attendance/types";

/** The quick views the tiles select (old VIEWS, without the Cancelled tile: the status filter covers it). */
export type TeamView = "all" | "toSign" | "awaitingTrainee" | "issued" | "signed";

export const TEAM_VIEWS: readonly { key: TeamView; label: string; match: (row: EvrTeamReportDto) => boolean }[] = [
  { key: "all", label: "All EVRs", match: () => true },
  { key: "toSign", label: "Awaiting my signature", match: (row) => row.canSign },
  { key: "awaitingTrainee", label: "Awaiting trainee", match: (row) => row.signingState === "Awaiting trainee" },
  { key: "issued", label: "Issued", match: (row) => row.status === "Issued" },
  { key: "signed", label: "Signed", match: (row) => row.status === "Signed" },
];

/** The server's part of the filter: "Open" sends no status (every status but Cancelled). */
export const serverTeamFilter = (status: ReportStatusChoice): EvrTeamReportFilter =>
  ({ status: status === "Open" ? undefined : status });

/**
 * The rows of one quick view that match the search (reference, name, EID, team, team lead), as the old page searched.
 *
 * @example filterTeamReports(rows, "toSign", "ben") // → the rows waiting on the caller whose text holds "ben"
 */
export function filterTeamReports(rows: readonly EvrTeamReportDto[], view: TeamView, search: string): EvrTeamReportDto[] {
  const match = TEAM_VIEWS.find((v) => v.key === view)?.match ?? (() => true);
  const term = search.trim().toLowerCase();
  return rows.filter((row) => match(row) && (!term
    || [row.referenceCode, row.traineeName, row.eid, row.teamName, row.teamLeadName]
      .some((value) => (value ?? "").toLowerCase().includes(term))));
}

/** A row a bulk action applies to (old `isSelectable`): the server says it can be signed or cancelled. */
export const isTeamActionable = (row: Pick<EvrTeamReportDto, "canSign" | "canCancel">) => row.canSign || row.canCancel;

/** Column id → the field it sorts by (every sortable column of the team table). */
export const TEAM_SORT_KEYS: Record<string, string> = {
  referenceCode: "referenceCode",
  eid: "eid",
  traineeName: "traineeName",
  teamName: "teamName",
  teamLeadName: "teamLeadName",
  level: "level",
  effectiveSanction: "effectiveSanction",
  status: "status",
  signingState: "signingState",
  issuedDate: "issuedDate",
  createdAt: "createdAt",
};
