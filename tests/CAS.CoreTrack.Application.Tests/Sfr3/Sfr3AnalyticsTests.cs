using System.Globalization;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;
using static CAS.CoreTrack.Application.Features.Sfr3.Sfr3Bands;
using static CAS.CoreTrack.Application.Features.Sfr3.Sfr3WatchTriggers;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>
/// The pure dashboard read model (ruling R7): bands (BR-SFR3-002), the watchlist (BR-SFR3-003), periods, coverage and the
/// sections. No database.
/// </summary>
public sealed class Sfr3AnalyticsTests
{
	private static readonly DateOnly Today = new(2026, 12, 15);
	private int _nextId;

	/// <summary>A current Scorecard Aggregate row (ids ascend in creation order, like uploads).</summary>
	private ScorecardAggregate Agg(string name, string month, decimal? score, string team = "Alpha", string? subTeam = "A1",
		string? color = null, int? employeeId = null, bool current = true, string cadence = "Monthly") => new()
	{
		AggregateId = ++_nextId,
		SystemName = name,
		Month = DateOnly.Parse(month, CultureInfo.InvariantCulture),
		PerformanceScore = score,
		Team = team,
		SubTeam = subTeam,
		Color = color,
		EmployeeId = employeeId,
		IsCurrent = current,
		ScorecardCadence = cadence
	};

	private PerformanceMetric Metric(string name, string start, string? notes, string cadence = "Weekly", string team = "Alpha",
		int? employeeId = null, bool current = true) => new()
	{
		MetricId = ++_nextId,
		SystemName = name,
		StartOfPeriod = DateOnly.Parse(start, CultureInfo.InvariantCulture),
		Notes = notes,
		Cadence = cadence,
		Team = team,
		EmployeeId = employeeId,
		IsCurrent = current
	};

	private static Sfr3DashboardDto Build(Sfr3Grain grain, string? period, params ScorecardAggregate[] rows) =>
		Sfr3Analytics.Build(rows, [], grain, period, Today);

	private static Sfr3DashboardDto Month(string period, params ScorecardAggregate[] rows) => Build(Sfr3Grain.Month, period, rows);

	private static Sfr3WatchlistEntryDto? Listed(Sfr3DashboardDto dashboard, string name) =>
		dashboard.Employees.Watchlist.SingleOrDefault(w => w.Name == name);

	private static string[] TriggersOf(Sfr3DashboardDto dashboard, string name) =>
		Listed(dashboard, name)?.Triggers.Select(t => t.Code).ToArray() ?? [];

	// ---- BR-SFR3-002: bands ------------------------------------------------------------------------

	[Theory]
	[InlineData("80", Green)]
	[InlineData("79.99", Yellow)]
	[InlineData("79.999", Yellow)] // DECIMAL(6,3) as stored, never rounded up to 80 first
	[InlineData("60", Yellow)]
	[InlineData("59.99", Red)]
	[InlineData("0", Red)]
	[InlineData(null, Grey)]
	public void BR_SFR3_002_bands(string? score, string band)
	{
		var value = score is null ? (decimal?)null : decimal.Parse(score, CultureInfo.InvariantCulture);

		Assert.Equal(band, Sfr3Analytics.BandOf(value));

		// The same boundary on an imported row at month grain: the person's band in the period.
		var person = Month("2026-06", Agg("Jane Doe", "2026-06-01", value)).Employees.People.Single();
		Assert.Equal((value, band), (person.Score, person.Band));
	}

	[Fact]
	public void BR_SFR3_002_the_imported_color_never_overrides_the_score()
	{
		var dashboard = Month("2026-06",
			Agg("Low Green", "2026-06-01", 55m, color: "green"),
			Agg("High Red", "2026-06-01", 85m, color: "red"),
			Agg("No Score", "2026-06-01", null, color: "green"));

		var bands = dashboard.Employees.People.ToDictionary(p => p.Name, p => p.Band);
		Assert.Equal(Red, bands["Low Green"]);
		Assert.Equal(Green, bands["High Red"]);
		Assert.Equal(Grey, bands["No Score"]);
		Assert.Equal((1, 1, 0, 1), (dashboard.Overview.Organisation.Green, dashboard.Overview.Organisation.Red,
			dashboard.Overview.Organisation.Yellow, dashboard.Overview.Organisation.Grey));
	}

