namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The period-scoped sections of the SFR3 dashboard (Overview, Teams, Employees, Trends), built from the model and the
/// selected period by <see cref="Sfr3Analytics.Build"/>. Pure. Old sources: <c>utils/analytics.js</c>
/// (<c>selectPeriodView</c>, <c>:626-732</c>) and the tabs under <c>components/analytics/tabs/</c> and <c>dialogs/</c> of
/// <c>cas.opsportal.web.client/src/features/sfr3</c>.
/// </summary>
internal static class Sfr3DashboardSections
{
	/// <summary>Employees tab list sizes (old <c>analytics.js:686-691</c>, <c>EmployeesTab.jsx:164-176</c>).</summary>
	public const int TopPerformerCount = 10, MoverCount = 5;

	// ---- Overview (OverviewTab.jsx) ----------------------------------------------------------------------

	public static Sfr3OverviewDto Overview(Sfr3Model model, Sfr3PeriodView view)
	{
		var organisation = model.Organisation.GetValueOrDefault(view.Key);
		var previous = view.PreviousKey is { } previousKey ? model.Organisation.GetValueOrDefault(previousKey) : null;
		var ranking = TeamRanking(model, view.Key);
		var movers = TeamMovers(model, view);

		return new Sfr3OverviewDto
		{
			Organisation = Mix<Sfr3HealthMixDto>(organisation),
			PreviousOrganisation = previous is null ? null : Mix<Sfr3HealthMixDto>(previous),
			// analytics.js:715-718
			OrganisationDelta = organisation?.Average is { } now && previous?.Average is { } before ? Sfr3Analytics.Round1(now - before) : null,
			OrganisationTrend = OrganisationTrend(model),
			TeamRanking = ranking,
			Movers = movers,
			// analytics.js:703-704: the best team with an average.
			TopTeam = ranking.FirstOrDefault(r => r.Average is not null),
			// analytics.js:705-708: the largest movement either way; the first one wins a tie.
			BiggestMove = movers.Count == 0 ? null : movers.Aggregate((a, b) => Math.Abs(b.Delta) > Math.Abs(a.Delta) ? b : a),
			// OverviewTab.jsx:21-46: teams by the selected period's average (none = -1), then name.
			Heatmap = model.Teams
				.OrderByDescending(t => TeamAverage(model, t, view.Key) ?? -1m)
				.ThenBy(t => t, Sfr3Analytics.NameOrder)
				.Select(t => new Sfr3HeatmapRowDto { Team = t, Cells = TeamPoints(model, t) })
				.ToList()
		};
	}

	/// <summary>
	/// analytics.js:637-645: teams with people in the period, by average (none = -1) highest first; the team band is the
	/// band of the 1-decimal average (<c>:641</c>).
	/// </summary>
	private static List<Sfr3TeamMixDto> TeamRanking(Sfr3Model model, string periodKey) =>
		model.Teams
			.Select(team => (team, bucket: TeamBucket(model, team, periodKey)))
			.Where(t => t.bucket is not null)
			.OrderByDescending(t => t.bucket!.Average ?? -1m)
			.ThenBy(t => t.team, Sfr3Analytics.NameOrder)
			.Select(t => Mix<Sfr3TeamMixDto>(t.bucket) with { Team = t.team })
			.ToList();

	/// <summary>analytics.js:647-656: teams with an average now and before, delta 1 decimal, biggest gain first.</summary>
	private static List<Sfr3TeamDeltaDto> TeamMovers(Sfr3Model model, Sfr3PeriodView view) =>
		view.PreviousKey is not { } previousKey ? [] : model.Teams
			.Select(team => (team, now: TeamAverage(model, team, view.Key), before: TeamAverage(model, team, previousKey)))
			.Where(t => t.now is not null && t.before is not null)
			.Select(t => new Sfr3TeamDeltaDto { Team = t.team, Delta = Sfr3Analytics.Round1(t.now!.Value - t.before!.Value) })
			.OrderByDescending(m => m.Delta)
			.ThenBy(m => m.Team, Sfr3Analytics.NameOrder)
			.ToList();

