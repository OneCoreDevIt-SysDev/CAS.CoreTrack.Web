using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrTestData;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>BR-EVR-003: occurrences, counters and level events for one run. Ported from the old portal's EvrReconcilerTests.cs.</summary>
public class EvrReconcilerTests
{
	[Fact]
	public void BR_EVR_003_NoSettledDays_GivesCleanStatus()
	{
		var result = EvrReconciler.Reconcile([], [], [], V1());
		Assert.Equal(0, result.Level.Level);
		Assert.Null(result.NewEvent);
		Assert.Empty(result.Occurrences);
		Assert.Equal((decimal?)100m, result.Score.Percent);
		Assert.Equal(0, result.HighestLevelReached);
	}

	// Module doc BR-EVR-003, first case: one settled Absence day -> counters 1/0/0, Level 1, PreviousLevel 0, no skip, "Absence".
	[Fact]
	public void BR_EVR_003_FirstAbsence_CreatesLevel1Event()
	{
		var result = EvrReconciler.Reconcile([Absent(0)], [], [], V1());
		Assert.Equal(1, result.Level.Level);
		Assert.Equal(new Counters(1, 0, 0), result.Counters);
		Assert.NotNull(result.NewEvent);
		Assert.Equal(1, result.NewEvent!.Level);
		Assert.Equal(0, result.NewEvent.PreviousLevel);
		Assert.Null(result.NewEvent.SkippedLevels);
		Assert.Equal(TriggerCounter.Absence, result.NewEvent.Triggers);
		Assert.Equal("Absence", result.NewEvent.Triggers.ToString());
		Assert.Equal((decimal?)100m, result.Score.Percent);
		Assert.Equal((decimal?)40m, result.Score.Points);
		Assert.Single(result.Occurrences);
		Assert.True(result.Occurrences[0].IsChanged);
		Assert.Null(result.Occurrences[0].ExistingId);
	}

	[Fact]
	public void BR_EVR_003_Rerun_IsIdempotent()
	{
		var daily = new[] { Absent(0), Late(1, 10), Late(2, 5) };
		var first = EvrReconciler.Reconcile(daily, [], [], V1());
		var events = new List<ExistingEvent> { new(1, first.NewEvent!.Level, EvrLevelEventStatus.Pending) };

		var second = EvrReconciler.Reconcile(daily, AsExisting(first), events, V1());

		Assert.All(second.Occurrences, o => Assert.False(o.IsChanged));
		Assert.Empty(second.OccurrenceIdsToDelete);
		Assert.Null(second.NewEvent);
		Assert.Empty(second.EventIdsToWithdraw);
		Assert.Empty(second.EventIdsToFlag);
	}

	[Fact]
	public void BR_EVR_003_SameLevelOccurrence_NoNewEvent()
	{
		var first = EvrReconciler.Reconcile([Late(0, 5)], [], [], V1());
		var events = new List<ExistingEvent> { new(1, 1, EvrLevelEventStatus.Pending) };
		var second = EvrReconciler.Reconcile([Late(0, 5), Late(1, 5)], AsExisting(first), events, V1());
		Assert.Equal(1, second.Level.Level);
		Assert.Null(second.NewEvent);
		Assert.Equal(2, second.Occurrences.Count(o => o.OccurrenceType == EvrOccurrenceType.Late));
	}

	[Fact]
	public void BR_EVR_003_JumpL1ToL3_CreatesSingleL3EventWithSkipped2()
	{
		var events = new List<ExistingEvent> { new(1, 1, EvrLevelEventStatus.Consumed) };
		var result = EvrReconciler.Reconcile([Absent(0), Absent(1), Absent(2)], [], events, V1());
		Assert.Equal(3, result.NewEvent!.Level);
		Assert.Equal(1, result.NewEvent.PreviousLevel);
		Assert.Equal("2", result.NewEvent.SkippedLevels);
		Assert.Equal(3, result.HighestLevelReached);
	}

	[Fact]
	public void BR_EVR_003_FirstRunStraightToLevel3_NotesSkipped1And2() =>
		Assert.Equal("1,2", EvrReconciler.Reconcile([Absent(0), Absent(1), Absent(2)], [], [], V1()).NewEvent!.SkippedLevels);