	[Fact]
	public void BR_SFR3_002_a_quarter_bands_the_one_decimal_average_of_its_months()
	{
		var dashboard = Build(Sfr3Grain.Quarter, "2026-Q2",
			Agg("Jane Doe", "2026-04-01", 85m, color: "green"),
			Agg("Jane Doe", "2026-05-01", 70m, color: "red"),
			Agg("Jane Doe", "2026-06-01", 62m, color: "green"));

		var jane = dashboard.Employees.People.Single();
		Assert.Equal((72.3m, Yellow), (jane.Score, jane.Band));
		// One person in the quarter, not three person-months.
		Assert.Equal((1, 1), (dashboard.Overview.Organisation.Members, dashboard.Overview.Organisation.Yellow));
	}

	[Fact]
	public void BR_SFR3_002_a_period_average_is_rounded_to_one_decimal_but_a_single_month_keeps_its_value()
	{
		// 79.95 and 79.97 average 79.96, which reads 80.0 and is Green (old round1, open question (bd)).
		var averaged = Build(Sfr3Grain.Quarter, "2026-Q2",
			Agg("Two Months", "2026-04-01", 79.95m), Agg("Two Months", "2026-05-01", 79.97m),
			Agg("One Month", "2026-04-01", 79.96m));

		var people = averaged.Employees.People.ToDictionary(p => p.Name);
		Assert.Equal((80.0m, Green), (people["Two Months"].Score, people["Two Months"].Band));
		Assert.Equal((79.96m, Yellow), (people["One Month"].Score, people["One Month"].Band));
	}

	// ---- BR-SFR3-003: watchlist --------------------------------------------------------------------

	[Fact]
	public void BR_SFR3_003_watchlist()
	{
		var dashboard = Month("2026-06",
			// Trigger 1 only: Red in June, nothing before.
			Agg("Red Now", "2026-06-01", 55m),
			// Triggers 1 and 2: Red in May and June, no drop.
			Agg("Two Reds", "2026-05-01", 50m), Agg("Two Reds", "2026-06-01", 52m),
			// Trigger 3 only: 80 -> 70 is -10.0 exactly, and 70 is Yellow.
			Agg("Drop Ten", "2026-05-01", 80m), Agg("Drop Ten", "2026-06-01", 70m),
			// Not listed: 80 -> 70.1 is -9.9.
			Agg("Drop Nine", "2026-05-01", 80m), Agg("Drop Nine", "2026-06-01", 70.1m),
			// Triggers 1 and 3 together (ruling R10): Red now and 75 -> 58 is -17.0.
			Agg("Red And Drop", "2026-05-01", 75m), Agg("Red And Drop", "2026-06-01", 58m),
			// Yellow with a drop of 12: the drop only.
			Agg("Yellow Drop", "2026-05-01", 80m), Agg("Yellow Drop", "2026-06-01", 68m),
			// Not listed: steady Green.
			Agg("Steady", "2026-05-01", 90m), Agg("Steady", "2026-06-01", 91m));

		Assert.Equal([RedNow], TriggersOf(dashboard, "Red Now"));
		Assert.Equal([RedNow, RedStreak], TriggersOf(dashboard, "Two Reds"));
		Assert.Equal(2, Listed(dashboard, "Two Reds")!.ConsecutiveRed);
		Assert.Equal([Drop], TriggersOf(dashboard, "Drop Ten"));
		Assert.Equal(-10.0m, Listed(dashboard, "Drop Ten")!.Delta);
		Assert.Null(Listed(dashboard, "Drop Nine"));
		Assert.Equal(-9.9m, dashboard.Employees.People.Single(p => p.Name == "Drop Nine").Delta);
		Assert.Equal([RedNow, Drop], TriggersOf(dashboard, "Red And Drop"));
		Assert.Equal(-17.0m, Listed(dashboard, "Red And Drop")!.Delta);
		Assert.Equal([Drop], TriggersOf(dashboard, "Yellow Drop"));
		Assert.Null(Listed(dashboard, "Steady"));

		// Listed once each, with labels; the streak first, then the lowest score.
		Assert.Equal(["Two Reds", "Red Now", "Red And Drop", "Yellow Drop", "Drop Ten"],
			dashboard.Employees.Watchlist.Select(w => w.Name));
		Assert.Equal(["Red now", "Drop of 10 or more"],
			Listed(dashboard, "Red And Drop")!.Triggers.Select(t => t.Label));
		Assert.Equal("2 or more Red periods", Listed(dashboard, "Two Reds")!.Triggers[1].Label);
	}

