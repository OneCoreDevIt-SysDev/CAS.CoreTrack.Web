using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

// Inputs and outputs of EvrReconciler. Ported from the old portal's Core/Helpers/EvrAttendance/EvrReconciler.cs:3-27.

/// <summary>An <c>evr.Occurrences</c> row of the enrolment, as the reconciler reads it.</summary>
public sealed record ExistingOccurrence(
	int Id, DateOnly ShiftDate, DateOnly? MnlShiftDate, string OccurrenceType, int SourceAttendanceLogId, int? ScheduleTagId,
	DateTime? EffectiveStart, DateTime? ActualClockIn, int? MinutesLate, int CounterSequence);

/// <summary>An <c>evr.LevelEvents</c> row of the enrolment (every status). Status is one of <see cref="EvrLevelEventStatus"/>.</summary>
public sealed record ExistingEvent(int Id, int Level, string Status);

/// <summary>
/// One occurrence the run keeps: insert it (<see cref="ExistingId"/> null), update the existing row in place, or
/// nothing when <see cref="IsChanged"/> is false. <see cref="OccurrenceType"/> is one of <see cref="EvrOccurrenceType"/>.
/// </summary>
public sealed record PlannedOccurrence(
	int? ExistingId, DateOnly ShiftDate, DateOnly? MnlShiftDate, string OccurrenceType, int SourceAttendanceLogId, int? ScheduleTagId,
	DateTime? EffectiveStart, DateTime? ActualClockIn, int? MinutesLate, int CounterSequence, bool IsChanged);

/// <summary>A counted day and its type, as the level event and EVR snapshot list them (OccurrenceDatesJson).</summary>
public sealed record OccurrenceDate(DateOnly Date, string Type);

/// <summary>
/// A level event to create (status Pending). <see cref="SkippedLevels"/> is "baseline + 1 .. level - 1" comma
/// separated, or null; <see cref="Triggers"/> is stored as its <c>ToString()</c>.
/// </summary>
public sealed record NewLevelEvent(
	int Level, int PreviousLevel, string? SkippedLevels, TriggerCounter Triggers, Counters Counters, IReadOnlyList<OccurrenceDate> OccurrenceDates);

/// <summary>
/// What one run changes for one trainee's occurrences, counters and level events. <see cref="EventIdsToWithdraw"/>
/// become Withdrawn and <see cref="EventIdsToFlag"/> NeedsReview; <see cref="HighestLevelReached"/> is for
/// <c>evr.TraineeStatuses</c>.
/// </summary>
public sealed record ReconcileResult(
	IReadOnlyList<PlannedOccurrence> Occurrences,
	IReadOnlyList<int> OccurrenceIdsToDelete,
	Counters Counters,
	LevelResult Level,
	ScoreResult Score,
	NewLevelEvent? NewEvent,
	IReadOnlyList<int> EventIdsToWithdraw,
	IReadOnlyList<int> EventIdsToFlag,
	int HighestLevelReached);

