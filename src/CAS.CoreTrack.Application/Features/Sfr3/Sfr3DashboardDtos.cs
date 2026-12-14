using FluentValidation;

namespace CAS.CoreTrack.Application.Features.Sfr3;

// The SFR3 Analytic Dashboard read model (Plan 08 Task 4, ruling R7): GET api/sfr3/dashboard?grain=&period=.
// Built by the pure Sfr3Analytics from the CURRENT Scorecard Aggregate rows (every score, band, bucket, ranking and the
// watchlist) and the CURRENT Performance Metric rows (the Notes KPIs of the Deep Dives section only), as the old
// AnalyticDashboard did. One section per tab; the Guide tab is static client text. Null members are left out of the JSON
// (WhenWritingNull), so the client types them as optional.

/// <summary><c>GET api/sfr3/dashboard</c> query.</summary>
public sealed class Sfr3DashboardRequest
{
	/// <summary><c>Month</c> (default when empty), <c>Quarter</c> or <c>Year</c>; case-insensitive.</summary>
	public string? Grain { get; set; }

	/// <summary>
	/// The grain's period key (<c>2026-06</c>, <c>2026-Q2</c>, <c>2026</c>), or a month key <c>yyyy-MM</c> at any grain,
	/// which selects the period holding that month (the old anchor month). Empty = the default period. A period with no
	/// data falls back to the default; the answer's <see cref="Sfr3DashboardDto.Period"/> says which one was used.
	/// </summary>
	public string? Period { get; set; }
}

public sealed class Sfr3DashboardRequestValidator : AbstractValidator<Sfr3DashboardRequest>
{
	public Sfr3DashboardRequestValidator()
	{
		RuleFor(r => r.Grain).Must(g => Sfr3Periods.TryParseGrain(g, out _)).WithMessage(Sfr3Periods.GrainMessage);
		RuleFor(r => r.Period)
			.Must((request, period) => Sfr3Periods.TryParseGrain(request.Grain, out var grain)
				&& Sfr3Periods.TryNormalizePeriod(period, grain, out _))
			.When(r => Sfr3Periods.TryParseGrain(r.Grain, out _))
			.WithMessage(r => Sfr3Periods.PeriodMessage(Sfr3Periods.TryParseGrain(r.Grain, out var g) ? g : Sfr3Grain.Month));
	}
}

/// <summary>The whole dashboard: the selected period, the period list for the dropdown, then one section per tab.</summary>
public sealed record Sfr3DashboardDto
{
	/// <summary><c>Month</c>, <c>Quarter</c> or <c>Year</c>.</summary>
	public string Grain { get; init; } = string.Empty;

	/// <summary>The period every period-scoped figure is for; null only when there is no Scorecard Aggregate data.</summary>
	public string? Period { get; init; }
	public string? PeriodLabel { get; init; }

	/// <summary>The period before <see cref="Period"/> in <see cref="Periods"/> (the previous period WITH data); null when none.</summary>
	public string? PreviousPeriod { get; init; }
	public string? PreviousPeriodLabel { get; init; }

	/// <summary>How many months of <see cref="Period"/> have data, with the partial-period note.</summary>
	public Sfr3CoverageDto? Coverage { get; init; }

	/// <summary>Every period with Scorecard Aggregate data at this grain, oldest first (the dropdown lists them newest first).</summary>
	public List<Sfr3PeriodOptionDto> Periods { get; init; } = [];

	public Sfr3DashboardSummaryDto Summary { get; init; } = new();
	public Sfr3OverviewDto Overview { get; init; } = new();
	public Sfr3TeamsDto Teams { get; init; } = new();
	public Sfr3EmployeesDto Employees { get; init; } = new();
	public Sfr3TrendsDto Trends { get; init; } = new();
	public Sfr3DeepDivesDto DeepDives { get; init; } = new();
}

/// <summary>A period key with its labels: <c>2026-06</c> "Jun 2026" / "Jun", <c>2026-Q2</c> "Q2 2026" / "Q2", <c>2026</c>.</summary>
public record Sfr3PeriodLabelDto
{
	public string Key { get; init; } = string.Empty;
	public string Label { get; init; } = string.Empty;