	[Fact]
	public void BR_EVR_003_DayLaterExcused_RemovesOccurrence_WithdrawsPendingEvent()
	{
		var first = EvrReconciler.Reconcile([Absent(0), Absent(1)], [], [], V1());
		var existing = AsExisting(first);
		var events = new List<ExistingEvent> { new(10, 1, EvrLevelEventStatus.Consumed), new(11, 2, EvrLevelEventStatus.Pending) };

		// Day 1 is now excused, so only day 0 still counts.
		var result = EvrReconciler.Reconcile([Absent(0)], existing, events, V1());

		Assert.Equal(1, result.Level.Level);
		Assert.Equal(new[] { existing[1].Id }, result.OccurrenceIdsToDelete);
		Assert.Equal(new[] { 11 }, result.EventIdsToWithdraw);
		Assert.Empty(result.EventIdsToFlag);
		Assert.Null(result.NewEvent);
		Assert.Equal(1, result.HighestLevelReached);
	}

	[Fact]
	public void BR_EVR_003_ConsumedEventAboveLevel_IsFlaggedNotWithdrawn()
	{
		var events = new List<ExistingEvent> { new(10, 1, EvrLevelEventStatus.Consumed), new(11, 2, EvrLevelEventStatus.Consumed) };
		var result = EvrReconciler.Reconcile([Absent(0)], [], events, V1());
		Assert.Equal(new[] { 11 }, result.EventIdsToFlag);
		Assert.Empty(result.EventIdsToWithdraw);
		Assert.Equal(2, result.HighestLevelReached);
		Assert.Null(result.NewEvent);
	}

	[Fact]
	public void BR_EVR_003_WithdrawnEventLevelReachedAgain_RaisesNewEvent()
	{
		var events = new List<ExistingEvent> { new(10, 1, EvrLevelEventStatus.Consumed), new(11, 2, EvrLevelEventStatus.Withdrawn) };
		var result = EvrReconciler.Reconcile([Absent(0), Absent(1)], [], events, V1());
		Assert.Equal(2, result.NewEvent!.Level);
		Assert.Equal(1, result.NewEvent.PreviousLevel);
	}

	[Fact]
	public void BR_EVR_003_TypeChangeOnSameDate_UpdatesInPlace()
	{
		var first = EvrReconciler.Reconcile([Late(0, 5)], [], [], V1());
		var existing = AsExisting(first);
		var absentSameDay = EvrDetection.Classify(Row(id: 999, shiftDate: Day, tagId: 13, tagGroupId: 5), 0);

		var result = EvrReconciler.Reconcile([absentSameDay], existing, [new(1, 1, EvrLevelEventStatus.Pending)], V1());

		Assert.Empty(result.OccurrenceIdsToDelete);
		var planned = Assert.Single(result.Occurrences);
		Assert.Equal(existing[0].Id, planned.ExistingId);
		Assert.True(planned.IsChanged);
		Assert.Equal(EvrOccurrenceType.Absence, planned.OccurrenceType);
		Assert.Null(planned.MinutesLate);
	}

	[Fact]
	public void BR_EVR_003_CounterSequenceNumbersAbsencesAndLatesSeparately()
	{
		var result = EvrReconciler.Reconcile([Absent(0), Late(1, 5), Absent(2), Late(3, 5)], [], [], V1());
		Assert.Equal(new[] { 1, 1, 2, 2 }, result.Occurrences.Select(o => o.CounterSequence));
	}

	[Fact]
	public void BR_EVR_003_NonCountingDaysAreIgnored()
	{
		var onTime = EvrDetection.Classify(Row(id: 5, shiftDate: Day.AddDays(5), scheduledStart: Day.AddDays(5).ToDateTime(new TimeOnly(9, 0)), clockIn: Day.AddDays(5).ToDateTime(new TimeOnly(9, 0))), 0);
		var result = EvrReconciler.Reconcile([onTime], [], [], V1());
		Assert.Empty(result.Occurrences);
		Assert.Equal(0, result.Level.Level);
	}

	[Fact]
	public void BR_EVR_003_NewEventSnapshotsCountsAndDates()
	{
		var result = EvrReconciler.Reconcile([Absent(0), Late(1, 30)], [], [], V1());
		Assert.Equal(new Counters(1, 1, 30), result.NewEvent!.Counters);
		Assert.Equal(new[] { Day, Day.AddDays(1) }, result.NewEvent.OccurrenceDates.Select(d => d.Date));
		Assert.Equal(new[] { EvrOccurrenceType.Absence, EvrOccurrenceType.Late }, result.NewEvent.OccurrenceDates.Select(d => d.Type));
	}

	[Fact]
	public void BR_EVR_003_DropToLevel0_WithdrawsPendingLevel1Event()
	{
		var events = new List<ExistingEvent> { new(5, 1, EvrLevelEventStatus.Pending) };
		var result = EvrReconciler.Reconcile([], [], events, V1());
		Assert.Equal(0, result.Level.Level);
		Assert.Equal(new[] { 5 }, result.EventIdsToWithdraw);
		Assert.Equal(0, result.HighestLevelReached);
		Assert.Null(result.NewEvent);
	}
}
