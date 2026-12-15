/**
 * Mirrors the SFR3 DTOs in `CAS.CoreTrack.Application/Features/Sfr3/` field for field (JSON is camelCase):
 * `Sfr3DashboardDtos.cs` (the dashboard read model), `Sfr3Dtos.cs` (the two read-only lists, the unmatched rows and
 * the link request) and `ImportBatchDto.cs` (import batches and their issues). The server omits null properties
 * (WhenWritingNull), so every `string?` / `decimal?` / `int?` there is optional here.
 *
 * Wire formats: `DateOnly` is `YYYY-MM-DD`; `DateTime` is Manila wall-clock time without an offset (ADR 0009);
 * `decimal` arrives as a JSON number.
 */
import type { DataTableRequest } from "@shared/types/api.types";

// ---- shared vocabulary ------------------------------------------------------------------------------

/** `Sfr3Bands` (BR-SFR3-002). `bandTone` (lib/bands.ts) still renders anything else as Grey. */
export type Sfr3Band = "Green" | "Yellow" | "Red" | "Grey";

/** `Sfr3Grain`: the request accepts any case; the answer spells it like this. */
export type Sfr3Grain = "Month" | "Quarter" | "Year";

/** `Sfr3WatchTriggers` codes (BR-SFR3-003, ruling R10). */
export type Sfr3WatchTriggerCode = "RedNow" | "RedStreak" | "Drop";

/** `Sfr3RowTypes`: which table an unmatched row (and a link request) is in. */
export type Sfr3RowType = "metrics" | "aggregates";

/** `Sfr3ImportTypes` (CK_ImportBatches_ImportType). */
export type Sfr3ImportType = "PERFORMANCE_METRICS" | "SCORECARD_AGGREGATES";

/** `Sfr3IssueKinds`. */
export type Sfr3IssueKind = "Rejected" | "Duplicate" | "Ambiguous";

// ---- dashboard (GET api/sfr3/dashboard) ----------------------------------------------------------------

/** `Sfr3DashboardRequest` (query string). Empty grain = Month; empty period = the default period. */
export interface Sfr3DashboardRequest {
  grain?: Sfr3Grain;
  /** The grain's key (`2026-06`, `2026-Q2`, `2026`) or a month key `yyyy-MM` at any grain. */
  period?: string;
}

/** `Sfr3CoverageDto`: how many months of a period have data. */
export interface Sfr3CoverageDto {
  monthsWithData: number;
  /** 1, 3 or 12. */
  monthsInPeriod: number;
  isPartial: boolean;
  /** "1 of 3 months" when partial; absent otherwise (never at Month grain). */
  note?: string;
}

/** `Sfr3PeriodLabelDto`. */
export interface Sfr3PeriodLabelDto {
  key: string;
  /** "Jun 2026", "Q2 2026", "2026". */
  label: string;
  /** Axis and heatmap-column form: "Jun", "Q2", "2026". */
  shortLabel: string;
}

/** `Sfr3PeriodOptionDto`: a dropdown entry. */
export interface Sfr3PeriodOptionDto extends Sfr3PeriodLabelDto {
  /** The latest month (`yyyy-MM`) with data in this period; sent as `period` when the grain changes. */
  lastMonthWithData: string;
  coverage: Sfr3CoverageDto;
}

/** `Sfr3DashboardSummaryDto`: the header line. */
export interface Sfr3DashboardSummaryDto {
  employeeCount: number;
  /** Every team with Scorecard Aggregate data, alphabetical. */
  teams: string[];
  scorecardRowCount: number;
  metricRowCount: number;
  /** "Jan 2026 – Jun 2026"; empty when there is no data. */
  span: string;
}

/** `Sfr3HealthMixDto`: people (one per person per period) by band, and the band of their average. */
export interface Sfr3HealthMixDto {
  members: number;
  scored: number;
  average?: number;
  /** The band of `average`; Grey when nothing is scored. */
  band: Sfr3Band;
  green: number;
  yellow: number;
  red: number;
  grey: number;
}

export interface Sfr3TeamMixDto extends Sfr3HealthMixDto {
  team: string;
}