	[Fact]
	public void BR_SFR3_003_the_drop_compares_with_the_last_earlier_period_that_has_a_score()
	{
		var dashboard = Month("2026-06",
			Agg("Gap Score", "2026-04-01", 82m), Agg("Gap Score", "2026-05-01", null), Agg("Gap Score", "2026-06-01", 71m));

		var entry = Listed(dashboard, "Gap Score");
		Assert.NotNull(entry);
		Assert.Equal(-11.0m, entry.Delta);
		Assert.Equal([Drop], entry.Triggers.Select(t => t.Code));
	}

	[Fact]
	public void BR_SFR3_003_a_period_without_a_row_breaks_the_red_streak()
	{
		var dashboard = Month("2026-06",
			Agg("Gap Red", "2026-04-01", 50m), Agg("Gap Red", "2026-06-01", 50m),
			Agg("Recovered", "2026-04-01", 50m), Agg("Recovered", "2026-05-01", 55m), Agg("Recovered", "2026-06-01", 65m),
			Agg("Others", "2026-05-01", 90m)); // May is a period because others have data

		var gap = Listed(dashboard, "Gap Red");
		Assert.NotNull(gap);
		Assert.Equal(1, gap.ConsecutiveRed);
		Assert.Equal([RedNow], gap.Triggers.Select(t => t.Code));
		Assert.Null(Listed(dashboard, "Recovered")); // Yellow 65, +10 against May
	}

	[Fact]
	public void BR_SFR3_003_someone_with_no_row_in_the_period_is_not_listed()
	{
		var dashboard = Month("2026-06",
			Agg("Red In May", "2026-05-01", 40m), Agg("Red In May", "2026-04-01", 45m),
			Agg("Others", "2026-06-01", 90m));

		Assert.Null(Listed(dashboard, "Red In May"));
	}

	[Fact]
	public void BR_SFR3_003_longer_streaks_first_then_the_lower_score()
	{
		var dashboard = Month("2026-06",
			Agg("Two Low", "2026-05-01", 40m), Agg("Two Low", "2026-06-01", 30m),
			Agg("Three", "2026-04-01", 50m), Agg("Three", "2026-05-01", 50m), Agg("Three", "2026-06-01", 55m),
			Agg("Two High", "2026-05-01", 40m), Agg("Two High", "2026-06-01", 45m));

		Assert.Equal(["Three", "Two Low", "Two High"], dashboard.Employees.Watchlist.Select(w => w.Name));
		Assert.Equal([3, 2, 2], dashboard.Employees.Watchlist.Select(w => w.ConsecutiveRed));
	}

	[Fact]
	public void BR_SFR3_003_quarter_grain_counts_red_quarters_from_their_averages()
	{
		var dashboard = Build(Sfr3Grain.Quarter, "2026-Q2",
			Agg("Red Quarters", "2026-01-01", 50m), Agg("Red Quarters", "2026-02-01", 62m), // Q1 56.0
			Agg("Red Quarters", "2026-04-01", 58m), Agg("Red Quarters", "2026-06-01", 59m), // Q2 58.5
			Agg("One Red Month", "2026-04-01", 50m), Agg("One Red Month", "2026-05-01", 75m)); // Q2 62.5, Yellow

		var entry = Listed(dashboard, "Red Quarters");
		Assert.NotNull(entry);
		Assert.Equal((58.5m, 2, 2.5m), (entry.Score!.Value, entry.ConsecutiveRed, entry.Delta!.Value));
		Assert.Equal([RedNow, RedStreak], entry.Triggers.Select(t => t.Code));
		Assert.Null(Listed(dashboard, "One Red Month"));
	}