/// <summary>
/// BR-EVR-003: decides what one detection run changes for one trainee's occurrences and level events. Pure: the
/// caller loads the inputs and applies the result, so re-running with the same inputs changes nothing. Ported from
/// the old portal's Core/Helpers/EvrAttendance/EvrReconciler.cs:29-97. <see cref="EvrTraineePlanner"/> composes it
/// with <see cref="EvrDraftPlanner"/>.
/// </summary>
public static class EvrReconciler
{
	/// <param name="daily">The trainee's days, one per shift date (<see cref="EvrDetection.ClassifyDays"/>), up to the cutoff.</param>
	/// <param name="existingOccurrences">The enrolment's occurrences; at most one per shift date (the table's unique key).</param>
	/// <param name="existingEvents">The enrolment's level events, every status.</param>
	/// <param name="rules">The enrolment's rule set.</param>
	public static ReconcileResult Reconcile(
		IReadOnlyList<DayResult> daily,
		IReadOnlyList<ExistingOccurrence> existingOccurrences,
		IReadOnlyList<ExistingEvent> existingEvents,
		RuleSetSnapshot rules)
	{
		// EvrReconciler.cs:39-56: one occurrence per counted day; absences and lates numbered separately, in date order.
		var counting = daily.Where(d => d.Counts).OrderBy(d => d.ShiftDate).ToList();
		var existingByDate = existingOccurrences.ToDictionary(o => o.ShiftDate);

		var planned = new List<PlannedOccurrence>();
		int absenceSequence = 0, lateSequence = 0;
		foreach (var day in counting)
		{
			var isAbsence = day.Classification == DayClassification.Absence;
			var type = isAbsence ? EvrOccurrenceType.Absence : EvrOccurrenceType.Late;
			var sequence = isAbsence ? ++absenceSequence : ++lateSequence;
			existingByDate.TryGetValue(day.ShiftDate, out var existing);

			var plan = new PlannedOccurrence(
				existing?.Id, day.ShiftDate, day.Row.MnlShiftDate, type, day.Row.Id, day.Row.ScheduleTagId,
				day.EffectiveStart, day.Row.MnlActualClockIn, isAbsence ? null : day.MinutesLate, sequence, IsChanged: false);

			planned.Add(plan with { IsChanged = existing is null || Differs(existing, plan) });
		}

		// EvrReconciler.cs:58-59: a day that no longer counts loses its occurrence.
		var keptDates = counting.Select(d => d.ShiftDate).ToHashSet();
		var toDelete = existingOccurrences.Where(o => !keptDates.Contains(o.ShiftDate)).Select(o => o.Id).ToList();

		// EvrReconciler.cs:61-63.
		var counters = EvrDetection.Count(daily);
		var level = EvrDetection.ComputeLevel(counters, rules);
		var score = EvrDetection.ComputeScore(level.Level, rules);

		// EvrReconciler.cs:65-70: events above the level a correction brought the trainee down to: Pending ones are
		// withdrawn (their drafts go), Consumed ones are flagged - an EVR already acted on is never changed silently.
		var live = existingEvents.Where(e => e.Status != EvrLevelEventStatus.Withdrawn).ToList();
		var withdraw = live.Where(e => e.Level > level.Level && e.Status == EvrLevelEventStatus.Pending).Select(e => e.Id).ToList();
		var flag = live.Where(e => e.Level > level.Level && e.Status == EvrLevelEventStatus.Consumed).Select(e => e.Id).ToList();
		var baseline = live.Where(e => !withdraw.Contains(e.Id)).Select(e => e.Level).DefaultIfEmpty(0).Max();

		// EvrReconciler.cs:72-83: a new event only above the baseline; the levels jumped over are recorded, not drafted.
		NewLevelEvent? newEvent = null;
		if (level.Level > baseline)
		{
			var skipped = Enumerable.Range(baseline + 1, level.Level - baseline - 1).ToList();
			newEvent = new NewLevelEvent(
				level.Level,
				baseline,
				skipped.Count == 0 ? null : string.Join(",", skipped),
				level.Triggers,
				counters,
				planned.Select(p => new OccurrenceDate(p.ShiftDate, p.OccurrenceType)).ToList());
		}

		// EvrReconciler.cs:85.
		return new ReconcileResult(planned, toDelete, counters, level, score, newEvent, withdraw, flag, Math.Max(baseline, level.Level));
	}

	// EvrReconciler.cs:88-96.
	private static bool Differs(ExistingOccurrence existing, PlannedOccurrence plan) =>
		existing.OccurrenceType != plan.OccurrenceType
		|| existing.MnlShiftDate != plan.MnlShiftDate
		|| existing.SourceAttendanceLogId != plan.SourceAttendanceLogId
		|| existing.ScheduleTagId != plan.ScheduleTagId
		|| existing.EffectiveStart != plan.EffectiveStart
		|| existing.ActualClockIn != plan.ActualClockIn
		|| existing.MinutesLate != plan.MinutesLate
		|| existing.CounterSequence != plan.CounterSequence;
}