export interface Sfr3PeriodMixDto extends Sfr3HealthMixDto {
  period: string;
}

/** `Sfr3PeriodScoreDto`: a score and its band in one period. No score = Grey. */
export interface Sfr3PeriodScoreDto {
  period: string;
  score?: number;
  band: Sfr3Band;
}

export interface Sfr3TeamDeltaDto {
  team: string;
  delta: number;
}

export interface Sfr3HeatmapRowDto {
  team: string;
  cells: Sfr3PeriodScoreDto[];
}

/** `Sfr3OverviewDto` (old OverviewTab.jsx). */
export interface Sfr3OverviewDto {
  organisation: Sfr3HealthMixDto;
  previousOrganisation?: Sfr3HealthMixDto;
  organisationDelta?: number;
  /** The organisation average in every period (the sparkline). */
  organisationTrend: Sfr3PeriodScoreDto[];
  /** Teams with people in the period, highest average first; an unscored team last. */
  teamRanking: Sfr3TeamMixDto[];
  /** Teams with an average now and before, biggest gain first. */
  movers: Sfr3TeamDeltaDto[];
  topTeam?: Sfr3TeamMixDto;
  /** The largest movement either way: "Biggest gain" or "Biggest drop" by its sign. */
  biggestMove?: Sfr3TeamDeltaDto;
  heatmap: Sfr3HeatmapRowDto[];
}

export interface Sfr3SubTeamDto {
  /** "—" when the rows carry none. */
  subTeam: string;
  members: number;
  average?: number;
  band: Sfr3Band;
}

/** `Sfr3TeamCardDto`: a Teams tab card and the team dialog. */
export interface Sfr3TeamCardDto {
  team: string;
  current: Sfr3HealthMixDto;
  previousAverage?: number;
  delta?: number;
  /** The mix in every period. */
  history: Sfr3PeriodMixDto[];
  /** The selected period's sub-teams, highest average first. */
  subTeams: Sfr3SubTeamDto[];
}

/** `Sfr3TeamsDto` (old TeamsTab.jsx, TeamDetailDialog.jsx). */
export interface Sfr3TeamsDto {
  teams: Sfr3TeamCardDto[];
}

/** `Sfr3EmployeeRankDto`: one person at the selected period. */
export interface Sfr3EmployeeRankDto {
  /** The identity: the system name trimmed and lower-cased (BR-SFR3-004). */
  key: string;
  name: string;
  /** The person's latest team. */
  team: string;
  score?: number;
  band: Sfr3Band;
  delta?: number;
  consecutiveRed: number;
}

/** `Sfr3WatchTriggerDto`. */
export interface Sfr3WatchTriggerDto {
  code: Sfr3WatchTriggerCode | (string & {});
  label: string;
}

/** `Sfr3WatchlistEntryDto` (BR-SFR3-003): every trigger that fired, in the order Red, RedStreak, Drop. */
export interface Sfr3WatchlistEntryDto extends Sfr3EmployeeRankDto {
  triggers: Sfr3WatchTriggerDto[];
}

/** `Sfr3EmployeeDto`: the employee dialog. */
export interface Sfr3EmployeeDto extends Sfr3EmployeeRankDto {
  employeeId?: number;
  subTeam?: string;
  teamRank?: number;
  teamScoredCount?: number;
  /** Lifetime mean and population standard deviation of the MONTHLY scores, 1 decimal. */
  mean?: number;
  volatility?: number;
  monthsTracked: number;
  scoredMonths: number;
  /** Only the periods the person has a row in (no `score` = a row without a score). */
  history: Sfr3PeriodScoreDto[];
}

export interface Sfr3ConsistencyPointDto {
  key: string;
  name: string;
  team: string;
  mean: number;
  volatility: number;
  /** The band in the selected period (Grey when no row). */
  band: Sfr3Band;
}