	[Fact]
	public void BR_SFR3_003_the_streak_trigger_never_adds_anyone_the_red_trigger_has_not()
	{
		var dashboard = Build(Sfr3Grain.Year, "2026",
			Agg("Red Years", "2025-06-01", 50m), Agg("Red Years", "2026-06-01", 50m),
			Agg("Year Drop", "2025-06-01", 90m), Agg("Year Drop", "2026-03-01", 70m), Agg("Year Drop", "2026-06-01", 80m)); // 75.0

		Assert.All(dashboard.Employees.Watchlist, w =>
			Assert.True(!w.Triggers.Any(t => t.Code == RedStreak) || w.Triggers.Any(t => t.Code == RedNow)));
		Assert.Equal([RedNow, RedStreak], TriggersOf(dashboard, "Red Years"));
		Assert.Equal([Drop], TriggersOf(dashboard, "Year Drop"));
		Assert.Equal(-15.0m, Listed(dashboard, "Year Drop")!.Delta);
	}

	// ---- periods and coverage ----------------------------------------------------------------------

	[Fact]
	public void A_partial_quarter_says_how_many_months_have_data()
	{
		var dashboard = Build(Sfr3Grain.Quarter, "2026-Q2",
			Agg("Jane Doe", "2026-01-01", 80m), Agg("Jane Doe", "2026-02-01", 80m), Agg("Jane Doe", "2026-03-01", 80m),
			Agg("Jane Doe", "2026-06-01", 70m));

		Assert.Equal(("2026-Q2", "Q2 2026"), (dashboard.Period, dashboard.PeriodLabel));
		Assert.Equal(("2026-Q1", "Q1 2026"), (dashboard.PreviousPeriod, dashboard.PreviousPeriodLabel));
		Assert.Equal(new Sfr3CoverageDto { MonthsWithData = 1, MonthsInPeriod = 3, IsPartial = true, Note = "1 of 3 months" },
			dashboard.Coverage);
		Assert.Equal(["2026-Q1", "2026-Q2"], dashboard.Periods.Select(p => p.Key));
		Assert.Equal(["Q1", "Q2"], dashboard.Periods.Select(p => p.ShortLabel));
		Assert.Equal((false, null, "2026-03"), (dashboard.Periods[0].Coverage.IsPartial, dashboard.Periods[0].Coverage.Note,
			dashboard.Periods[0].LastMonthWithData));
		Assert.Equal("2026-06", dashboard.Periods[1].LastMonthWithData);
	}

	[Fact]
	public void A_year_with_some_months_says_n_of_12_and_a_month_is_never_partial()
	{
		var rows = new[] { Agg("Jane Doe", "2026-01-01", 80m), Agg("Other", "2026-03-01", 70m), Agg("Jane Doe", "2026-03-01", 75m) };

		var year = Build(Sfr3Grain.Year, null, rows);
		Assert.Equal(("2026", "2 of 12 months", 2, 12), (year.Period, year.Coverage!.Note, year.Coverage.MonthsWithData,
			year.Coverage.MonthsInPeriod));

		var month = Build(Sfr3Grain.Month, "2026-03", rows);
		Assert.Equal(("Mar 2026", false, null), (month.PeriodLabel, month.Coverage!.IsPartial, month.Coverage.Note));
		Assert.Equal("Jan 2026 – Mar 2026", month.Summary.Span);
	}

	[Fact]
	public void The_default_period_is_the_latest_with_data_not_after_today_and_an_unknown_period_falls_back_to_it()
	{
		var rows = new[] { Agg("Jane Doe", "2026-10-01", 80m), Agg("Jane Doe", "2026-11-01", 70m), Agg("Typo", "2027-11-01", 70m) };

		Assert.Equal("2026-11", Build(Sfr3Grain.Month, null, rows).Period);
		Assert.Equal("2026-11", Build(Sfr3Grain.Month, "2026-07", rows).Period); // no data in July
		Assert.Equal("2026-10", Build(Sfr3Grain.Month, "2026-10", rows).Period);
		Assert.Equal("2027-11", Build(Sfr3Grain.Month, "2027-11", rows).Period); // asked for explicitly
		Assert.Equal("2026-Q4", Build(Sfr3Grain.Quarter, "2026-10", rows).Period); // a month anchors its quarter
		Assert.Null(Build(Sfr3Grain.Month, null).Period);
	}

