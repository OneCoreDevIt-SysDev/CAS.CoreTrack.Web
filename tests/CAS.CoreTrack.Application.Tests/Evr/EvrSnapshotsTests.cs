using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>The entity-to-engine adapters (old Persistence/Helpers/EvrMappings.cs:11-24).</summary>
public class EvrSnapshotsTests
{
	[Fact]
	public void ToSnapshot_CopiesTheRuleSet_LevelsInOrder()
	{
		var ruleSet = new EvrRuleSet
		{
			RuleSetId = 7, Version = 3, GraceMinutes = 5, SettlementDays = 1, ScoreWeightPercent = 40m,
			Levels =
			[
				new EvrRuleLevel { Level = 2, MinAbsences = 2, MinLateCount = 4, MinLateMinutesExclusive = 60, ScorePercent = 90m, SanctionName = "Written Warning" },
				new EvrRuleLevel { Level = 1, MinAbsences = 1, MinLateCount = 1, MinLateMinutesExclusive = 0, ScorePercent = 100m, SanctionName = "Verbal Warning" },
			],
		};

		var snapshot = ruleSet.ToSnapshot();

		Assert.Equal((7, 3, 5, 1, 40m), (snapshot.RuleSetId, snapshot.Version, snapshot.GraceMinutes, snapshot.SettlementDays, snapshot.ScoreWeightPercent));
		Assert.Equal(new[] { 1, 2 }, snapshot.Levels.Select(l => l.Level));
		Assert.Equal(new RuleLevel(2, 2, 4, 60, 90m, "Written Warning"), snapshot.Levels[1]);
	}

	[Fact]
	public void ToRow_CopiesTheAttendanceLog()
	{
		var log = new VwEvrShiftAttendanceLog
		{
			Id = 11, EmployeeId = 5, ShiftDate = new DateOnly(2026, 10, 5), MnlShiftDate = new DateOnly(2026, 10, 6),
			MnlScheduledStart = new DateTime(2026, 10, 5, 9, 0, 0), MnlShiftChangeStart = new DateTime(2026, 10, 5, 10, 0, 0),
			MnlActualClockIn = new DateTime(2026, 10, 5, 10, 3, 0), ScheduleTagId = 13, ScheduleTagName = "ABSENT", ScheduleTagGroupId = 5, IsExcuse = false,
		};

		Assert.Equal(
			new AttendanceRow(11, log.ShiftDate, log.MnlShiftDate, log.MnlScheduledStart, log.MnlShiftChangeStart, log.MnlActualClockIn, 13, "ABSENT", 5, false),
			log.ToRow());
	}
}
