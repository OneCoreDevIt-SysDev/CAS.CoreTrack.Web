namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-003: the OPS Training EVR policy as pure functions (no database, no clock: "today" is a parameter).
/// Ported from the old portal's Core/Helpers/EvrAttendance/EvrRules.cs, Training policy only (ruling R2): the CWD
/// branches of Classify (:42-45) and PickDaily (:70-71, :77-78, :84-87) and the CwdAbsence precedence (:92) are not
/// ported. Each formula cites its old line.
/// </summary>
public static class EvrDetection
{
	/// <summary>The certification window, in days, from the start date inclusive (EvrRules.cs:7).</summary>
	public const int WindowDays = 90;

	/// <summary>HRIS schedule-tag group Leave: an excused day (EvrRules.cs:8).</summary>
	public const int LeaveGroupId = 2;

	/// <summary>HRIS schedule-tag group Absent (EvrRules.cs:9).</summary>
	public const int AbsentGroupId = 5;

	/// <summary>
	/// The employee notified within the required period (EvrRules.cs:11-13). 19, 21 and 23 sit in the Absent group, so
	/// this is checked before the absence rule.
	/// </summary>
	public static readonly IReadOnlySet<int> CompliantTagIds = new HashSet<int> { 19, 21, 23, 27 };

	/// <summary>25 Suspended shares the Absent group, but a suspension is not an absence (EvrRules.cs:15-16).</summary>
	public static readonly IReadOnlySet<int> NotCountedTagIds = new HashSet<int> { 25 };

	/// <summary>The 90-day window from <paramref name="startDate"/>, inclusive: start + 89 (EvrRules.cs:18-19).</summary>
	public static (DateOnly Start, DateOnly End) Window(DateOnly startDate) =>
		(startDate, startDate.AddDays(WindowDays - 1));

	/// <summary>
	/// The last shift date settled enough to evaluate: the earlier of <paramref name="windowEnd"/> (pass the effective
	/// period end) and Manila today minus <paramref name="settlementDays"/> (EvrRules.cs:21-26).
	/// </summary>
	public static DateOnly Cutoff(DateOnly windowEnd, DateOnly manilaToday, int settlementDays)
	{
		var settled = manilaToday.AddDays(-settlementDays);
		return settled < windowEnd ? settled : windowEnd;
	}

	/// <summary>
	/// Classifies one attendance row; the first match wins (EvrRules.cs:28-66). Throws <see cref="ArgumentException"/>
	/// when the row has neither ShiftDate nor MnlShiftDate.
	/// </summary>
	public static DayResult Classify(AttendanceRow row, int graceMinutes)
	{
		// EvrRules.cs:30-31: the department-local date, else the Manila one.
		var shiftDate = row.ShiftDate ?? row.MnlShiftDate
			?? throw new ArgumentException($"Attendance row {row.Id} has no shift date.", nameof(row));

		// EvrRules.cs:33-34.
		if (row.MnlScheduledStart is null)
			return new DayResult(row, shiftDate, DayClassification.NoShift, null, null);

		// EvrRules.cs:36-37: an approved shift change moves the start that lateness is measured against.
		var effectiveStart = row.MnlShiftChangeStart ?? row.MnlScheduledStart.Value;

		// EvrRules.cs:39-40.
		if (row.IsExcuse == true || row.ScheduleTagGroupId == LeaveGroupId)
			return new DayResult(row, shiftDate, DayClassification.Excused, effectiveStart, null);

		// EvrRules.cs:47-48.
		if (row.ScheduleTagId is { } compliant && CompliantTagIds.Contains(compliant))
			return new DayResult(row, shiftDate, DayClassification.Compliant, effectiveStart, null);

		// EvrRules.cs:50-51.
		if (row.ScheduleTagId is { } notCounted && NotCountedTagIds.Contains(notCounted))
			return new DayResult(row, shiftDate, DayClassification.NotCounted, effectiveStart, null);

		// EvrRules.cs:53-54.
		if (row.ScheduleTagGroupId == AbsentGroupId)
			return new DayResult(row, shiftDate, DayClassification.Absence, effectiveStart, null);

		// EvrRules.cs:56-62: strictly greater-than, so arriving on the minute is on time. Grace decides whether the day
		// is late; the minutes counted are the full lateness, rounded up.
		if (row.MnlActualClockIn is { } clockIn && clockIn > effectiveStart.AddMinutes(graceMinutes))
		{
			var minutesLate = (int)Math.Ceiling((clockIn - effectiveStart).TotalMinutes);
			return new DayResult(row, shiftDate, DayClassification.Late, effectiveStart, minutesLate);
		}

		// EvrRules.cs:64-65: a missing punch with no Absent tag is not an absence under this policy.
		return new DayResult(row, shiftDate, DayClassification.OnTime, effectiveStart, null);
	}