	// ---- Teams (TeamsTab.jsx, TeamDetailDialog.jsx) ----------------------------------------------------------

	public static Sfr3TeamsDto Teams(Sfr3Model model, Sfr3PeriodView view) => new()
	{
		// TeamsTab.jsx:326-336: highest average first, teams without one last, then name.
		Teams = model.Teams
			.OrderBy(t => TeamAverage(model, t, view.Key) is null ? 1 : 0)
			.ThenByDescending(t => TeamAverage(model, t, view.Key))
			.ThenBy(t => t, Sfr3Analytics.NameOrder)
			.Select(team =>
			{
				var now = TeamAverage(model, team, view.Key);
				var before = view.PreviousKey is { } previousKey ? TeamAverage(model, team, previousKey) : null;
				return new Sfr3TeamCardDto
				{
					Team = team,
					Current = Mix<Sfr3HealthMixDto>(TeamBucket(model, team, view.Key)),
					PreviousAverage = before,
					// TeamsTab.jsx:345-347
					Delta = now is not null && before is not null ? Sfr3Analytics.Round1(now.Value - before.Value) : null,
					// TeamDetailDialog.jsx:51-107: the mix in every period (zero when none).
					History = model.Periods.Select(p => Mix<Sfr3PeriodMixDto>(TeamBucket(model, team, p)) with { Period = p }).ToList(),
					// analytics.js:377-389, TeamDetailDialog.jsx:109
					SubTeams = model.SubTeamByPeriod.GetValueOrDefault(team)?.GetValueOrDefault(view.Key) ?? []
				};
			})
			.ToList()
	};

	// ---- Employees (EmployeesTab.jsx, EmployeeDrillDialog.jsx) -----------------------------------------------

	public static Sfr3EmployeesDto Employees(Sfr3Model model, Sfr3PeriodView view)
	{
		var present = view.People.Where(p => p.At.Score is not null).ToList();
		// analytics.js:681: everyone scored, highest first.
		var ranking = present
			.OrderByDescending(p => p.At.Score)
			.ThenBy(p => p.Person.Name, Sfr3Analytics.NameOrder)
			.Select(p => Rank<Sfr3EmployeeRankDto>(p.Person, p.At))
			.ToList();
		// analytics.js:682-684: everyone with a delta, biggest gain first.
		var movers = present
			.Where(p => p.At.Delta is not null)
			.OrderByDescending(p => p.At.Delta)
			.ThenBy(p => p.Person.Name, Sfr3Analytics.NameOrder)
			.Select(p => Rank<Sfr3EmployeeRankDto>(p.Person, p.At))
			.ToList();

		// EmployeeDrillDialog.jsx:258-271: rank among the people of the same (latest) team scored in the period.
		var teamRanks = present
			.GroupBy(p => p.Person.Team, StringComparer.Ordinal)
			.ToDictionary(g => g.Key, g => g
				.OrderByDescending(p => p.At.Score)
				.ThenBy(p => p.Person.Name, Sfr3Analytics.NameOrder)
				.Select(p => p.Person.Key)
				.ToList(), StringComparer.Ordinal);

		return new Sfr3EmployeesDto
		{
			People = view.People
				.OrderBy(p => p.Person.Name, Sfr3Analytics.NameOrder)
				.Select(p =>
				{
					var teamRank = p.At.Score is null ? null : teamRanks[p.Person.Team];
					return Rank<Sfr3EmployeeDto>(p.Person, p.At) with
					{
						EmployeeId = p.Person.EmployeeId,
						SubTeam = string.IsNullOrEmpty(p.Person.SubTeam) ? null : p.Person.SubTeam,
						TeamRank = teamRank is null ? null : teamRank.IndexOf(p.Person.Key) + 1,
						TeamScoredCount = teamRank?.Count,
						Mean = p.Person.Mean,
						Volatility = p.Person.Volatility,
						MonthsTracked = p.Person.MonthsTracked,
						ScoredMonths = p.Person.ScoredMonths,
						History = model.Periods
							.Where(p.Person.Series.ContainsKey)
							.Select(period => Point(period, p.Person.Series[period]))
							.ToList()
					};
				})
				.ToList(),
			Watchlist = Watchlist(view),
			Ranking = ranking,
			TopPerformers = ranking.Take(TopPerformerCount).ToList(),
			Movers = movers,
			MostImproved = movers.Where(m => m.Delta > 0).Take(MoverCount).ToList(),
			// analytics.js:688-691: the last 5 negative deltas, steepest first.
			SteepestDeclines = movers.Where(m => m.Delta < 0).TakeLast(MoverCount).Reverse().ToList(),
			// analytics.js:693-701: people with 2 or more scored months; the band is the selected period's.
			ConsistencyMap = model.People
				.Where(p => p.ScoredMonths >= 2)
				.OrderBy(p => p.Name, Sfr3Analytics.NameOrder)
				.Select(p => new Sfr3ConsistencyPointDto
				{
					Key = p.Key,
					Name = p.Name,
					Team = p.Team,
					Mean = p.Mean!.Value,
					Volatility = p.Volatility!.Value,
					Band = p.Series.TryGetValue(view.Key, out var point) ? point.Band : Sfr3Bands.Grey
				})
				.ToList()
		};
	}

