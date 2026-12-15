namespace CAS.CoreTrack.Application.Features.Evr;

// The pure detection engine's inputs and outputs (BR-EVR-003). Ported from the old portal's
// Core/Helpers/EvrAttendance/EvrModels.cs:3-46, Training policy only (ruling R2): the CwdAbsence classification,
// AttendanceRow.IsCwd and DayResult.IsCwdOffense are not ported.

/// <summary>How one attendance row (or, after <see cref="EvrDetection.PickDaily"/>, one shift date) is classified.</summary>
public enum DayClassification { NoShift, Excused, Compliant, NotCounted, Absence, Late, OnTime }

/// <summary>
/// One <c>app.ShiftAttendanceLogsView</c> row, flattened for the pure engine (EvrModels.cs:5-17). Times are the Mnl*
/// (Manila) mirrors; <see cref="ShiftDate"/> is department-local.
/// </summary>
public sealed record AttendanceRow(
	int Id,
	DateOnly? ShiftDate,
	DateOnly? MnlShiftDate,
	DateTime? MnlScheduledStart,
	DateTime? MnlShiftChangeStart,
	DateTime? MnlActualClockIn,
	int? ScheduleTagId,
	string? ScheduleTagName,
	int? ScheduleTagGroupId,
	bool? IsExcuse);

/// <summary>A classified row (EvrModels.cs:19-31). <see cref="ShiftDate"/> is the department-local day the occurrence counts on.</summary>
public sealed record DayResult(
	AttendanceRow Row,
	DateOnly ShiftDate,
	DayClassification Classification,
	DateTime? EffectiveStart,
	int? MinutesLate)
{
	/// <summary>Only Absence and Late days count (EvrModels.cs:27).</summary>
	public bool Counts => Classification is DayClassification.Absence or DayClassification.Late;
}

/// <summary>One level of a rule set (EvrModels.cs:33-34). A null bound switches that counter off for the level.</summary>
public sealed record RuleLevel(
	int Level, int? MinAbsences, int? MinLateCount, int? MinLateMinutesExclusive, decimal? ScorePercent, string SanctionName);

/// <summary>The rule set an enrolment is bound to, as the engine reads it (EvrModels.cs:36-37). Levels ordered by level.</summary>
public sealed record RuleSetSnapshot(
	int RuleSetId, int Version, int GraceMinutes, int SettlementDays, decimal ScoreWeightPercent, IReadOnlyList<RuleLevel> Levels);

/// <summary>The three counters (EvrModels.cs:39).</summary>
public sealed record Counters(int Absences, int LateCount, int LateMinutes);

/// <summary>
/// The counters that reached the level (EvrModels.cs:41-42). Stored as <c>ToString()</c>, so the stored text is the
/// flag names joined by ", " (for example "Absence, LateCount, LateMinutes"), as the old portal stored it.
/// </summary>
[Flags]
public enum TriggerCounter { None = 0, Absence = 1, LateCount = 2, LateMinutes = 4 }

/// <summary>The level reached and the counters that reached it (EvrModels.cs:44).</summary>
public sealed record LevelResult(int Level, TriggerCounter Triggers);

/// <summary>The attendance score (EvrModels.cs:46). Below threshold = no percent and no points.</summary>
public sealed record ScoreResult(decimal? Percent, decimal? Points, bool BelowThreshold);
