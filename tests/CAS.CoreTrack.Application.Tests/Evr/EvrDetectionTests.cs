using CAS.CoreTrack.Application.Features.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrTestData;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-003 / BR-EVR-006: the pure detection engine. Ported from the old portal's EvrRulesTests.cs (the CWD cases,
/// :226-344, dropped by ruling R2), with the module doc's acceptance values.
/// </summary>
public class EvrDetectionTests
{
	// ---------- Classify ----------

	[Fact]
	public void BR_EVR_003_NoScheduledStart_IsNoShift() =>
		Assert.Equal(DayClassification.NoShift, EvrDetection.Classify(Row(noSchedule: true, tagGroupId: 5), 0).Classification);

	[Fact]
	public void BR_EVR_003_IsExcuse_BeatsAbsentTag() =>
		Assert.Equal(DayClassification.Excused, EvrDetection.Classify(Row(tagId: 13, tagGroupId: 5, isExcuse: true), 0).Classification);

	[Fact]
	public void BR_EVR_003_LeaveGroup_IsExcused() =>
		Assert.Equal(DayClassification.Excused, EvrDetection.Classify(Row(tagId: 3, tagGroupId: 2), 0).Classification);

	[Theory]
	[InlineData(19, 5)]
	[InlineData(21, 5)]
	[InlineData(23, 5)]
	[InlineData(27, 8)]
	public void BR_EVR_003_CompliantTag_IsNotCountedEvenInAbsentGroup(int tagId, int groupId)
	{
		var day = EvrDetection.Classify(Row(tagId: tagId, tagGroupId: groupId, clockIn: At(10, 0)), 0);
		Assert.Equal(DayClassification.Compliant, day.Classification);
		Assert.False(day.Counts);
	}

	[Fact]
	public void BR_EVR_003_Suspended_IsNotCounted()
	{
		var day = EvrDetection.Classify(Row(tagId: 25, tagGroupId: 5), 0);
		Assert.Equal(DayClassification.NotCounted, day.Classification);
		Assert.False(day.Counts);
	}

	[Theory]
	[InlineData(13)]
	[InlineData(26)]
	public void BR_EVR_003_AbsentGroupTag_IsAbsence(int tagId) =>
		Assert.Equal(DayClassification.Absence, EvrDetection.Classify(Row(tagId: tagId, tagGroupId: 5), 0).Classification);

	// BR-EVR-003: grace boundary, grace 0: on the minute is on time; one minute later is Late with 1 minute.
	[Fact]
	public void BR_EVR_003_OnTheMinute_IsOnTime() =>
		Assert.Equal(DayClassification.OnTime, EvrDetection.Classify(Row(clockIn: At(9, 0)), 0).Classification);

	[Fact]
	public void BR_EVR_003_OneMinuteLate_IsLateWithOneMinute()
	{
		var result = EvrDetection.Classify(Row(clockIn: At(9, 1)), 0);
		Assert.Equal(DayClassification.Late, result.Classification);
		Assert.Equal(1, result.MinutesLate);
	}

	[Fact]
	public void BR_EVR_003_TwentySecondsLate_CountsOneMinute()
	{
		var result = EvrDetection.Classify(Row(clockIn: At(9, 0, 20)), 0);
		Assert.Equal(DayClassification.Late, result.Classification);
		Assert.Equal(1, result.MinutesLate);
	}

	[Fact]
	public void BR_EVR_003_GraceBoundary_WithinGraceOnTime_PastGraceCountsFullMinutes()
	{
		Assert.Equal(DayClassification.OnTime, EvrDetection.Classify(Row(clockIn: At(9, 5)), 5).Classification);
		var late = EvrDetection.Classify(Row(clockIn: At(9, 6)), 5);
		Assert.Equal(DayClassification.Late, late.Classification);
		Assert.Equal(6, late.MinutesLate); // grace decides lateness, it is not subtracted
	}

	[Fact]
	public void BR_EVR_003_ShiftChangeLater_ArrivalBeforeNewStart_IsOnTime()
	{
		var result = EvrDetection.Classify(Row(shiftChangeStart: At(11, 0), clockIn: At(10, 30)), 0);
		Assert.Equal(DayClassification.OnTime, result.Classification);
		Assert.Equal(At(11, 0), result.EffectiveStart);
	}

	[Fact]
	public void BR_EVR_003_ShiftChangeLater_LateAgainstNewStart()
	{
		var result = EvrDetection.Classify(Row(shiftChangeStart: At(11, 0), clockIn: At(11, 15)), 0);
		Assert.Equal(DayClassification.Late, result.Classification);
		Assert.Equal(15, result.MinutesLate);
	}

