using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>Health band names (BR-SFR3-002).</summary>
public static class Sfr3Bands
{
	public const string Green = "Green";
	public const string Yellow = "Yellow";
	public const string Red = "Red";
	public const string Grey = "Grey";

	/// <summary>Old <c>constants/analytics.js:7</c> (<c>HEALTH_THRESHOLDS</c>).</summary>
	public const decimal GreenFrom = 80m;
	public const decimal YellowFrom = 60m;
}

/// <summary>Watchlist trigger codes, labels and thresholds (BR-SFR3-003; old <c>constants/analytics.js:180-185</c>).</summary>
public static class Sfr3WatchTriggers
{
	public const string RedNow = "RedNow";
	public const string RedStreak = "RedStreak";
	public const string Drop = "Drop";

	/// <summary><c>WATCHLIST_RED_STREAK</c>: periods at the chosen grain.</summary>
	public const int RedStreakPeriods = 2;

	/// <summary><c>WATCHLIST_DROP</c>: points against the last earlier scored period; exactly -10.0 counts.</summary>
	public const decimal DropPoints = -10m;

	public static readonly Sfr3WatchTriggerDto RedNowTrigger = new(RedNow, "Red now");
	public static readonly Sfr3WatchTriggerDto RedStreakTrigger = new(RedStreak, "2 or more Red periods");
	public static readonly Sfr3WatchTriggerDto DropTrigger = new(Drop, "Drop of 10 or more");
}

/// <summary>
/// The SFR3 Analytic Dashboard read model (ruling R7): a PURE port of the old portal's
/// <c>cas.opsportal.web.client/src/features/sfr3/utils/analytics.js</c> (cited below as <c>analytics.js:line</c>). No
/// data access: it takes the rows, the grain, the requested period and today's date and returns the DTO sections.
/// <para>
/// Datasets, as the old <c>AnalyticDashboard.jsx</c> + <c>useSfr3Analytics.js</c> fed them: the CURRENT Scorecard
/// Aggregate rows (BR-SFR3-005) drive the periods, coverage, every score, band, bucket, ranking, trend and the watchlist;
/// the CURRENT Performance Metric rows drive only the Notes KPIs of the Deep Dives section (<see cref="Sfr3NotesKpis"/>).
/// A Performance Metric row's own PERFORMANCE_SCORE is not used by the dashboard (it was not in the old one either).
/// </para>
/// <para>
/// Changes from the old code: the band is the score's alone at every grain (ruling R9; the old month grain let the
/// imported <c>color</c> win, <c>analytics.js:115-116, 344-349</c>); each watchlist entry lists every trigger that fired
/// (ruling R10); ties are broken by name so the order is deterministic; decimals throughout (no float artefacts).
/// </para>
/// The section builders are in <see cref="Sfr3DashboardSections"/>, the period keys in <see cref="Sfr3Periods"/>.
/// </summary>
public static class Sfr3Analytics
{
	/// <summary>
	/// BR-SFR3-002: Green at 80 or more, Yellow from 60 up to 80, Red below 60, Grey without a score; the score as given
	/// (3 decimals stored), never rounded first. Old <c>bandOfScore</c>, <c>analytics.js:106-112</c>.
	/// </summary>
	public static string BandOf(decimal? score) => score switch
	{
		null => Sfr3Bands.Grey,
		>= Sfr3Bands.GreenFrom => Sfr3Bands.Green,
		>= Sfr3Bands.YellowFrom => Sfr3Bands.Yellow,
		_ => Sfr3Bands.Red
	};

	/// <summary>
	/// One decimal, a half rounded UP (towards +infinity) as the old <c>round1</c> (<c>Math.round(x * 10) / 10</c>,
	/// <c>analytics.js:118-119</c>) does, but on the exact decimal: -10.05 reads -10.0, 72.35 reads 72.4. Only the fraction
	/// is multiplied by 10, so no input overflows (the whole value times 10 did above 7.9e27).
	/// </summary>
	public static decimal Round1(decimal value)
	{
		var whole = decimal.Floor(value);
		var tenths = decimal.Floor((value - whole) * 10m + 0.5m); // 0 to 10
		return decimal.Round(whole + tenths / 10m, 1);
	}