/** `Sfr3EmployeesDto` (old EmployeesTab.jsx, EmployeeDrillDialog.jsx). */
export interface Sfr3EmployeesDto {
  people: Sfr3EmployeeDto[];
  watchlist: Sfr3WatchlistEntryDto[];
  /** Everyone scored in the period, highest first. A search or team filter filters this, then slices. */
  ranking: Sfr3EmployeeRankDto[];
  /** The first 10 of `ranking`. */
  topPerformers: Sfr3EmployeeRankDto[];
  /** Everyone with a delta, biggest gain first. */
  movers: Sfr3EmployeeRankDto[];
  /** The first 5 of `movers` with a gain. */
  mostImproved: Sfr3EmployeeRankDto[];
  /** The 5 most negative deltas, steepest first. */
  steepestDeclines: Sfr3EmployeeRankDto[];
  consistencyMap: Sfr3ConsistencyPointDto[];
}

export interface Sfr3TeamTrajectoryDto {
  team: string;
  latestAverage?: number;
  points: Sfr3PeriodScoreDto[];
}

export interface Sfr3TeamComparisonDto {
  team: string;
  previousAverage?: number;
  average?: number;
}

export interface Sfr3PeriodComparisonDto {
  period: string;
  previousPeriod: string;
  teams: Sfr3TeamComparisonDto[];
}

export interface Sfr3CohortMemberDto {
  key: string;
  name: string;
  /** A cell for every period. */
  cells: Sfr3PeriodScoreDto[];
}

export interface Sfr3CohortDto {
  team: string;
  members: Sfr3CohortMemberDto[];
}

/** `Sfr3TrendsDto` (old TrendsTab.jsx). */
export interface Sfr3TrendsDto {
  organisationTrend: Sfr3PeriodScoreDto[];
  teamTrajectories: Sfr3TeamTrajectoryDto[];
  periodOverPeriod?: Sfr3PeriodComparisonDto;
  defaultCohortTeam?: string;
  cohorts: Sfr3CohortDto[];
}

export interface Sfr3KpiPointDto {
  period: string;
  value: number;
}

export interface Sfr3KpiSeriesDto {
  label: string;
  latest?: number;
  points: Sfr3KpiPointDto[];
}

export interface Sfr3KpiValueDto {
  label: string;
  value: number;
}

export interface Sfr3KpiMemberDto {
  key: string;
  name: string;
  period: string;
  periodLabel: string;
  /** True when the person also has Scorecard Aggregate rows (the employee dialog can open). */
  hasScoreHistory: boolean;
  values: Sfr3KpiValueDto[];
}

export interface Sfr3KpiTeamDto {
  team: string;
  primaryKpi: string;
  periods: Sfr3PeriodLabelDto[];
  kpis: Sfr3KpiSeriesDto[];
  memberLabels: string[];
  members: Sfr3KpiMemberDto[];
}

/** `Sfr3DeepDivesDto` (old DeepDivesTab.jsx): KPIs derived from the Notes; not part of the SFR3 score. */
export interface Sfr3DeepDivesDto {
  /** Always "Notes". */
  source: string;
  sourceNote: string;
  scorecardTeamCount: number;
  coveredTeamCount: number;
  teams: Sfr3KpiTeamDto[];
}

/** `Sfr3DashboardDto`: the selected period, the dropdown's periods, then one section per tab. */
export interface Sfr3DashboardDto {
  grain: Sfr3Grain;
  /** Absent only when there is no Scorecard Aggregate data. */
  period?: string;
  periodLabel?: string;
  previousPeriod?: string;
  previousPeriodLabel?: string;
  coverage?: Sfr3CoverageDto;
  /** Oldest first (the dropdown lists them newest first). */
  periods: Sfr3PeriodOptionDto[];
  summary: Sfr3DashboardSummaryDto;
  overview: Sfr3OverviewDto;
  teams: Sfr3TeamsDto;
  employees: Sfr3EmployeesDto;
  trends: Sfr3TrendsDto;
  deepDives: Sfr3DeepDivesDto;
}

// ---- imports (POST api/sfr3/imports/*, GET api/sfr3/imports[/{id}]) ---------------------------------------