	[Fact]
	public void BR_EVR_003_NoClockInAndNoTag_IsOnTime_NotAbsence() =>
		Assert.Equal(DayClassification.OnTime, EvrDetection.Classify(Row(clockIn: null), 0).Classification);

	[Fact]
	public void BR_EVR_003_AbsentTagWithLateClockIn_IsAbsence() =>
		Assert.Equal(DayClassification.Absence, EvrDetection.Classify(Row(tagId: 13, tagGroupId: 5, clockIn: At(10, 0)), 0).Classification);

	[Fact]
	public void BR_EVR_003_UsesDepartmentShiftDate_NotManilaDate()
	{
		var result = EvrDetection.Classify(Row(shiftDate: new DateOnly(2026, 10, 3), mnlShiftDate: new DateOnly(2026, 10, 4)), 0);
		Assert.Equal(new DateOnly(2026, 10, 3), result.ShiftDate);
	}

	[Fact]
	public void BR_EVR_003_NoShiftDate_FallsBackToManilaDate()
	{
		var row = new AttendanceRow(9, null, new DateOnly(2026, 10, 4), At(9, 0), null, null, null, null, null, null);
		Assert.Equal(new DateOnly(2026, 10, 4), EvrDetection.Classify(row, 0).ShiftDate);
	}

	[Fact]
	public void BR_EVR_003_NoDatesAtAll_Throws() =>
		Assert.Throws<ArgumentException>(() => EvrDetection.Classify(
			new AttendanceRow(9, null, null, At(9, 0), null, null, null, null, null, null), 0));

	// ---------- PickDaily ----------