	/// <summary>
	/// Builds the dashboard. <paramref name="period"/> is a key of <paramref name="grain"/> or a month key (see
	/// <see cref="Sfr3Periods.TryNormalizePeriod"/>); a period with no data, or none, selects the default: the latest
	/// period with data that is not after <paramref name="today"/>'s period, else the latest period (the old dashboard
	/// followed the latest period with data, <c>AnalyticDashboard.jsx:89-99</c>; the "not after today" clamp is new, so a
	/// mistyped future month does not become the default).
	/// </summary>
	public static Sfr3DashboardDto Build(IEnumerable<ScorecardAggregate> aggregates, IEnumerable<PerformanceMetric> metrics,
		Sfr3Grain grain, string? period, DateOnly today)
	{
		var model = Sfr3Model.Build(aggregates, grain);
		var selected = SelectPeriod(model, grain, period, today);
		var view = selected is null ? null : Sfr3PeriodView.Of(model, selected);
		var metricRows = metrics.Where(m => m.IsCurrent).OrderBy(m => m.MetricId).ToList(); // BR-SFR3-005

		return new Sfr3DashboardDto
		{
			Grain = grain.ToString(),
			Period = selected,
			PeriodLabel = selected is null ? null : Sfr3Periods.Label(selected),
			PreviousPeriod = view?.PreviousKey,
			PreviousPeriodLabel = view?.PreviousKey is { } previous ? Sfr3Periods.Label(previous) : null,
			Coverage = selected is null ? null : model.Coverage[selected],
			Periods = model.Periods.Select(p => new Sfr3PeriodOptionDto
			{
				Key = p,
				Label = Sfr3Periods.Label(p),
				ShortLabel = Sfr3Periods.ShortLabel(p),
				LastMonthWithData = model.LastMonthOf[p],
				Coverage = model.Coverage[p]
			}).ToList(),
			Summary = new Sfr3DashboardSummaryDto
			{
				EmployeeCount = model.People.Count,
				Teams = model.Teams,
				ScorecardRowCount = model.RowCount,
				MetricRowCount = metricRows.Count,
				// analytics.js:441-443
				Span = model.Periods.Count == 0 ? string.Empty
					: $"{Sfr3Periods.Label(model.Periods[0])} – {Sfr3Periods.Label(model.Periods[^1])}"
			},
			Overview = view is null ? new Sfr3OverviewDto() : Sfr3DashboardSections.Overview(model, view),
			Teams = view is null ? new Sfr3TeamsDto() : Sfr3DashboardSections.Teams(model, view),
			Employees = view is null ? new Sfr3EmployeesDto() : Sfr3DashboardSections.Employees(model, view),
			Trends = view is null ? new Sfr3TrendsDto() : Sfr3DashboardSections.Trends(model, view),
			DeepDives = Sfr3NotesKpis.DeepDives(metricRows, model, grain)
		};
	}

	private static string? SelectPeriod(Sfr3Model model, Sfr3Grain grain, string? requested, DateOnly today)
	{
		if (model.Periods.Count == 0) return null;
		if (Sfr3Periods.TryNormalizePeriod(requested, grain, out var key) && key is not null && model.Coverage.ContainsKey(key))
			return key;
		var current = Sfr3Periods.KeyOf(today, grain);
		return model.Periods.LastOrDefault(p => string.CompareOrdinal(p, current) <= 0) ?? model.Periods[^1];
	}

	/// <summary>Name order for deterministic ties: case-insensitive, then ordinal (the old sorts fell back to insertion order).</summary>
	internal static readonly IComparer<string> NameOrder = Comparer<string>.Create((a, b) =>
	{
		var byName = StringComparer.OrdinalIgnoreCase.Compare(a, b);
		return byName != 0 ? byName : string.CompareOrdinal(a, b);
	});
}

/// <summary>A score and its band in one period (<c>emp.series[periodKey]</c>).</summary>
internal readonly record struct Sfr3Point(decimal? Score, string Band);

/// <summary>A health bucket (old <c>emptyBucket</c> / <c>addToBucket</c> / <c>finalizeBucket</c>, <c>analytics.js:161-187</c>).</summary>
internal sealed class Sfr3Bucket
{
	private decimal _sum;
	public int Members { get; private set; }
	public int Scored { get; private set; }
	public int Green { get; private set; }
	public int Yellow { get; private set; }
	public int Red { get; private set; }
	public int Grey { get; private set; }
	public decimal? Average { get; private set; }

	public void Add(decimal? score, string band)
	{
		Members++;
		switch (band)
		{
			case Sfr3Bands.Green: Green++; break;
			case Sfr3Bands.Yellow: Yellow++; break;
			case Sfr3Bands.Red: Red++; break;
			default: Grey++; break;
		}
		if (score is { } value)
		{
			Scored++;
			_sum += value;
		}
	}

