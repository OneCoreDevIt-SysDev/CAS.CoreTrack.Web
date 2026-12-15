using System.Globalization;
using System.Text.RegularExpressions;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The Deep Dives section: KPIs DERIVED FROM THE NOTES of the current Performance Metric rows (ruling R14, open question
/// (bh)). Pure. Old sources: <c>utils/analytics.js:132-155</c> (<c>parseNotesKpis</c>), <c>:448-588</c>
/// (<c>buildKpiModel</c>) and <c>components/analytics/tabs/DeepDivesTab.jsx</c>. These KPIs are not part of any SFR3
/// score or band.
/// </summary>
public static partial class Sfr3NotesKpis
{
	public const string Source = "Notes";
	public const string SourceNote = "Derived from the Notes of the Performance Metric rows; not part of the SFR3 score.";

	// analytics.js:139-141, with \w and \d spelled out as ASCII (JavaScript's meaning; .NET's are Unicode).
	// Segments split on pipes, semicolons and line breaks, and on a comma only when another "Key:" pair follows it, so
	// "Points: 3,531" keeps its thousands comma.
	[GeneratedRegex(@"[|;\n\r]+|,(?=\s*[A-Za-z][^:=,]*[:=])", RegexOptions.None, MatchTimeoutMs)]
	private static partial Regex SegmentSplit();

	// The value is taken whole and trimmed in code: the old "\s*(.+?)\s*$" tail backtracked quadratically over a long run
	// of spaces inside a value (about 5 s for one 32,000-character note, re-parsed on every dashboard request).
	[GeneratedRegex(@"^\s*([A-Za-z][A-Za-z0-9_ .%/$-]{0,40}?)\s*[:=](.*)$", RegexOptions.None, MatchTimeoutMs)]
	private static partial Regex Pair();

	// At most 12 integer digits, so every KPI value is below one trillion. "Tickets: 4512345, 4512346, ..." (ids, not a
	// measure) loses its commas and spaces and would read as one 28-digit number; a few of those summed overflowed
	// decimal and the whole dashboard answered 500. Below 1e12, a month's sum cannot overflow (that takes 1e16 rows).
	[GeneratedRegex(@"^-?[0-9]{1,12}(\.[0-9]+)?$", RegexOptions.None, MatchTimeoutMs)]
	private static partial Regex Numeric();

	[GeneratedRegex(@"[%$,\s]", RegexOptions.None, MatchTimeoutMs)]
	private static partial Regex ValueNoise();

	/// <summary>A safety net only (the patterns are linear): a note that still times out contributes no KPI.</summary>
	private const int MatchTimeoutMs = 250;

	/// <summary>
	/// "Key: value" pairs whose value, once %, $, commas and spaces are removed, is ENTIRELY a number ("Late: 15 mins on
	/// 6/2" is not a KPI) with at most 12 digits before the point (see <see cref="Numeric"/>). A label repeated in one note
	/// keeps its last value. Labels are case-sensitive, as in the old code. Old <c>parseNotesKpis</c>,
	/// <c>analytics.js:143-155</c>.
	/// </summary>
	public static List<(string Label, decimal Value)> Parse(string? notes)
	{
		var result = new List<(string Label, decimal Value)>();
		if (string.IsNullOrEmpty(notes)) return result;
		try
		{
			foreach (var segment in SegmentSplit().Split(notes))
			{
				var match = Pair().Match(segment);
				if (!match.Success) continue;
				var label = match.Groups[1].Value.Trim();
				var raw = ValueNoise().Replace(match.Groups[2].Value.Trim(), string.Empty);
				if (label.Length == 0 || !Numeric().IsMatch(raw)
					|| !decimal.TryParse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
					continue;
				var existing = result.FindIndex(r => r.Label == label);
				if (existing >= 0) result[existing] = (label, value);
				else result.Add((label, value));
			}
		}
		catch (RegexMatchTimeoutException)
		{
			return []; // one odd note never fails the whole dashboard
		}
		return result;
	}

	/// <summary>Monthly and Weekly sums of one label in one month (old <c>emptyKpiSlot</c>, <c>analytics.js:452-462</c>).</summary>
	private sealed class Slot
	{
		public decimal MonthlySum, WeeklySum;
		public int MonthlyCount, WeeklyCount;

		public void Add(bool monthly, decimal value)
		{
			if (monthly)
			{
				MonthlySum += value;
				MonthlyCount++;
			}
			else
			{
				WeeklySum += value;
				WeeklyCount++;
			}
		}
	}

	// label -> month -> slot, in first-seen label order.
	private sealed class Labels : Dictionary<string, Dictionary<string, Slot>>
	{
		public Labels() : base(StringComparer.Ordinal) { }
	}

	/// <summary>
	/// One label's value in a period (old <c>resolveKpiLabel</c>, <c>analytics.js:464-490</c>): per MONTH a Monthly row
	/// wins over the Weekly rows (each side averaged), then the months are AVERAGED, 1 decimal. Averaging is the old,
	/// uniform choice even for counts such as Points (open question (bh)).
	/// </summary>
	private static decimal? Resolve(Dictionary<string, Slot> byMonth)
	{
		var values = byMonth.OrderBy(m => m.Key, StringComparer.Ordinal)
			.Select(m => m.Value.MonthlyCount > 0 ? m.Value.MonthlySum / m.Value.MonthlyCount
				: m.Value.WeeklyCount > 0 ? m.Value.WeeklySum / m.Value.WeeklyCount
				: (decimal?)null)
			.Where(v => v is not null)
			.Select(v => v!.Value)
			.ToList();
		return values.Count == 0 ? null : Sfr3Analytics.Round1(values.Sum() / values.Count);
	}

	/// <summary>Old <c>buildKpiModel</c> (<c>analytics.js:492-588</c>) shaped for <c>DeepDivesTab.jsx</c>.</summary>
	internal static Sfr3DeepDivesDto DeepDives(IReadOnlyList<PerformanceMetric> currentMetrics, Sfr3Model model, Sfr3Grain grain)
	{
		var teamAcc = new Dictionary<string, Dictionary<string, Labels>>(StringComparer.Ordinal); // team -> period -> labels
		var personAcc = new Dictionary<string, Dictionary<string, Labels>>(StringComparer.Ordinal); // person -> period -> labels
		var personMeta = new Dictionary<string, (string Name, string Team, string Month)>(StringComparer.Ordinal);
		var labelFrequency = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

		// Rows by id, as the old full fetch returned them (useSfr3Analytics.js:10-17).
		foreach (var row in currentMetrics)
		{
			var monthKey = Sfr3Periods.MonthKey(row.StartOfPeriod);
			var periodKey = Sfr3Periods.KeyOf(row.StartOfPeriod, grain);
			var kpis = Parse(row.Notes);
			if (kpis.Count == 0) continue;

			var team = string.IsNullOrEmpty(row.Team) ? "—" : row.Team;
			var monthly = string.Equals(row.Cadence, "monthly", StringComparison.OrdinalIgnoreCase);
			var frequency = GetOrAdd(labelFrequency, team, () => new Dictionary<string, int>(StringComparer.Ordinal));
			var teamLabels = GetOrAdd(GetOrAdd(teamAcc, team, NewPeriods), periodKey, () => new Labels());
			foreach (var (label, value) in kpis)
			{
				GetOrAdd(GetOrAdd(teamLabels, label, NewMonths), monthKey, () => new Slot()).Add(monthly, value);
				frequency[label] = frequency.GetValueOrDefault(label) + 1;
			}

			// analytics.js:521-526: the employee-id bridge to a Scorecard person first, then the normalized name.
			var key = row.EmployeeId is { } id && model.KeyOfEmployeeId.TryGetValue(id, out var bridged)
				? bridged
				: Sfr3Model.PersonKey(row.SystemName);
			if (key.Length == 0) continue;

			var personLabels = GetOrAdd(GetOrAdd(personAcc, key, NewPeriods), periodKey, () => new Labels());
			foreach (var (label, value) in kpis)
				GetOrAdd(GetOrAdd(personLabels, label, NewMonths), monthKey, () => new Slot()).Add(monthly, value);

			// analytics.js:536-541: the latest metric row names the member and their team.
			var name = model.PeopleByKey.TryGetValue(key, out var person) ? person.Name : row.SystemName.Trim();
			if (!personMeta.TryGetValue(key, out var meta) || string.CompareOrdinal(monthKey, meta.Month) >= 0)
				personMeta[key] = (name, team, monthKey);
		}

		// analytics.js:561-582: each member's KPIs at their latest metric period.
		var members = new List<(string Team, Sfr3KpiMemberDto Member)>();
		foreach (var (key, byPeriod) in personAcc)
		{
			var latest = byPeriod.Keys.Max(StringComparer.Ordinal)!;
			var values = byPeriod[latest]
				.Select(l => (l.Key, Value: Resolve(l.Value)))
				.Where(l => l.Value is not null)
				.Select(l => new Sfr3KpiValueDto(l.Key, l.Value!.Value))
				.ToList();
			if (values.Count == 0) continue;
			var meta = personMeta[key];
			members.Add((meta.Team, new Sfr3KpiMemberDto
			{
				Key = key,
				Name = meta.Name,
				Period = latest,
				PeriodLabel = Sfr3Periods.Label(latest),
				// DeepDivesTab.jsx:254-256: the employee dialog opens only for someone with Scorecard history.
				HasScoreHistory = model.PeopleByKey.ContainsKey(key),
				Values = values
			}));
		}

		var teams = teamAcc.Keys.Order(Sfr3Analytics.NameOrder).Select(team =>
		{
			var byPeriod = teamAcc[team];
			var periods = byPeriod.Keys.Order(StringComparer.Ordinal).ToList();
			var frequency = labelFrequency[team];
			// analytics.js:554-557: the label reported most often; ties by name.
			var primary = frequency.OrderByDescending(f => f.Value).ThenBy(f => f.Key, Sfr3Analytics.NameOrder).First().Key;

			// analytics.js:544-559: each label's value per period, in period order.
			var series = new Dictionary<string, List<Sfr3KpiPointDto>>(StringComparer.Ordinal);
			foreach (var period in periods)
				foreach (var (label, byMonth) in byPeriod[period])
					if (Resolve(byMonth) is { } value)
						GetOrAdd(series, label, () => []).Add(new Sfr3KpiPointDto(period, value));

			var teamMembers = members.Where(m => m.Team == team).Select(m => m.Member).ToList();
			return new Sfr3KpiTeamDto
			{
				Team = team,
				PrimaryKpi = primary,
				Periods = periods.Select(p => new Sfr3PeriodLabelDto
				{
					Key = p, Label = Sfr3Periods.Label(p), ShortLabel = Sfr3Periods.ShortLabel(p)
				}).ToList(),
				// DeepDivesTab.jsx:41-46, 92: primary first, then by name; the stat card is the latest value (:33-38, 159).
				Kpis = PrimaryFirst(series.Keys, primary)
					.Select(label => new Sfr3KpiSeriesDto { Label = label, Latest = series[label][^1].Value, Points = series[label] })
					.ToList(),
				// DeepDivesTab.jsx:108-112
				MemberLabels = PrimaryFirst(teamMembers.SelectMany(m => m.Values.Select(v => v.Label)).Distinct(StringComparer.Ordinal), primary),
				// DeepDivesTab.jsx:114-121: primary KPI highest first, members without it last, then name.
				Members = teamMembers
					.Select(m => (Member: m, Primary: m.Values.FirstOrDefault(v => v.Label == primary)?.Value))
					.OrderBy(m => m.Primary is null ? 1 : 0)
					.ThenByDescending(m => m.Primary)
					.ThenBy(m => m.Member.Name, Sfr3Analytics.NameOrder)
					.Select(m => m.Member)
					.ToList()
			};
		}).ToList();

		// DeepDivesTab.jsx:80-84, 142-148: counted against the SCORECARD teams (a metric-only team is not one of them).
		return new Sfr3DeepDivesDto
		{
			ScorecardTeamCount = model.Teams.Count,
			CoveredTeamCount = model.Teams.Count(teamAcc.ContainsKey),
			Teams = teams
		};
	}

	private static List<string> PrimaryFirst(IEnumerable<string> labels, string primary) =>
		labels.OrderBy(l => l == primary ? 0 : 1).ThenBy(l => l, Sfr3Analytics.NameOrder).ToList();

	private static Dictionary<string, Labels> NewPeriods() => new(StringComparer.Ordinal);

	private static Dictionary<string, Slot> NewMonths() => new(StringComparer.Ordinal);

	private static TValue GetOrAdd<TValue>(Dictionary<string, TValue> map, string key, Func<TValue> create)
	{
		if (!map.TryGetValue(key, out var value)) map[key] = value = create();
		return value;
	}
}