	/// <summary>Axis and heatmap-column form.</summary>
	public string ShortLabel { get; init; } = string.Empty;
}

/// <summary>A dropdown entry.</summary>
public sealed record Sfr3PeriodOptionDto : Sfr3PeriodLabelDto
{
	/// <summary>
	/// The latest month (<c>yyyy-MM</c>) with data in this period: send it as <c>period</c> when the grain changes, so the
	/// new grain selects the period holding it (old <c>AnalyticDashboard.jsx:101-105</c>).
	/// </summary>
	public string LastMonthWithData { get; init; } = string.Empty;
	public Sfr3CoverageDto Coverage { get; init; } = new();
}

/// <summary>Partial-period coverage (old <c>utils/analytics.js:309-317</c>, <c>PeriodFilter.jsx:422-426</c>).</summary>
public sealed record Sfr3CoverageDto
{
	/// <summary>Distinct months in the period with at least one Scorecard Aggregate row (any person, scored or not).</summary>
	public int MonthsWithData { get; init; }

	/// <summary>1 (Month), 3 (Quarter) or 12 (Year).</summary>
	public int MonthsInPeriod { get; init; }
	public bool IsPartial { get; init; }

	/// <summary>"1 of 3 months" when partial; null otherwise (never at Month grain).</summary>
	public string? Note { get; init; }
}

/// <summary>Header line: "N employees · N teams · span" (old <c>AnalyticDashboard.jsx:177-180</c>).</summary>
public sealed record Sfr3DashboardSummaryDto
{
	public int EmployeeCount { get; init; }

	/// <summary>Every team with Scorecard Aggregate data, alphabetical (the team filters and pickers).</summary>
	public List<string> Teams { get; init; } = [];

	/// <summary>Scorecard Aggregate rows used after the per name + month de-duplication.</summary>
	public int ScorecardRowCount { get; init; }
	public int MetricRowCount { get; init; }

	/// <summary>"Jan 2026 – Jun 2026"; empty when there is no data.</summary>
	public string Span { get; init; } = string.Empty;
}

/// <summary>
/// A health mix: people (one entry per person per period, never person-months) by band, with the average of the scored
/// ones (1 decimal) and the band of that average (BR-SFR3-002).
/// </summary>
public record Sfr3HealthMixDto
{
	public int Members { get; init; }
	public int Scored { get; init; }
	public decimal? Average { get; init; }

	/// <summary><see cref="Sfr3Bands"/> of <see cref="Average"/>; Grey when nothing is scored.</summary>
	public string Band { get; init; } = Sfr3Bands.Grey;
	public int Green { get; init; }
	public int Yellow { get; init; }
	public int Red { get; init; }
	public int Grey { get; init; }
}

public sealed record Sfr3TeamMixDto : Sfr3HealthMixDto
{
	public string Team { get; init; } = string.Empty;
}

public sealed record Sfr3PeriodMixDto : Sfr3HealthMixDto
{
	public string Period { get; init; } = string.Empty;
}

/// <summary>A score and its band in one period (a heatmap cell, a trend point). Score null = Grey.</summary>
public sealed record Sfr3PeriodScoreDto
{
	public string Period { get; init; } = string.Empty;
	public decimal? Score { get; init; }
	public string Band { get; init; } = Sfr3Bands.Grey;
}

public sealed record Sfr3TeamDeltaDto
{
	public string Team { get; init; } = string.Empty;
	public decimal Delta { get; init; }
}

// ---- Overview ------------------------------------------------------------------------------------

/// <summary>Overview tab (old <c>OverviewTab.jsx</c>): organisation KPIs, team ranking, movers, team x period heatmap.</summary>
public sealed record Sfr3OverviewDto
{
	/// <summary>The selected period's organisation mix (all zero when no data).</summary>
	public Sfr3HealthMixDto Organisation { get; init; } = new();
	public Sfr3HealthMixDto? PreviousOrganisation { get; init; }