	/// <summary>
	/// BR-SFR3-003 (old <c>analytics.js:664-676</c>): everyone with a row in the period who is Red now, or Red for 2 or
	/// more consecutive periods ending now, or down 10 or more points against the last earlier scored period. Ruling R10:
	/// each entry lists EVERY trigger that fired. Most consecutive Red periods first, then the lowest score (none last),
	/// then name.
	/// </summary>
	public static List<Sfr3WatchlistEntryDto> Watchlist(Sfr3PeriodView view) =>
		view.People
			.Where(p => p.At.HasRow) // BR-SFR3-003: no row in the period, not listed
			.Select(p => (p.Person, p.At, Triggers: Triggers(p.At)))
			.Where(p => p.Triggers.Count > 0)
			.OrderByDescending(p => p.At.ConsecutiveRed)
			.ThenBy(p => p.At.Score ?? decimal.MaxValue)
			.ThenBy(p => p.Person.Name, Sfr3Analytics.NameOrder)
			.Select(p => Rank<Sfr3WatchlistEntryDto>(p.Person, p.At) with { Triggers = p.Triggers })
			.ToList();

	private static List<Sfr3WatchTriggerDto> Triggers(Sfr3PersonAt at)
	{
		var fired = new List<Sfr3WatchTriggerDto>();
		// BR-SFR3-003 trigger 1: Red in the period.
		if (at.Band == Sfr3Bands.Red) fired.Add(Sfr3WatchTriggers.RedNowTrigger);
		// BR-SFR3-003 trigger 2: 2 or more consecutive Red periods ending at it (so always also trigger 1).
		if (at.ConsecutiveRed >= Sfr3WatchTriggers.RedStreakPeriods) fired.Add(Sfr3WatchTriggers.RedStreakTrigger);
		// BR-SFR3-003 trigger 3: a drop of 10 or more; exactly -10.0 counts.
		if (at.Delta <= Sfr3WatchTriggers.DropPoints) fired.Add(Sfr3WatchTriggers.DropTrigger);
		return fired;
	}

	// ---- Trends (TrendsTab.jsx) ------------------------------------------------------------------------------