/** `Sfr3ImportBatchDto`: one `sfr3.ImportBatches` row (BR-SFR3-006). */
export interface Sfr3ImportBatchDto {
  id: number;
  importType: Sfr3ImportType | (string & {});
  fileName: string;
  /** Data rows read (= imported + rejected). */
  rowsRead: number;
  rowsImported: number;
  /** Of the imported rows, those that replaced a current copy. */
  rowsUpdated: number;
  /** Of the imported rows, those stored with no employee id. */
  rowsUnmatched: number;
  rowsRejected: number;
  /** HRIS employee id (ADR 0010). */
  importedBy: number;
  importedByName?: string;
  importedAt: string;
}

/** `Sfr3ImportIssueDto`: one entry of a batch's ErrorsJson. */
export interface Sfr3ImportIssueDto {
  /** The spreadsheet row number as Excel shows it. */
  row: number;
  /** The column header, e.g. `START_OF_PERIOD`. */
  field: string;
  message: string;
  kind: Sfr3IssueKind | (string & {});
}

/**
 * `Sfr3ImportBatchDetailDto`: the import answer and GET imports/{id}. Ruling R26: `issues` holds at most the first 1,000
 * (row order); `issueCount` and `issueCountsByKind` count them all, and `rowsRejected` is always the true count.
 */
export interface Sfr3ImportBatchDetailDto extends Sfr3ImportBatchDto {
  issues: Sfr3ImportIssueDto[];
  /** Every issue of the batch, listed or not. */
  issueCount: number;
  /** Every issue by `Sfr3IssueKinds` (a kind with none is left out). */
  issueCountsByKind: Record<string, number>;
  /** True when `issueCount` is more than `issues` holds. */
  issuesTruncated: boolean;
}

/** `Sfr3ImportBatchTableRequest` (query string). Default sort ImportedAt desc. */
export interface Sfr3ImportBatchTableRequest extends DataTableRequest {
  importType?: Sfr3ImportType;
}

// ---- the read-only lists and the unmatched rows ----------------------------------------------------------

/** `Sfr3MetricRowDto` (old PerformanceMetricSection columns). */
export interface Sfr3MetricRowDto {
  id: number;
  employeeId?: number;
  systemName: string;
  /** `YYYY-MM-DD`. */
  startOfPeriod: string;
  cadence: string;
  performanceScore?: number;
  team: string;
  subTeam?: string;
  notes?: string;
  importBatchId?: number;
}

/** `Sfr3AggregateRowDto` (old ScorecardAggregateSection columns). */
export interface Sfr3AggregateRowDto {
  id: number;
  employeeId?: number;
  systemName: string;
  /** `YYYY-MM-DD`, the first of the month. */
  month: string;
  team: string;
  subTeam?: string;
  /** As imported; shown in this table only, never a band (ruling R9). */
  color?: string;
  performanceScore?: number;
  scorecardCadence: string;
  importBatchId?: number;
}

/** `Sfr3RowTableRequest` (query string): current rows, inclusive period range, exact cadence and team, search. */
export interface Sfr3RowTableRequest extends DataTableRequest {
  /** `YYYY-MM-DD`. */
  from?: string;
  to?: string;
  cadence?: string;
  team?: string;
}

/** `Sfr3UnmatchedRowDto`: a current row with no employee id, from either table (BR-SFR3-004). */
export interface Sfr3UnmatchedRowDto {
  /** Which table `id` is in. */
  type: Sfr3RowType | (string & {});
  id: number;
  systemName: string;
  team: string;
  subTeam?: string;
  /** StartOfPeriod (metrics) or Month (aggregates), `YYYY-MM-DD`. */
  period: string;
  cadence: string;
  performanceScore?: number;
  importBatchId?: number;
}

/** `Sfr3UnmatchedTableRequest` (query string): `type` narrows to one table. Default sort Period desc. */
export interface Sfr3UnmatchedTableRequest extends DataTableRequest {
  type?: Sfr3RowType;
}

/** `LinkSfr3RowRequest` (BR-SFR3-004, ruling R11): sets EmployeeId on that row only; never writes the roster. */
export interface LinkSfr3RowRequest {
  type: Sfr3RowType;
  employeeId: number;
}
