using System.Globalization;
using System.Text.RegularExpressions;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>The dashboard's reporting grain (old <c>constants/analytics.js:141-178</c>, default Month).</summary>
public enum Sfr3Grain
{
	Month,
	Quarter,
	Year
}

/// <summary>
/// Period keys, labels and coverage for the SFR3 dashboard. Pure. Keys are fixed-width per grain (<c>2026-06</c>,
/// <c>2026-Q2</c>, <c>2026</c>), so an ordinal sort is chronological; keys of two grains never meet because the read model
/// is built at one grain (old <c>utils/analytics.js:17-23</c>).
/// </summary>
public static partial class Sfr3Periods
{
	public const string GrainMessage = "Grain must be Month, Quarter or Year.";

	private static readonly string[] MonthAbbreviations =
		["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

	// Year 0000 is not a date (DateOnly starts at year 1).
	[GeneratedRegex("^(?!0000)[0-9]{4}-(0[1-9]|1[0-2])$")]
	private static partial Regex MonthKeyPattern();

	[GeneratedRegex("^[0-9]{4}-[Qq][1-4]$")]
	private static partial Regex QuarterKeyPattern();

	[GeneratedRegex("^[0-9]{4}$")]
	private static partial Regex YearKeyPattern();

	/// <summary>Empty = Month (old <c>DEFAULT_GRAIN</c>); otherwise Month, Quarter or Year, case-insensitive.</summary>
	public static bool TryParseGrain(string? text, out Sfr3Grain grain)
	{
		grain = Sfr3Grain.Month;
		if (string.IsNullOrWhiteSpace(text)) return true;
		switch (text.Trim().ToLowerInvariant())
		{
			case "month":
				return true;
			case "quarter":
				grain = Sfr3Grain.Quarter;
				return true;
			case "year":
				grain = Sfr3Grain.Year;
				return true;
			default:
				return false;
		}
	}

	public static string PeriodMessage(Sfr3Grain grain) => grain switch
	{
		Sfr3Grain.Quarter => "Period must be a quarter (yyyy-Qn, e.g. 2026-Q2) or a month (yyyy-MM).",
		Sfr3Grain.Year => "Period must be a year (yyyy, e.g. 2026) or a month (yyyy-MM).",
		_ => "Period must be a month (yyyy-MM, e.g. 2026-06)."
	};

	/// <summary>
	/// The request's period as a key of <paramref name="grain"/>: empty = null (the default period); the grain's own key;
	/// or, at Quarter and Year grain, a month key projected into the period holding it (the old anchor month,
	/// <c>AnalyticDashboard.jsx:83-99</c>). False for anything else (400).
	/// </summary>
	public static bool TryNormalizePeriod(string? text, Sfr3Grain grain, out string? key)
	{
		key = null;
		if (string.IsNullOrWhiteSpace(text)) return true;
		var value = text.Trim();
		if (MonthKeyPattern().IsMatch(value))
		{
			key = KeyOf(MonthStart(value), grain);
			return true;
		}
		if (grain == Sfr3Grain.Quarter && QuarterKeyPattern().IsMatch(value))
		{
			key = value.ToUpperInvariant();
			return true;
		}
		if (grain == Sfr3Grain.Year && YearKeyPattern().IsMatch(value))
		{
			key = value;
			return true;
		}
		return false;
	}

	/// <summary>Months a period spans: 1, 3 or 12 (old <c>GRAIN_COPY.monthsPerPeriod</c>).</summary>
	public static int MonthsIn(Sfr3Grain grain) => grain switch
	{
		Sfr3Grain.Quarter => 3,
		Sfr3Grain.Year => 12,
		_ => 1
	};

	/// <summary><c>yyyy-MM</c>, from the date's own year and month (old <c>toMonthKey</c>, <c>utils/analytics.js:40-43</c>).</summary>
	public static string MonthKey(DateOnly date) =>
		string.Create(CultureInfo.InvariantCulture, $"{date.Year:D4}-{date.Month:D2}");

	/// <summary>The period holding the date (old <c>periodKeyOf</c>, <c>utils/analytics.js:49-57</c>).</summary>
	public static string KeyOf(DateOnly date, Sfr3Grain grain) => grain switch
	{
		Sfr3Grain.Year => string.Create(CultureInfo.InvariantCulture, $"{date.Year:D4}"),
		Sfr3Grain.Quarter => string.Create(CultureInfo.InvariantCulture, $"{date.Year:D4}-Q{(date.Month - 1) / 3 + 1}"),
		_ => MonthKey(date)
	};

	/// <summary>"Jun 2026" | "Q2 2026" | "2026" (old <c>periodLabel</c>, <c>utils/analytics.js:70-83</c>).</summary>
	public static string Label(string key) => GrainOfKey(key) switch
	{
		Sfr3Grain.Year => key,
		Sfr3Grain.Quarter => $"{key[5..]} {key[..4]}",
		Sfr3Grain.Month => $"{MonthAbbreviations[MonthNumber(key) - 1]} {key[..4]}",
		_ => key
	};

	/// <summary>"Jun" | "Q2" | "2026" (old <c>periodShortLabel</c>, <c>utils/analytics.js:86-97</c>).</summary>
	public static string ShortLabel(string key) => GrainOfKey(key) switch
	{
		Sfr3Grain.Year => key,
		Sfr3Grain.Quarter => key[5..],
		Sfr3Grain.Month => MonthAbbreviations[MonthNumber(key) - 1],
		_ => key
	};

	/// <summary>The partial-period note "1 of 3 months" (old <c>PeriodFilter.jsx:422-426</c>); null when the period is complete.</summary>
	public static Sfr3CoverageDto Coverage(int monthsWithData, Sfr3Grain grain)
	{
		var monthsInPeriod = MonthsIn(grain);
		var partial = monthsWithData < monthsInPeriod;
		return new Sfr3CoverageDto
		{
			MonthsWithData = monthsWithData,
			MonthsInPeriod = monthsInPeriod,
			IsPartial = partial,
			Note = partial ? $"{monthsWithData} of {monthsInPeriod} months" : null
		};
	}

	private static Sfr3Grain? GrainOfKey(string key) =>
		YearKeyPattern().IsMatch(key) ? Sfr3Grain.Year
		: QuarterKeyPattern().IsMatch(key) ? Sfr3Grain.Quarter
		: MonthKeyPattern().IsMatch(key) ? Sfr3Grain.Month
		: null;

	private static int MonthNumber(string monthKey) => int.Parse(monthKey[5..7], CultureInfo.InvariantCulture);

	private static DateOnly MonthStart(string monthKey) =>
		new(int.Parse(monthKey[..4], CultureInfo.InvariantCulture), MonthNumber(monthKey), 1);
}