	/// <summary>
	/// One result per department-local shift date, in date order (EvrRules.cs:68-82). Excused settles the whole day; a
	/// human classification (compliant, not counted) beats an inferred one; absence beats late. Ties go to the lower row id.
	/// </summary>
	public static IReadOnlyList<DayResult> PickDaily(IEnumerable<DayResult> results) =>
		results
			.GroupBy(r => r.ShiftDate)
			.Select(g => g.OrderBy(r => Precedence(r.Classification)).ThenBy(r => r.Row.Id).First())
			.OrderBy(r => r.ShiftDate)
			.ToList();

	/// <summary>Classify every row with the rule set's grace, then <see cref="PickDaily"/> (as Persistence/Applications/EvrDetectionService.cs:224 and EvrCertification.cs:26 did).</summary>
	public static IReadOnlyList<DayResult> ClassifyDays(IEnumerable<AttendanceRow> rows, int graceMinutes) =>
		PickDaily(rows.Select(r => Classify(r, graceMinutes)));

	// EvrRules.cs:89-99 (CwdAbsence, rank 1, not ported; the remaining ranks keep their order).
	private static int Precedence(DayClassification classification) => classification switch
	{
		DayClassification.Excused => 0,
		DayClassification.Compliant => 2,
		DayClassification.NotCounted => 3,
		DayClassification.Absence => 4,
		DayClassification.Late => 5,
		DayClassification.OnTime => 6,
		_ => 7,
	};

	/// <summary>Absences = Absence days; late count = Late days; late minutes = their minutes summed (EvrRules.cs:101-109).</summary>
	public static Counters Count(IEnumerable<DayResult> daily)
	{
		var list = daily.ToList();
		var lates = list.Where(d => d.Classification == DayClassification.Late).ToList();
		return new Counters(
			list.Count(d => d.Classification == DayClassification.Absence),
			lates.Count,
			lates.Sum(d => d.MinutesLate ?? 0));
	}

	/// <summary>
	/// The level is the highest level any ONE counter reaches: absences and late count at or above their bound, late
	/// minutes strictly above theirs; a null bound is off. Triggers are the counters that reached that level
	/// (EvrRules.cs:111-127).
	/// </summary>
	public static LevelResult ComputeLevel(Counters counters, RuleSetSnapshot rules)
	{
		var absence = HighestMet(rules, l => l.MinAbsences is { } min && counters.Absences >= min);
		var lateCount = HighestMet(rules, l => l.MinLateCount is { } min && counters.LateCount >= min);
		var lateMinutes = HighestMet(rules, l => l.MinLateMinutesExclusive is { } min && counters.LateMinutes > min);

		var level = Math.Max(absence, Math.Max(lateCount, lateMinutes));
		if (level == 0)
			return new LevelResult(0, TriggerCounter.None);

		var triggers = TriggerCounter.None;
		if (absence == level) triggers |= TriggerCounter.Absence;
		if (lateCount == level) triggers |= TriggerCounter.LateCount;
		if (lateMinutes == level) triggers |= TriggerCounter.LateMinutes;
		return new LevelResult(level, triggers);
	}

	// EvrRules.cs:129-130.
	private static int HighestMet(RuleSetSnapshot rules, Func<RuleLevel, bool> met) =>
		rules.Levels.Where(met).Select(l => l.Level).DefaultIfEmpty(0).Max();

	/// <summary>
	/// BR-EVR-006: level 0 scores like level 1; a level with no score is Below Certification Threshold; points =
	/// ScorePercent x ScoreWeightPercent / 100, rounded to 2 decimals (EvrRules.cs:132-141; Math.Round's default
	/// banker's rounding, as the old code).
	/// </summary>
	public static ScoreResult ComputeScore(int level, RuleSetSnapshot rules)
	{
		var rule = rules.Levels.Single(l => l.Level == (level == 0 ? 1 : level));
		if (rule.ScorePercent is null)
			return new ScoreResult(null, null, true);

		var points = Math.Round(rule.ScorePercent.Value * rules.ScoreWeightPercent / 100m, 2);
		return new ScoreResult(rule.ScorePercent, points, false);
	}

	/// <summary>
	/// The next threshold above <paramref name="current"/>, for the progress bars (EvrRules.cs:143-152). Exclusive bounds
	/// are reached when the counter goes PAST them, so the next one is the first the counter has not exceeded.
	/// </summary>
	public static int? NextBound(int current, IEnumerable<int?> bounds, bool exclusive) =>
		bounds
			.Where(b => b is not null)
			.Select(b => b!.Value)
			.Where(b => exclusive ? current <= b : current < b)
			.OrderBy(b => b)
			.Select(b => (int?)b)
			.FirstOrDefault();
}