	/// <summary>Organisation average now minus the previous period's, 1 decimal.</summary>
	public decimal? OrganisationDelta { get; init; }

	/// <summary>The organisation average in every period (the sparkline).</summary>
	public List<Sfr3PeriodScoreDto> OrganisationTrend { get; init; } = [];

	/// <summary>Teams with people in the period, highest average first (an unscored team last; the bar chart skips it).</summary>
	public List<Sfr3TeamMixDto> TeamRanking { get; init; } = [];

	/// <summary>Teams with an average now and in the previous period, biggest gain first.</summary>
	public List<Sfr3TeamDeltaDto> Movers { get; init; } = [];
	public Sfr3TeamMixDto? TopTeam { get; init; }

	/// <summary>The largest movement either way ("Biggest gain" or "Biggest drop" by its sign).</summary>
	public Sfr3TeamDeltaDto? BiggestMove { get; init; }

	/// <summary>One row per team (selected period's average first, then name), a cell for every period.</summary>
	public List<Sfr3HeatmapRowDto> Heatmap { get; init; } = [];
}

public sealed record Sfr3HeatmapRowDto
{
	public string Team { get; init; } = string.Empty;
	public List<Sfr3PeriodScoreDto> Cells { get; init; } = [];
}

// ---- Teams ---------------------------------------------------------------------------------------

/// <summary>Teams tab and the team detail dialog (old <c>TeamsTab.jsx</c>, <c>TeamDetailDialog.jsx</c>).</summary>
public sealed record Sfr3TeamsDto
{
	/// <summary>Every team: highest selected-period average first, teams without one last (by name).</summary>
	public List<Sfr3TeamCardDto> Teams { get; init; } = [];
}

public sealed record Sfr3TeamCardDto
{
	public string Team { get; init; } = string.Empty;

	/// <summary>The selected period's mix (all zero when the team has nobody in it).</summary>
	public Sfr3HealthMixDto Current { get; init; } = new();
	public decimal? PreviousAverage { get; init; }

	/// <summary>Average now minus the previous period's, 1 decimal.</summary>
	public decimal? Delta { get; init; }

	/// <summary>The mix in every period (sparkline, members-by-band chart, average trend); zero when none.</summary>
	public List<Sfr3PeriodMixDto> History { get; init; } = [];

	/// <summary>The selected period's sub-teams, highest average first.</summary>
	public List<Sfr3SubTeamDto> SubTeams { get; init; } = [];
}

public sealed record Sfr3SubTeamDto
{
	/// <summary>"—" when the rows carry none.</summary>
	public string SubTeam { get; init; } = string.Empty;
	public int Members { get; init; }
	public decimal? Average { get; init; }
	public string Band { get; init; } = Sfr3Bands.Grey;
}

// ---- Employees -----------------------------------------------------------------------------------

/// <summary>
/// Employees tab and the employee dialog (old <c>EmployeesTab.jsx</c>, <c>EmployeeDrillDialog.jsx</c>). The full
/// <see cref="Ranking"/> and <see cref="Movers"/> lists are there so a search or team filter filters FIRST and slices
/// after (top 10; first 5 gains; 5 steepest declines), as the old tab did; the sliced lists are the unfiltered view.
/// </summary>
public sealed record Sfr3EmployeesDto
{
	/// <summary>Every person in the Scorecard Aggregate data, by name.</summary>
	public List<Sfr3EmployeeDto> People { get; init; } = [];

	/// <summary>BR-SFR3-003: most consecutive Red periods first, then lowest score.</summary>
	public List<Sfr3WatchlistEntryDto> Watchlist { get; init; } = [];

	/// <summary>Everyone scored in the period, highest first.</summary>
	public List<Sfr3EmployeeRankDto> Ranking { get; init; } = [];
	public List<Sfr3EmployeeRankDto> TopPerformers { get; init; } = [];

	/// <summary>Everyone with a delta, biggest gain first.</summary>
	public List<Sfr3EmployeeRankDto> Movers { get; init; } = [];
	public List<Sfr3EmployeeRankDto> MostImproved { get; init; } = [];