	[Fact]
	public void BR_SFR3_004_names_differing_only_in_case_and_spacing_are_one_person()
	{
		var dashboard = Month("2026-06", Agg("Jane Doe", "2026-05-01", 80m), Agg("  JANE DOE ", "2026-06-01", 60m));

		var jane = Assert.Single(dashboard.Employees.People);
		Assert.Equal(("jane doe", "JANE DOE", -20.0m), (jane.Key, jane.Name, jane.Delta!.Value));
	}

	[Fact]
	public void BR_SFR3_005_only_current_rows_count()
	{
		var dashboard = Month("2026-06", Agg("Jane Doe", "2026-06-01", 70m, current: false), Agg("Jane Doe", "2026-06-01", 82m));

		Assert.Equal(82m, Assert.Single(dashboard.Employees.People).Score);
		Assert.Equal(1, dashboard.Summary.ScorecardRowCount);
	}

	[Fact]
	public void Two_cadences_for_one_person_and_month_count_once_the_latest_upload_winning()
	{
		// Old dedupe on name + month (utils/analytics.js:189-209), open question (bf).
		var dashboard = Month("2026-06", Agg("Jane Doe", "2026-06-01", 70m, cadence: "Monthly"),
			Agg("Jane Doe", "2026-06-01", 90m, cadence: "Quarterly"));

		Assert.Equal(90m, Assert.Single(dashboard.Employees.People).Score);
		Assert.Equal(1, dashboard.Overview.Organisation.Members);
	}

	// ---- sections ----------------------------------------------------------------------------------

	[Fact]
	public void Overview_and_teams_rank_teams_by_their_period_average()
	{
		var dashboard = Month("2026-06",
			Agg("A One", "2026-05-01", 70m, team: "Alpha"), Agg("A One", "2026-06-01", 90m, team: "Alpha", subTeam: "A1"),
			Agg("A Two", "2026-06-01", 81m, team: "Alpha", subTeam: "A2"),
			Agg("B One", "2026-05-01", 80m, team: "Bravo"), Agg("B One", "2026-06-01", 50m, team: "Bravo"),
			Agg("C One", "2026-06-01", null, team: "Charlie"));

		var overview = dashboard.Overview;
		Assert.Equal((4, 3, 73.7m, Yellow), (overview.Organisation.Members, overview.Organisation.Scored,
			overview.Organisation.Average!.Value, overview.Organisation.Band));
		Assert.Equal(75.0m, overview.PreviousOrganisation!.Average);
		Assert.Equal(-1.3m, overview.OrganisationDelta);
		Assert.Equal(["Alpha", "Bravo", "Charlie"], overview.TeamRanking.Select(t => t.Team));
		Assert.Equal((85.5m, Green), (overview.TeamRanking[0].Average!.Value, overview.TeamRanking[0].Band));
		Assert.Equal("Alpha", overview.TopTeam!.Team);
		Assert.Equal([("Alpha", 15.5m), ("Bravo", -30.0m)], overview.Movers.Select(m => (m.Team, m.Delta)));
		Assert.Equal(("Bravo", -30.0m), (overview.BiggestMove!.Team, overview.BiggestMove.Delta));
		Assert.Equal([(70.0m, Yellow), (85.5m, Green)],
			overview.Heatmap[0].Cells.Select(c => (c.Score!.Value, c.Band)));
		Assert.Equal([null, null], overview.Heatmap.Single(h => h.Team == "Charlie").Cells.Select(c => c.Score));

		var alpha = dashboard.Teams.Teams[0];
		Assert.Equal(("Alpha", 2, 70.0m, 15.5m), (alpha.Team, alpha.Current.Members, alpha.PreviousAverage!.Value, alpha.Delta!.Value));
		Assert.Equal([("A1", 90m), ("A2", 81m)], alpha.SubTeams.Select(s => (s.SubTeam, s.Average!.Value)));
		Assert.Equal(["2026-05", "2026-06"], alpha.History.Select(h => h.Period));
		Assert.Equal("Charlie", dashboard.Teams.Teams[^1].Team);
	}