	/// <summary>The scored people's average, 1 decimal (<c>analytics.js:183-187</c>).</summary>
	public void Finish() => Average = Scored > 0 ? Sfr3Analytics.Round1(_sum / Scored) : null;
}

/// <summary>One person (old <c>employees</c> map entry, keyed by the normalized name, <c>analytics.js:251-275</c>).</summary>
internal sealed class Sfr3Person(string key)
{
	public string Key { get; } = key;
	public string Name { get; set; } = string.Empty;
	public int? EmployeeId { get; set; }
	public string Team { get; set; } = string.Empty;
	public string SubTeam { get; set; } = string.Empty;
	public string? LatestMonth { get; set; }
	public Dictionary<string, Sfr3Point> Series { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, decimal?> MonthScores { get; } = new(StringComparer.Ordinal);
	public decimal? Mean { get; set; }
	public decimal? Volatility { get; set; }
	public int MonthsTracked { get; set; }
	public int ScoredMonths { get; set; }
}

/// <summary>
/// The grain-level model (old <c>buildAnalyticsModel</c>, <c>analytics.js:211-446</c>): periods, coverage, people with
/// one entry per period, organisation / team / sub-team buckets and the lifetime stats.
/// </summary>
internal sealed class Sfr3Model
{
	public List<string> Periods { get; private init; } = [];
	public List<string> Teams { get; private init; } = [];
	public Dictionary<string, Sfr3CoverageDto> Coverage { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, string> LastMonthOf { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, Sfr3Bucket> Organisation { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, Dictionary<string, Sfr3Bucket>> TeamByPeriod { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, Dictionary<string, List<Sfr3SubTeamDto>>> SubTeamByPeriod { get; } = new(StringComparer.Ordinal);

	/// <summary>In first-seen order, as the old Map.</summary>
	public List<Sfr3Person> People { get; private init; } = [];
	public Dictionary<string, Sfr3Person> PeopleByKey { get; private init; } = new(StringComparer.Ordinal);

	/// <summary>Employee id to person key, from the Scorecard Aggregate rows (the KPI join, <c>analytics.js:271-274</c>).</summary>
	public Dictionary<int, string> KeyOfEmployeeId { get; private init; } = [];
	public int RowCount { get; private init; }

	/// <summary>BR-SFR3-004: a person is the system name trimmed and lower-cased (<c>analytics.js:11-15, 126</c>).</summary>
	public static string PersonKey(string? name) => (name ?? string.Empty).Trim().ToLowerInvariant();

	private sealed class Slot
	{
		public decimal Sum;
		public int Scored;
		public string? LatestMonth;
		public string Team = string.Empty;
		public string SubTeam = string.Empty;
	}

	public static Sfr3Model Build(IEnumerable<ScorecardAggregate> aggregates, Sfr3Grain grain)
	{
		var rows = Dedupe(aggregates);
		var periodSet = new SortedSet<string>(StringComparer.Ordinal);
		var teamSet = new HashSet<string>(StringComparer.Ordinal);
		var monthsSeen = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
		var lastMonthOf = new Dictionary<string, string>(StringComparer.Ordinal);
		var people = new List<Sfr3Person>();
		var byKey = new Dictionary<string, Sfr3Person>(StringComparer.Ordinal);
		var keyOfEmployeeId = new Dictionary<int, string>();
		var slots = new Dictionary<string, Dictionary<string, Slot>>(StringComparer.Ordinal);

		// Pass 1 (analytics.js:228-300): collapse each person to ONE entry per period, so a bucket counts people.
		foreach (var row in rows)
		{
			var monthKey = Sfr3Periods.MonthKey(row.Month);
			var periodKey = Sfr3Periods.KeyOf(row.Month, grain);
			var team = string.IsNullOrEmpty(row.Team) ? "—" : row.Team;
			var subTeam = row.SubTeam ?? string.Empty;
			var name = row.SystemName.Trim();
			var key = PersonKey(name);

			periodSet.Add(periodKey);
			if (!string.IsNullOrEmpty(row.Team)) teamSet.Add(row.Team);
			GetOrAdd(monthsSeen, periodKey, () => new HashSet<string>(StringComparer.Ordinal)).Add(monthKey);
			if (!lastMonthOf.TryGetValue(periodKey, out var last) || string.CompareOrdinal(monthKey, last) > 0)
				lastMonthOf[periodKey] = monthKey;

			if (!byKey.TryGetValue(key, out var person))
			{
				person = new Sfr3Person(key) { Name = name, Team = team, SubTeam = subTeam };
				byKey[key] = person;
				people.Add(person);
			}
			// Raw monthly scores, for the grain-independent lifetime stats (analytics.js:260-262).
			person.MonthScores[monthKey] = row.PerformanceScore;
			// The latest row names the person and their team (people move teams), by MONTH (analytics.js:263-270).
			if (person.LatestMonth is null || string.CompareOrdinal(monthKey, person.LatestMonth) >= 0)
			{
				person.LatestMonth = monthKey;
				person.Name = name;
				person.Team = team;
				person.SubTeam = subTeam;
			}
			if (row.EmployeeId is { } employeeId)
			{
				person.EmployeeId = employeeId;
				keyOfEmployeeId[employeeId] = key;
			}

			var slot = GetOrAdd(GetOrAdd(slots, key, () => new Dictionary<string, Slot>(StringComparer.Ordinal)), periodKey,
				() => new Slot { Team = team, SubTeam = subTeam });
			if (row.PerformanceScore is { } score)
			{
				slot.Sum += score;
				slot.Scored++;
			}
			if (slot.LatestMonth is null || string.CompareOrdinal(monthKey, slot.LatestMonth) >= 0)
			{
				slot.LatestMonth = monthKey;
				slot.Team = team;
				slot.SubTeam = subTeam;
			}
		}

		var model = new Sfr3Model
		{
			Periods = [.. periodSet],
			Teams = teamSet.Order(Sfr3Analytics.NameOrder).ToList(),
			People = people,
			PeopleByKey = byKey,
			KeyOfEmployeeId = keyOfEmployeeId,
			RowCount = rows.Count
		};
		foreach (var periodKey in model.Periods)
		{
			// analytics.js:309-317: months with data against the months the period spans.
			model.Coverage[periodKey] = Sfr3Periods.Coverage(monthsSeen[periodKey].Count, grain);
			model.LastMonthOf[periodKey] = lastMonthOf[periodKey];
		}

		// Pass 2 (analytics.js:319-369): one bucket entry per (person, period).
		var subTeamBuckets = new Dictionary<string, Dictionary<string, Dictionary<string, Sfr3Bucket>>>(StringComparer.Ordinal);
		foreach (var person in people)
			foreach (var (periodKey, slot) in slots[person.Key])
			{
				// analytics.js:327-336: one scored month keeps its exact value; a real multi-month mean is 1 decimal.
				decimal? score = slot.Scored switch
				{
					0 => null,
					1 => slot.Sum,
					_ => Sfr3Analytics.Round1(slot.Sum / slot.Scored)
				};
				// BR-SFR3-002 (ruling R9): the band is the score's alone at every grain; the imported Color never decides it.
				var band = Sfr3Analytics.BandOf(score);
				person.Series[periodKey] = new Sfr3Point(score, band);

				Bucket(model.Organisation, periodKey).Add(score, band);
				Bucket(GetOrAdd(model.TeamByPeriod, slot.Team, NewBuckets), periodKey).Add(score, band);
				var subTeams = GetOrAdd(GetOrAdd(subTeamBuckets, slot.Team,
					() => new Dictionary<string, Dictionary<string, Sfr3Bucket>>(StringComparer.Ordinal)), periodKey, NewBuckets);
				Bucket(subTeams, string.IsNullOrEmpty(slot.SubTeam) ? "—" : slot.SubTeam).Add(score, band);
			}

		foreach (var bucket in model.Organisation.Values) bucket.Finish();
		foreach (var bucket in model.TeamByPeriod.Values.SelectMany(b => b.Values)) bucket.Finish();
		// analytics.js:377-389: sub-teams per team and period, highest average first (no average last).
		foreach (var (team, byPeriod) in subTeamBuckets)
		{
			var lists = model.SubTeamByPeriod[team] = new Dictionary<string, List<Sfr3SubTeamDto>>(StringComparer.Ordinal);
			foreach (var (periodKey, bySub) in byPeriod)
			{
				foreach (var bucket in bySub.Values) bucket.Finish();
				lists[periodKey] = bySub
					.Select(s => new Sfr3SubTeamDto
					{
						SubTeam = s.Key,
						Members = s.Value.Members,
						Average = s.Value.Average,
						Band = Sfr3Analytics.BandOf(s.Value.Average)
					})
					.OrderByDescending(s => s.Average ?? -1m)
					.ThenBy(s => s.SubTeam, Sfr3Analytics.NameOrder)
					.ToList();
			}
		}

		// analytics.js:391-417: lifetime mean and population standard deviation of the MONTHLY scores, grain-independent.
		foreach (var person in people)
		{
			var scores = person.MonthScores.Values.Where(s => s.HasValue).Select(s => s!.Value).ToList();
			person.MonthsTracked = person.MonthScores.Count;
			person.ScoredMonths = scores.Count;
			if (scores.Count == 0) continue;
			var mean = scores.Sum() / scores.Count;
			var variance = scores.Sum(s => (s - mean) * (s - mean)) / scores.Count;
			person.Mean = Sfr3Analytics.Round1(mean);
			person.Volatility = Sfr3Analytics.Round1((decimal)Math.Sqrt((double)variance));
		}

		return model;
	}

	private static Dictionary<string, Sfr3Bucket> NewBuckets() => new(StringComparer.Ordinal);

	private static Sfr3Bucket Bucket(Dictionary<string, Sfr3Bucket> buckets, string key) => GetOrAdd(buckets, key, () => new Sfr3Bucket());

	private static TValue GetOrAdd<TValue>(Dictionary<string, TValue> map, string key, Func<TValue> create)
	{
		if (!map.TryGetValue(key, out var value)) map[key] = value = create();
		return value;
	}

	/// <summary>
	/// BR-SFR3-005: current rows only. Then one row per person + MONTH, the highest id (latest upload) winning, in the
	/// order the person + month was first seen (old <c>dedupeScorecardRows</c>, <c>analytics.js:189-209</c>, over rows by
	/// id, <c>useSfr3Analytics.js:10-17</c>). CoreTrack keeps one current row per person + month + CADENCE, so this only
	/// collapses two cadences of one month (open question (bf)). Rows with a blank name are skipped.
	/// </summary>
	private static List<ScorecardAggregate> Dedupe(IEnumerable<ScorecardAggregate> aggregates)
	{
		var order = new List<string>();
		var byKey = new Dictionary<string, ScorecardAggregate>(StringComparer.Ordinal);
		foreach (var row in aggregates.Where(a => a.IsCurrent).OrderBy(a => a.AggregateId))
		{
			if (string.IsNullOrWhiteSpace(row.SystemName)) continue;
			var key = $"{PersonKey(row.SystemName)}|{Sfr3Periods.MonthKey(row.Month)}";
			if (!byKey.ContainsKey(key)) order.Add(key);
			byKey[key] = row;
		}
		return order.Select(k => byKey[k]).ToList();
	}
}

/// <summary>One person at a period (old <c>employeeAtPeriod</c>, <c>analytics.js:595-624</c>).</summary>
internal readonly record struct Sfr3PersonAt(decimal? Score, string Band, decimal? Delta, int ConsecutiveRed, bool HasRow)
{
	public static Sfr3PersonAt Of(Sfr3Model model, Sfr3Person person, string periodKey)
	{
		var index = model.Periods.IndexOf(periodKey);
		var hasRow = person.Series.TryGetValue(periodKey, out var entry);

		// BR-SFR3-003 trigger 3 (analytics.js:599-608): against the nearest EARLIER period that has a score.
		decimal? delta = null;
		if (hasRow && entry.Score is { } score)
			for (var i = index - 1; i >= 0; i--)
				if (person.Series.TryGetValue(model.Periods[i], out var previous) && previous.Score is { } previousScore)
				{
					delta = Sfr3Analytics.Round1(score - previousScore);
					break;
				}

		// BR-SFR3-003 trigger 2 (analytics.js:610-616): trailing Red periods ending here; a period without a row breaks it.
		var consecutiveRed = 0;
		for (var i = index; i >= 0; i--)
		{
			if (!person.Series.TryGetValue(model.Periods[i], out var point) || point.Band != Sfr3Bands.Red) break;
			consecutiveRed++;
		}

		return new Sfr3PersonAt(hasRow ? entry.Score : null, hasRow ? entry.Band : Sfr3Bands.Grey, delta, consecutiveRed, hasRow);
	}
}

/// <summary>The selected period (old <c>selectPeriodView</c>, <c>analytics.js:626-732</c>): every person at it.</summary>
internal sealed class Sfr3PeriodView
{
	public string Key { get; private init; } = string.Empty;
	public string? PreviousKey { get; private init; }
	public List<(Sfr3Person Person, Sfr3PersonAt At)> People { get; private init; } = [];

	public static Sfr3PeriodView Of(Sfr3Model model, string periodKey)
	{
		var index = model.Periods.IndexOf(periodKey);
		return new Sfr3PeriodView
		{
			Key = periodKey,
			// The previous period WITH data (analytics.js:628-629), not the calendar one.
			PreviousKey = index > 0 ? model.Periods[index - 1] : null,
			People = model.People.Select(p => (p, Sfr3PersonAt.Of(model, p, periodKey))).ToList()
		};
	}
}
