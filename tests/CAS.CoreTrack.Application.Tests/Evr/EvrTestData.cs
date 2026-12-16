using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// Rule set version 1 and attendance rows for the pure EVR tests. Ported from the old portal's
/// Core.Agile.OpsPortal.Web.Server.Tests/EvrAttendance/TestRules.cs (the CWD flag dropped, ruling R2).
/// </summary>
internal static class EvrTestData
{
	// Rule set v1, identical to the seed (BR-EVR-006; old database/evr_attendance/003_seed_rule_set_v1.sql).
	public static RuleSetSnapshot V1(int graceMinutes = 0, int settlementDays = 2) => new(
		RuleSetId: 1, Version: 1, GraceMinutes: graceMinutes, SettlementDays: settlementDays, ScoreWeightPercent: 40m,
		Levels:
		[
			new RuleLevel(1, 1, 1, 0, 100m, "Verbal Warning"),
			new RuleLevel(2, 2, 4, 60, 90m, "Written Warning"),
			new RuleLevel(3, 3, 7, 120, 80m, "Final Written Warning"),
			new RuleLevel(4, 5, 10, 180, null, "End of Probationary Employment / Non-Certification"),
		]);

	public static readonly DateOnly Day = new(2026, 10, 5);

	// 09:00 Manila on Day unless told otherwise.
	public static AttendanceRow Row(
		int id = 1,
		DateOnly? shiftDate = null,
		DateOnly? mnlShiftDate = null,
		DateTime? scheduledStart = null,
		bool noSchedule = false,
		DateTime? shiftChangeStart = null,
		DateTime? clockIn = null,
		int? tagId = null,
		int? tagGroupId = null,
		bool? isExcuse = null)
	{
		var date = shiftDate ?? Day;
		var start = noSchedule ? (DateTime?)null : scheduledStart ?? date.ToDateTime(new TimeOnly(9, 0));
		return new AttendanceRow(id, date, mnlShiftDate ?? date, start, shiftChangeStart, clockIn, tagId, null, tagGroupId, isExcuse);
	}

	public static DateTime At(int hour, int minute, int second = 0) =>
		Day.ToDateTime(new TimeOnly(hour, minute, second));

	/// <summary>An Absent-tagged (group 5) day, <paramref name="day"/> days after <see cref="Day"/>.</summary>
	public static DayResult Absent(int day) =>
		EvrDetection.Classify(Row(id: day, shiftDate: Day.AddDays(day), tagId: 13, tagGroupId: 5), 0);

	/// <summary>A day clocked in <paramref name="minutes"/> after a 09:00 start, <paramref name="day"/> days after <see cref="Day"/>.</summary>
	public static DayResult Late(int day, int minutes) =>
		EvrDetection.Classify(Row(
			id: 100 + day,
			shiftDate: Day.AddDays(day),
			scheduledStart: Day.AddDays(day).ToDateTime(new TimeOnly(9, 0)),
			clockIn: Day.AddDays(day).ToDateTime(new TimeOnly(9, 0)).AddMinutes(minutes)), 0);

	/// <summary>The occurrences a run planned, as the next run reads them back (ids 1..n).</summary>
	public static List<ExistingOccurrence> AsExisting(ReconcileResult result) =>
		result.Occurrences.Select((p, i) => new ExistingOccurrence(
			i + 1, p.ShiftDate, p.MnlShiftDate, p.OccurrenceType, p.SourceAttendanceLogId, p.ScheduleTagId,
			p.EffectiveStart, p.ActualClockIn, p.MinutesLate, p.CounterSequence)).ToList();
}