	/// <summary>The 5 most negative deltas, steepest first.</summary>
	public List<Sfr3EmployeeRankDto> SteepestDeclines { get; init; } = [];

	/// <summary>Average (x) against volatility (y) over all months, for people with 2 or more scored months.</summary>
	public List<Sfr3ConsistencyPointDto> ConsistencyMap { get; init; } = [];
}

/// <summary>One person at the selected period.</summary>
public record Sfr3EmployeeRankDto
{
	/// <summary>The identity: the system name trimmed and lower-cased (BR-SFR3-004).</summary>
	public string Key { get; init; } = string.Empty;

	/// <summary>As on the person's latest row.</summary>
	public string Name { get; init; } = string.Empty;

	/// <summary>The person's latest team.</summary>
	public string Team { get; init; } = string.Empty;
	public decimal? Score { get; init; }
	public string Band { get; init; } = Sfr3Bands.Grey;

	/// <summary>Score minus the last earlier period with a score, 1 decimal.</summary>
	public decimal? Delta { get; init; }

	/// <summary>Consecutive Red periods ending at the selected one; a period without a row breaks it.</summary>
	public int ConsecutiveRed { get; init; }
}

public sealed record Sfr3WatchlistEntryDto : Sfr3EmployeeRankDto
{
	/// <summary>Every trigger that fired (ruling R10), in the order Red, RedStreak, Drop.</summary>
	public List<Sfr3WatchTriggerDto> Triggers { get; init; } = [];
}

/// <summary>A watchlist trigger: <see cref="Sfr3WatchTriggers"/> code and its label.</summary>
public sealed record Sfr3WatchTriggerDto(string Code, string Label);

public sealed record Sfr3EmployeeDto : Sfr3EmployeeRankDto
{
	public int? EmployeeId { get; init; }
	public string? SubTeam { get; init; }

	/// <summary>Rank among the people of <see cref="Sfr3EmployeeRankDto.Team"/> scored in the period; null when unscored.</summary>
	public int? TeamRank { get; init; }
	public int? TeamScoredCount { get; init; }

	/// <summary>Lifetime mean and population standard deviation of the MONTHLY scores, 1 decimal (grain-independent).</summary>
	public decimal? Mean { get; init; }
	public decimal? Volatility { get; init; }
	public int MonthsTracked { get; init; }
	public int ScoredMonths { get; init; }

	/// <summary>The periods the person has a row in (Score null = a row without a score); no entry = no row.</summary>
	public List<Sfr3PeriodScoreDto> History { get; init; } = [];
}

public sealed record Sfr3ConsistencyPointDto
{
	public string Key { get; init; } = string.Empty;
	public string Name { get; init; } = string.Empty;
	public string Team { get; init; } = string.Empty;
	public decimal Mean { get; init; }
	public decimal Volatility { get; init; }

	/// <summary>The band in the selected period (Grey when no row).</summary>
	public string Band { get; init; } = Sfr3Bands.Grey;
}

// ---- Trends --------------------------------------------------------------------------------------

/// <summary>Trends tab (old <c>TrendsTab.jsx</c>): full-history charts; only the comparison and cohort order use the period.</summary>
public sealed record Sfr3TrendsDto
{
	public List<Sfr3PeriodScoreDto> OrganisationTrend { get; init; } = [];

	/// <summary>Every team (alphabetical), its average in every period.</summary>
	public List<Sfr3TeamTrajectoryDto> TeamTrajectories { get; init; } = [];

	/// <summary>Every team now against the previous period; null when there is no previous period.</summary>
	public Sfr3PeriodComparisonDto? PeriodOverPeriod { get; init; }

	/// <summary>The first watchlist entry's team, else the first team (old <c>TrendsTab.jsx:62-66</c>).</summary>
	public string? DefaultCohortTeam { get; init; }

	/// <summary>Red-streak cohort per team: members by selected-period score (highest first, unscored last), every period.</summary>
	public List<Sfr3CohortDto> Cohorts { get; init; } = [];
}

public sealed record Sfr3TeamTrajectoryDto
{
	public string Team { get; init; } = string.Empty;