	public static Sfr3TrendsDto Trends(Sfr3Model model, Sfr3PeriodView view) => new()
	{
		OrganisationTrend = OrganisationTrend(model),
		TeamTrajectories = model.Teams.Select(team =>
		{
			var points = TeamPoints(model, team);
			return new Sfr3TeamTrajectoryDto
			{
				Team = team,
				// TrendsTab.jsx:20-26
				LatestAverage = points.LastOrDefault(p => p.Score is not null)?.Score,
				Points = points
			};
		}).ToList(),
		// TrendsTab.jsx:117-134
		PeriodOverPeriod = view.PreviousKey is not { } previousKey ? null : new Sfr3PeriodComparisonDto
		{
			Period = view.Key,
			PreviousPeriod = previousKey,
			Teams = model.Teams.Select(team => new Sfr3TeamComparisonDto
			{
				Team = team,
				PreviousAverage = TeamAverage(model, team, previousKey),
				Average = TeamAverage(model, team, view.Key)
			}).ToList()
		},
		// TrendsTab.jsx:62-66: the team of the first watchlist entry, else the first team.
		DefaultCohortTeam = Watchlist(view).FirstOrDefault()?.Team ?? model.Teams.FirstOrDefault(),
		// TrendsTab.jsx:148-184: each team's people (by latest team), selected-period score highest first, unscored last.
		Cohorts = model.Teams.Select(team => new Sfr3CohortDto
		{
			Team = team,
			Members = model.People
				.Where(p => p.Team == team)
				.Select(p => (Person: p, Score: p.Series.TryGetValue(view.Key, out var point) ? point.Score : null))
				.OrderBy(p => p.Score is null ? 1 : 0)
				.ThenByDescending(p => p.Score)
				.ThenBy(p => p.Person.Name, Sfr3Analytics.NameOrder)
				.Select(p => new Sfr3CohortMemberDto
				{
					Key = p.Person.Key,
					Name = p.Person.Name,
					Cells = model.Periods.Select(period => p.Person.Series.TryGetValue(period, out var point)
						? Point(period, point)
						: new Sfr3PeriodScoreDto { Period = period }).ToList()
				})
				.ToList()
		}).ToList()
	};

	// ---- shared ------------------------------------------------------------------------------------------

	/// <summary>The organisation average in every period (analytics.js:633-635, TrendsTab.jsx:84-89).</summary>
	private static List<Sfr3PeriodScoreDto> OrganisationTrend(Sfr3Model model) =>
		model.Periods.Select(p => Average(p, model.Organisation.GetValueOrDefault(p)?.Average)).ToList();

	/// <summary>A team's average in every period (null when it has nobody there).</summary>
	private static List<Sfr3PeriodScoreDto> TeamPoints(Sfr3Model model, string team) =>
		model.Periods.Select(p => Average(p, TeamAverage(model, team, p))).ToList();

	private static Sfr3Bucket? TeamBucket(Sfr3Model model, string team, string periodKey) =>
		model.TeamByPeriod.GetValueOrDefault(team)?.GetValueOrDefault(periodKey);

	private static decimal? TeamAverage(Sfr3Model model, string team, string periodKey) => TeamBucket(model, team, periodKey)?.Average;

	private static Sfr3PeriodScoreDto Average(string period, decimal? average) =>
		new() { Period = period, Score = average, Band = Sfr3Analytics.BandOf(average) };

	private static Sfr3PeriodScoreDto Point(string period, Sfr3Point point) =>
		new() { Period = period, Score = point.Score, Band = point.Band };

	/// <summary>A bucket as a mix; all zero (Grey) when there is none.</summary>
	private static T Mix<T>(Sfr3Bucket? bucket) where T : Sfr3HealthMixDto, new() => bucket is null ? new T() : new T
	{
		Members = bucket.Members,
		Scored = bucket.Scored,
		Average = bucket.Average,
		Band = Sfr3Analytics.BandOf(bucket.Average),
		Green = bucket.Green,
		Yellow = bucket.Yellow,
		Red = bucket.Red,
		Grey = bucket.Grey
	};

	private static T Rank<T>(Sfr3Person person, Sfr3PersonAt at) where T : Sfr3EmployeeRankDto, new() => new()
	{
		Key = person.Key,
		Name = person.Name,
		Team = person.Team,
		Score = at.Score,
		Band = at.Band,
		Delta = at.Delta,
		ConsecutiveRed = at.ConsecutiveRed
	};
}
