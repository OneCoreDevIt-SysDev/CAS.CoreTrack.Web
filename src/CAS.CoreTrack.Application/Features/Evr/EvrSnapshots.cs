using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The entities as the pure engine reads them. Ported from the old portal's Persistence/Helpers/EvrMappings.cs:11-24
/// (AttendanceRow.IsCwd dropped, ruling R2).
/// </summary>
public static class EvrSnapshots
{
	/// <summary>An <c>evr.RuleSets</c> row with its levels (load them) as a <see cref="RuleSetSnapshot"/>, levels in order (EvrMappings.cs:11-20).</summary>
	public static RuleSetSnapshot ToSnapshot(this EvrRuleSet ruleSet) => new(
		ruleSet.RuleSetId,
		ruleSet.Version,
		ruleSet.GraceMinutes,
		ruleSet.SettlementDays,
		ruleSet.ScoreWeightPercent,
		ruleSet.Levels
			.OrderBy(l => l.Level)
			.Select(l => new RuleLevel(l.Level, l.MinAbsences, l.MinLateCount, l.MinLateMinutesExclusive, l.ScorePercent, l.SanctionName))
			.ToList());

	/// <summary>An <c>app.ShiftAttendanceLogsView</c> row as an <see cref="AttendanceRow"/> (EvrMappings.cs:22-24).</summary>
	public static AttendanceRow ToRow(this VwEvrShiftAttendanceLog log) => new(
		log.Id, log.ShiftDate, log.MnlShiftDate, log.MnlScheduledStart, log.MnlShiftChangeStart, log.MnlActualClockIn,
		log.ScheduleTagId, log.ScheduleTagName, log.ScheduleTagGroupId, log.IsExcuse);
}