	/// <summary>The team's latest non-null average (the client keeps colours for the top five teams by it).</summary>
	public decimal? LatestAverage { get; init; }
	public List<Sfr3PeriodScoreDto> Points { get; init; } = [];
}

public sealed record Sfr3PeriodComparisonDto
{
	public string Period { get; init; } = string.Empty;
	public string PreviousPeriod { get; init; } = string.Empty;
	public List<Sfr3TeamComparisonDto> Teams { get; init; } = [];
}

public sealed record Sfr3TeamComparisonDto
{
	public string Team { get; init; } = string.Empty;
	public decimal? PreviousAverage { get; init; }
	public decimal? Average { get; init; }
}

public sealed record Sfr3CohortDto
{
	public string Team { get; init; } = string.Empty;
	public List<Sfr3CohortMemberDto> Members { get; init; } = [];
}

public sealed record Sfr3CohortMemberDto
{
	public string Key { get; init; } = string.Empty;
	public string Name { get; init; } = string.Empty;

	/// <summary>A cell for every period (Score null, Grey when no row).</summary>
	public List<Sfr3PeriodScoreDto> Cells { get; init; } = [];
}

// ---- Deep Dives ----------------------------------------------------------------------------------

/// <summary>
/// Deep Dives tab (old <c>DeepDivesTab.jsx</c>): KPIs DERIVED FROM THE NOTES of Performance Metric rows ("PPH: 12.0 |
/// Quality: 100%"), not part of the SFR3 score (ruling R14, open question (bh)). Full history at the grain; not scoped
/// to the selected period.
/// </summary>
public sealed record Sfr3DeepDivesDto
{
	/// <summary>Always <see cref="Sfr3NotesKpis.Source"/> ("Notes").</summary>
	public string Source { get; init; } = Sfr3NotesKpis.Source;

	/// <summary>The label the tab shows.</summary>
	public string SourceNote { get; init; } = Sfr3NotesKpis.SourceNote;

	/// <summary>Scorecard teams, and how many of them have Notes KPIs ("N of M teams listed").</summary>
	public int ScorecardTeamCount { get; init; }
	public int CoveredTeamCount { get; init; }

	/// <summary>Teams whose Notes parse into numeric KPIs, alphabetical.</summary>
	public List<Sfr3KpiTeamDto> Teams { get; init; } = [];
}

public sealed record Sfr3KpiTeamDto
{
	public string Team { get; init; } = string.Empty;

	/// <summary>The label reported most often by the team (ties by name).</summary>
	public string PrimaryKpi { get; init; } = string.Empty;

	/// <summary>The team's metric periods, oldest first.</summary>
	public List<Sfr3PeriodLabelDto> Periods { get; init; } = [];

	/// <summary>Primary first, then by name; each with its value per period and its latest value.</summary>
	public List<Sfr3KpiSeriesDto> Kpis { get; init; } = [];

	/// <summary>The member table's columns: every member label, primary first, then by name.</summary>
	public List<string> MemberLabels { get; init; } = [];

	/// <summary>Members (by their latest metric row's team) at their latest metric period; primary KPI highest first.</summary>
	public List<Sfr3KpiMemberDto> Members { get; init; } = [];
}

public sealed record Sfr3KpiSeriesDto
{
	public string Label { get; init; } = string.Empty;
	public decimal? Latest { get; init; }
	public List<Sfr3KpiPointDto> Points { get; init; } = [];
}

public sealed record Sfr3KpiPointDto(string Period, decimal Value);

public sealed record Sfr3KpiMemberDto
{
	public string Key { get; init; } = string.Empty;
	public string Name { get; init; } = string.Empty;
	public string Period { get; init; } = string.Empty;
	public string PeriodLabel { get; init; } = string.Empty;

	/// <summary>True when the person also has Scorecard Aggregate rows (the employee dialog can open).</summary>
	public bool HasScoreHistory { get; init; }
	public List<Sfr3KpiValueDto> Values { get; init; } = [];
}

public sealed record Sfr3KpiValueDto(string Label, decimal Value);