	[Fact]
	public void Employees_rank_move_and_carry_lifetime_stats()
	{
		var dashboard = Month("2026-06",
			Agg("Up", "2026-05-01", 60m), Agg("Up", "2026-06-01", 80m),
			Agg("Down", "2026-05-01", 90m), Agg("Down", "2026-06-01", 85m),
			Agg("New", "2026-06-01", 70m));

		var employees = dashboard.Employees;
		Assert.Equal(["Down", "Up", "New"], employees.Ranking.Select(r => r.Name));
		Assert.Equal(["Up", "Down"], employees.Movers.Select(r => r.Name));
		Assert.Equal(["Up"], employees.MostImproved.Select(r => r.Name));
		Assert.Equal(["Down"], employees.SteepestDeclines.Select(r => r.Name));

		var up = employees.People.Single(p => p.Name == "Up");
		Assert.Equal((70.0m, 10.0m, 2, 2, 2, 3), (up.Mean!.Value, up.Volatility!.Value, up.MonthsTracked, up.TeamRank!.Value,
			up.ScoredMonths, up.TeamScoredCount!.Value));
		Assert.Equal(["Down", "Up"], employees.ConsistencyMap.Select(p => p.Name).Order());
	}

	[Fact]
	public void Trends_hold_every_period_and_the_cohort_follows_the_watchlist()
	{
		var dashboard = Month("2026-06",
			Agg("Alpha Red", "2026-06-01", 40m, team: "Alpha"),
			Agg("Bravo Red", "2026-05-01", 40m, team: "Bravo"), Agg("Bravo Red", "2026-06-01", 45m, team: "Bravo"),
			Agg("Bravo Good", "2026-06-01", 95m, team: "Bravo"));

		var trends = dashboard.Trends;
		Assert.Equal("Bravo", trends.DefaultCohortTeam); // the 2-period streak leads the watchlist
		Assert.Equal(["2026-05", "2026-06"], trends.OrganisationTrend.Select(p => p.Period));
		Assert.Equal(["Alpha", "Bravo"], trends.TeamTrajectories.Select(t => t.Team));
		Assert.Equal(70.0m, trends.TeamTrajectories[1].LatestAverage);
		Assert.Equal(("2026-05", "2026-06"), (trends.PeriodOverPeriod!.PreviousPeriod, trends.PeriodOverPeriod.Period));
		Assert.Equal(["Bravo Good", "Bravo Red"], trends.Cohorts.Single(c => c.Team == "Bravo").Members.Select(m => m.Name));
		Assert.Equal([((decimal?)null, Grey), (95m, Green)],
			trends.Cohorts.Single(c => c.Team == "Bravo").Members[0].Cells.Select(c => (c.Score, c.Band)));
		Assert.Equal([((decimal?)40m, Red), (45m, Red)],
			trends.Cohorts.Single(c => c.Team == "Bravo").Members[1].Cells.Select(c => (c.Score, c.Band)));
	}

	// ---- Deep Dives: KPIs derived from Notes (ruling R14) -------------------------------------------