	[Fact]
	public void BR_EVR_003_PickDaily_AbsenceBeatsLateOnSameDate()
	{
		var late = EvrDetection.Classify(Row(id: 1, clockIn: At(9, 30)), 0);
		var absent = EvrDetection.Classify(Row(id: 2, tagId: 13, tagGroupId: 5), 0);
		var daily = EvrDetection.PickDaily([late, absent]);
		Assert.Single(daily);
		Assert.Equal(DayClassification.Absence, daily[0].Classification);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_ExcusedSuppressesTheWholeDay()
	{
		var absent = EvrDetection.Classify(Row(id: 1, tagId: 13, tagGroupId: 5), 0);
		var excused = EvrDetection.Classify(Row(id: 2, isExcuse: true), 0);
		Assert.Equal(DayClassification.Excused, EvrDetection.PickDaily([absent, excused])[0].Classification);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_LateBeatsNoShiftRowOnSameDate()
	{
		var noShift = EvrDetection.Classify(Row(id: 1, noSchedule: true), 0);
		var late = EvrDetection.Classify(Row(id: 2, clockIn: At(9, 10)), 0);
		Assert.Equal(DayClassification.Late, EvrDetection.PickDaily([noShift, late])[0].Classification);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_CompliantBeatsAbsenceOnSameDate()
	{
		var absent = EvrDetection.Classify(Row(id: 1, tagId: 13, tagGroupId: 5), 0);
		var compliant = EvrDetection.Classify(Row(id: 2, tagId: 19, tagGroupId: 5), 0);
		Assert.Equal(DayClassification.Compliant, EvrDetection.PickDaily([absent, compliant])[0].Classification);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_NotCountedBeatsAbsenceOnSameDate()
	{
		var absent = EvrDetection.Classify(Row(id: 1, tagId: 13, tagGroupId: 5), 0);
		var suspended = EvrDetection.Classify(Row(id: 2, tagId: 25, tagGroupId: 5), 0);
		Assert.Equal(DayClassification.NotCounted, EvrDetection.PickDaily([absent, suspended])[0].Classification);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_LateBeatsOnTimeOnSameDate()
	{
		var onTime = EvrDetection.Classify(Row(id: 1, clockIn: At(9, 0)), 0);
		var late = EvrDetection.Classify(Row(id: 2, clockIn: At(9, 30)), 0);
		Assert.Equal(DayClassification.Late, EvrDetection.PickDaily([onTime, late])[0].Classification);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_SameClassification_LowerRowIdWins()
	{
		var second = EvrDetection.Classify(Row(id: 7, clockIn: At(9, 30)), 0);
		var first = EvrDetection.Classify(Row(id: 3, clockIn: At(9, 10)), 0);
		Assert.Equal(3, EvrDetection.PickDaily([second, first])[0].Row.Id);
	}

	[Fact]
	public void BR_EVR_003_PickDaily_ReturnsOnePerDate_InDateOrder()
	{
		var d2 = EvrDetection.Classify(Row(id: 1, shiftDate: Day.AddDays(1), clockIn: At(9, 0)), 0);
		var d1 = EvrDetection.Classify(Row(id: 2, shiftDate: Day, clockIn: At(9, 0)), 0);
		var daily = EvrDetection.PickDaily([d2, d1]);
		Assert.Equal(new[] { Day, Day.AddDays(1) }, daily.Select(d => d.ShiftDate));
	}

	[Fact]
	public void BR_EVR_003_ClassifyDays_UsesTheGrace()
	{
		var daily = EvrDetection.ClassifyDays([Row(id: 1, clockIn: At(9, 5)), Row(id: 2, shiftDate: Day.AddDays(1), clockIn: Day.AddDays(1).ToDateTime(new TimeOnly(9, 6)))], 5);
		Assert.Equal(new[] { DayClassification.OnTime, DayClassification.Late }, daily.Select(d => d.Classification));
	}

	// ---------- Count / ComputeLevel ----------

	private static LevelResult Level(int absences, int lates, int minutes) =>
		EvrDetection.ComputeLevel(new Counters(absences, lates, minutes), V1());

	[Fact]
	public void BR_EVR_003_Nothing_IsLevel0()
	{
		var result = Level(0, 0, 0);
		Assert.Equal(0, result.Level);
		Assert.Equal(TriggerCounter.None, result.Triggers);
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(2, 2)]
	[InlineData(3, 3)]
	[InlineData(4, 3)]
	[InlineData(5, 4)]
	public void BR_EVR_003_Level_FromAbsences(int absences, int expected) => Assert.Equal(expected, Level(absences, 0, 0).Level);

	[Theory]
	[InlineData(1, 1)]
	[InlineData(3, 1)]
	[InlineData(4, 2)]
	[InlineData(6, 2)]
	[InlineData(7, 3)]
	[InlineData(9, 3)]
	[InlineData(10, 4)]
	public void BR_EVR_003_Level_FromLateCount(int lates, int expected) => Assert.Equal(expected, Level(0, lates, 0).Level);

	// BR-EVR-003: late minutes count strictly above the bound: 60 is level 1, 61 is level 2.
	[Theory]
	[InlineData(1, 1)]
	[InlineData(60, 1)]
	[InlineData(61, 2)]
	[InlineData(120, 2)]
	[InlineData(121, 3)]
	[InlineData(180, 3)]
	[InlineData(181, 4)]
	// One late arrival is always Level 1 from the count, so the minutes total alone drives levels 2-4 here.
	public void BR_EVR_003_Level_FromLateMinutes(int minutes, int expected) => Assert.Equal(expected, Level(0, 1, minutes).Level);

	[Fact]
	public void BR_EVR_003_ThreeLatesOf60Minutes_IsLevel1_61IsLevel2()
	{
		Assert.Equal(1, Level(0, 3, 60).Level);
		Assert.Equal(2, Level(0, 3, 61).Level);
	}

	[Fact]
	public void BR_EVR_003_FourLatesOfOneMinute_IsLevel2() => Assert.Equal(2, Level(0, 4, 4).Level);

	[Fact]
	public void BR_EVR_003_OneAbsenceAndFourLates_IsLevel2_TriggeredByLateCount()
	{
		var result = Level(1, 4, 10);
		Assert.Equal(2, result.Level);
		Assert.Equal(TriggerCounter.LateCount, result.Triggers);
	}

	[Fact]
	public void BR_EVR_003_TwoLatesButOver120Minutes_IsLevel3_FromMinutes()
	{
		var result = Level(0, 2, 150);
		Assert.Equal(3, result.Level);
		Assert.Equal(TriggerCounter.LateMinutes, result.Triggers);
	}

	[Fact]
	public void BR_EVR_003_TiedCounters_ReportsBothTriggers() =>
		Assert.Equal(TriggerCounter.Absence | TriggerCounter.LateCount, Level(2, 4, 10).Triggers);

	// The stored text is the flag names joined by ", " (module doc: "Absence, LateCount, LateMinutes").
	[Fact]
	public void BR_EVR_003_TriggerText_IsTheFlagNames() =>
		Assert.Equal("Absence, LateCount, LateMinutes", Level(1, 1, 5).Triggers.ToString());

	[Fact]
	public void BR_EVR_003_NullBoundDisablesCounter()
	{
		var rules = V1() with { Levels = V1().Levels.Select(l => l with { MinLateMinutesExclusive = null }).ToList() };
		Assert.Equal(1, EvrDetection.ComputeLevel(new Counters(0, 2, 500), rules).Level);
	}

	[Fact]
	public void BR_EVR_003_Count_CountsAbsencesLatesAndLateMinutes()
	{
		var days = new[]
		{
			EvrDetection.Classify(Row(id: 1, shiftDate: Day, tagGroupId: 5, tagId: 13), 0),
			EvrDetection.Classify(Row(id: 2, shiftDate: Day.AddDays(1), scheduledStart: Day.AddDays(1).ToDateTime(new TimeOnly(9, 0)), clockIn: Day.AddDays(1).ToDateTime(new TimeOnly(9, 20))), 0),
			EvrDetection.Classify(Row(id: 3, shiftDate: Day.AddDays(2), scheduledStart: Day.AddDays(2).ToDateTime(new TimeOnly(9, 0)), clockIn: Day.AddDays(2).ToDateTime(new TimeOnly(9, 5))), 0),
		};
		Assert.Equal(new Counters(1, 2, 25), EvrDetection.Count(days));
	}

	// ---------- Score (BR-EVR-006) ----------

	[Theory]
	[InlineData(0, 100, 40)]
	[InlineData(1, 100, 40)]
	[InlineData(2, 90, 36)]
	[InlineData(3, 80, 32)]
	public void BR_EVR_006_Score_Levels0To3(int level, int percent, int points)
	{
		var score = EvrDetection.ComputeScore(level, V1());
		Assert.Equal((decimal?)percent, score.Percent);
		Assert.Equal((decimal?)points, score.Points);
		Assert.False(score.BelowThreshold);
	}

	[Fact]
	public void BR_EVR_006_Score_Level4_IsBelowThresholdWithNoNumber()
	{
		var score = EvrDetection.ComputeScore(4, V1());
		Assert.True(score.BelowThreshold);
		Assert.Null(score.Percent);
		Assert.Null(score.Points);
	}

	[Fact]
	public void BR_EVR_006_Score_PointsRoundToTwoDecimals()
	{
		var rules = V1() with { ScoreWeightPercent = 33.33m };
		Assert.Equal(30.00m, EvrDetection.ComputeScore(2, rules).Points); // 90 x 33.33 / 100 = 29.997
	}

	// ---------- Window / Cutoff / NextBound ----------

	[Fact]
	public void BR_EVR_003_Window_Is90DaysInclusive()
	{
		var (start, end) = EvrDetection.Window(new DateOnly(2026, 10, 1));
		Assert.Equal(new DateOnly(2026, 10, 1), start);
		Assert.Equal(new DateOnly(2026, 12, 29), end);
		Assert.Equal(90, end.DayNumber - start.DayNumber + 1);
	}

	[Fact]
	public void BR_EVR_003_Cutoff_IsTodayMinusSettlement_WhileWindowOpen() =>
		Assert.Equal(new DateOnly(2026, 10, 11), EvrDetection.Cutoff(new DateOnly(2026, 12, 29), new DateOnly(2026, 10, 13), 2));

	[Fact]
	public void BR_EVR_003_Cutoff_IsWindowEnd_OnceWindowClosed() =>
		Assert.Equal(new DateOnly(2026, 12, 29), EvrDetection.Cutoff(new DateOnly(2026, 12, 29), new DateOnly(2027, 1, 15), 2));

	[Fact]
	public void BR_EVR_003_Cutoff_SettlementEdge_LandsOnWindowEnd() =>
		Assert.Equal(new DateOnly(2026, 12, 29), EvrDetection.Cutoff(new DateOnly(2026, 12, 29), new DateOnly(2026, 12, 31), 2));

	[Fact]
	public void BR_EVR_003_Cutoff_ZeroSettlement_IsToday() =>
		Assert.Equal(new DateOnly(2026, 10, 13), EvrDetection.Cutoff(new DateOnly(2026, 12, 29), new DateOnly(2026, 10, 13), 0));

	[Fact]
	public void NextBound_Inclusive_ReturnsNextHigherBound() =>
		Assert.Equal(3, EvrDetection.NextBound(2, [1, 2, 3, 5], exclusive: false));

	[Fact]
	public void NextBound_Exclusive_ReturnsBoundStillNotExceeded()
	{
		Assert.Equal(120, EvrDetection.NextBound(75, [0, 60, 120, 180], exclusive: true));
		Assert.Equal(60, EvrDetection.NextBound(60, [0, 60, 120, 180], exclusive: true));
		Assert.Equal(0, EvrDetection.NextBound(0, [0, 60, 120, 180], exclusive: true));
	}

	[Fact]
	public void NextBound_PastAll_IsNull() =>
		Assert.Null(EvrDetection.NextBound(6, [1, 2, 3, 5], exclusive: false));

	[Fact]
	public void NextBound_IgnoresSwitchedOffBounds() =>
		Assert.Null(EvrDetection.NextBound(0, [null, null], exclusive: false));
}