	[Fact]
	public void Deep_dives_read_numeric_key_value_pairs_from_the_notes()
	{
		var metrics = new[]
		{
			Metric("Jane Doe", "2026-06-01", "PPH: 12.0 | Quality: 100% | Points: 3,531 | Late: 15 mins on 6/2", cadence: "Weekly"),
			Metric("Jane Doe", "2026-06-08", "PPH: 14.0; Quality: 90%", cadence: "Weekly"),
			Metric("Jane Doe", "2026-05-01", "PPH: 10", cadence: "Monthly"),
			Metric("Jane Doe", "2026-05-04", "PPH: 99", cadence: "Weekly"), // a Monthly row wins over Weekly in its month
			Metric("Free Text", "2026-06-01", "Was on leave", team: "Bravo"),
			Metric("Old Copy", "2026-06-01", "PPH: 1", current: false)
		};

		var dashboard = Sfr3Analytics.Build([Agg("Jane Doe", "2026-06-01", 80m)], metrics, Sfr3Grain.Month, null, Today);

		var deep = dashboard.DeepDives;
		Assert.Equal(("Notes", 1, 1), (deep.Source, deep.ScorecardTeamCount, deep.CoveredTeamCount));
		var alpha = Assert.Single(deep.Teams);
		Assert.Equal(("Alpha", "PPH"), (alpha.Team, alpha.PrimaryKpi));
		Assert.Equal(["PPH", "Points", "Quality"], alpha.Kpis.Select(k => k.Label));
		Assert.Equal([("2026-05", 10m), ("2026-06", 13.0m)], alpha.Kpis[0].Points.Select(p => (p.Period, p.Value)));
		Assert.Equal((13.0m, 3531m, 95.0m), (alpha.Kpis[0].Latest!.Value, alpha.Kpis[1].Latest!.Value, alpha.Kpis[2].Latest!.Value));

		var jane = Assert.Single(alpha.Members);
		Assert.Equal(("jane doe", "2026-06", "Jun 2026", true), (jane.Key, jane.Period, jane.PeriodLabel, jane.HasScoreHistory));
		Assert.Equal(["PPH", "Points", "Quality"], alpha.MemberLabels);
		Assert.Equal([("PPH", 13.0m), ("Quality", 95.0m), ("Points", 3531m)], jane.Values.Select(v => (v.Label, v.Value)));
	}

	[Fact]
	public void Deep_dives_ignore_values_of_a_trillion_or_more_so_concatenated_ids_cannot_break_the_dashboard()
	{
		// "Tickets: 4512345, 4512346, ..." loses its commas and spaces and reads as one 28-digit number; summed over a few
		// rows it overflowed decimal and the dashboard answered 500 for everyone. A value near decimal's maximum likewise.
		var tickets = "Tickets: " + string.Join(", ", Enumerable.Range(4_512_345, 4)) + " | PPH: 12";
		var metrics = Enumerable.Range(0, 40).Select(i => Metric($"Person {i}", "2026-06-01", tickets)).ToList();
		metrics.Add(Metric("Huge", "2026-06-01", "Big: 79228162514264337593543950335 | Trillion: 1000000000000 | Under: 999999999999.5"));

		var dashboard = Sfr3Analytics.Build([Agg("Person 0", "2026-06-01", 80m)], metrics, Sfr3Grain.Month, null, Today);

		var alpha = Assert.Single(dashboard.DeepDives.Teams);
		Assert.Equal(["PPH", "Under"], alpha.Kpis.Select(k => k.Label));
		Assert.Equal(12m, alpha.Kpis[0].Latest);
		Assert.Equal(999_999_999_999.5m, alpha.Kpis[1].Latest); // 12 integer digits: still a KPI
	}

	[Fact]
	public void Round1_rounds_half_up_and_never_overflows()
	{
		Assert.Equal(72.4m, Sfr3Analytics.Round1(72.35m));
		Assert.Equal(-10.0m, Sfr3Analytics.Round1(-10.05m));
		Assert.Equal(-9.9m, Sfr3Analytics.Round1(-9.95m));
		Assert.Equal(decimal.MaxValue, Sfr3Analytics.Round1(decimal.MaxValue));
		Assert.Equal(decimal.MinValue, Sfr3Analytics.Round1(decimal.MinValue));
	}

	[Fact]
	public void Notes_kpi_parsing_stays_linear_on_a_long_note_with_a_long_space_run()
	{
		// The old pair pattern ended "(.+?)\s*$", which backtracked quadratically over a long run of spaces inside the
		// value (about 0.7 s for one 32,767-character note, re-parsed on every dashboard request).
		var note = "Key: 1" + new string(' ', 32_000) + "x";
		var clock = System.Diagnostics.Stopwatch.StartNew();
		for (var i = 0; i < 5; i++) Assert.Empty(Sfr3NotesKpis.Parse(note));
		clock.Stop();

		Assert.True(clock.ElapsedMilliseconds < 1_000, $"5 long notes took {clock.ElapsedMilliseconds} ms");
		Assert.Equal([("PPH", 12.5m)], Sfr3NotesKpis.Parse("  PPH :   12.5   "));
	}
}
