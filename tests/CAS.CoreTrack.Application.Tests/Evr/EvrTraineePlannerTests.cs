using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrTestData;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-003 at the planner level (pure): one detection run for one trainee, reconcile then draft plan, as the old
/// EvrDetectionService.cs:244-330 composed them. The end-to-end version (through the run service) is Task 2b's.
/// </summary>
public class EvrTraineePlannerTests
{
	private const int NewRef = EvrTraineePlanner.NewEventRef;

	private static PlannerReport Draft(int id, int eventRef, string code = "DRAFT-2026-0001", string? superseded = null) =>
		new(id, eventRef, EvrReportStatus.DraftReady, false, superseded, code);

	// BR-EVR-003: a second occurrence at the same level adds the occurrence, creates no event and no draft, and
	// refreshes the open draft.
	[Fact]
	public void BR_EVR_003_same_level_no_new_evr()
	{
		var first = EvrTraineePlanner.Plan([Late(0, 5)], [], [], [], V1());
		Assert.Equal(1, first.Detection.NewEvent!.Level);
		Assert.Equal(new[] { NewRef }, first.Drafts.CreateForEventRefs);

		// Run 2: the event (id 10) and its draft (id 100) now exist; a second late day at the same level.
		var second = EvrTraineePlanner.Plan(
			[Late(0, 5), Late(1, 5)],
			AsExisting(first.Detection),
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Pending)],
			[Draft(100, 10)],
			V1());

		Assert.Equal(1, second.Detection.Level.Level);
		Assert.Null(second.Detection.NewEvent);
		Assert.Empty(second.Drafts.CreateForEventRefs);
		Assert.Empty(second.Drafts.CancelDrafts);
		Assert.Empty(second.Drafts.WithdrawEventRefs);
		// The occurrence is logged: two Late occurrences, the new one changed.
		Assert.Equal(2, second.Detection.Occurrences.Count(o => o.OccurrenceType == EvrOccurrenceType.Late));
		Assert.Single(second.Detection.Occurrences, o => o.IsChanged);
		// The replaceable draft follows the counters.
		Assert.Equal(new[] { 100 }, second.Drafts.RefreshReportIds);
		Assert.Equal(new Counters(0, 2, 10), second.Detection.Counters);
	}

	[Fact]
	public void BR_EVR_003_SameLevel_AfterApproval_NoNewEvr()
	{
		var second = EvrTraineePlanner.Plan(
			[Absent(0), Late(1, 5)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Consumed)],
			[new PlannerReport(100, 10, EvrReportStatus.Approved, false, null, "EVR-2026-0001")],
			V1());
		Assert.Null(second.Detection.NewEvent);
		Assert.Empty(second.Drafts.CreateForEventRefs);
		Assert.Empty(second.Drafts.RefreshReportIds);
	}

	// BR-EVR-003: a rise creates exactly one new event and one new draft; the lower draft is superseded and
	// cancelled by the system actor (ruling R11), its level carried onto the new draft.
	[Fact]
	public void BR_EVR_003_LevelRise_OneNewDraft_LowerDraftSuperseded()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0), Absent(1)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Pending)],
			[Draft(100, 10, "DRAFT-2026-0003")],
			V1());

		Assert.Equal(2, plan.Detection.NewEvent!.Level);
		Assert.Equal(1, plan.Detection.NewEvent.PreviousLevel);
		Assert.Null(plan.Detection.NewEvent.SkippedLevels);
		Assert.Equal(new[] { NewRef }, plan.Drafts.CreateForEventRefs);
		Assert.Equal(new[] { 10 }, plan.Drafts.WithdrawEventRefs);
		var cancelled = Assert.Single(plan.Drafts.CancelDrafts);
		Assert.Equal(100, cancelled.ReportId);
		Assert.Equal("Superseded by Level 2", cancelled.Reason);
		Assert.Equal("1", plan.Drafts.SupersededLevelsByEventRef[NewRef]);
	}

	[Fact]
	public void BR_EVR_003_LevelRise_ApprovedLowerEvrUntouched()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0), Absent(1)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Consumed)],
			[new PlannerReport(100, 10, EvrReportStatus.Approved, false, null, "EVR-2026-0001")],
			V1());

		Assert.Equal(1, plan.Detection.NewEvent!.PreviousLevel);
		Assert.Equal(new[] { NewRef }, plan.Drafts.CreateForEventRefs);
		Assert.Empty(plan.Drafts.WithdrawEventRefs);
		Assert.Empty(plan.Drafts.CancelDrafts);
		Assert.False(plan.Drafts.SupersededLevelsByEventRef.ContainsKey(NewRef));
	}

	// BR-EVR-003: a skip from nothing to level 3 is one event and one draft at level 3, SkippedLevels "1,2".
	[Fact]
	public void BR_EVR_003_LevelSkip_OneDraftAtLevel3()
	{
		var plan = EvrTraineePlanner.Plan([Absent(0), Absent(1), Absent(2)], [], [], [], V1());

		Assert.Equal(3, plan.Detection.NewEvent!.Level);
		Assert.Equal(0, plan.Detection.NewEvent.PreviousLevel);
		Assert.Equal("1,2", plan.Detection.NewEvent.SkippedLevels);
		Assert.Equal(new[] { NewRef }, plan.Drafts.CreateForEventRefs);
		Assert.Empty(plan.Drafts.CancelDrafts);
		Assert.Equal((decimal?)80m, plan.Detection.Score.Percent);
		Assert.Equal((decimal?)32m, plan.Detection.Score.Points);
	}

	[Fact]
	public void BR_EVR_003_LevelSkip_FromApprovedLevel1_SkipsLevel2Only()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0), Absent(1), Absent(2)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Consumed)],
			[new PlannerReport(100, 10, EvrReportStatus.Approved, false, null, "EVR-2026-0001")],
			V1());
		Assert.Equal(1, plan.Detection.NewEvent!.PreviousLevel);
		Assert.Equal("2", plan.Detection.NewEvent.SkippedLevels);
		Assert.Single(plan.Drafts.CreateForEventRefs);
	}

	// BR-EVR-003: a correction below a Pending draft withdraws the event and cancels its draft (R11), and the lower
	// level is raised again as a new event and draft.
	[Fact]
	public void BR_EVR_003_Correction_WithdrawsAndCancelsDraft_RaisesLowerLevelAgain()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Withdrawn), new ExistingEvent(11, 2, EvrLevelEventStatus.Pending)],
			[
				new PlannerReport(100, 10, EvrReportStatus.Cancelled, false, null, "DRAFT-2026-0001"),
				Draft(101, 11, "DRAFT-2026-0002", superseded: "1"),
			],
			V1());

		Assert.Equal(new[] { 11 }, plan.Detection.EventIdsToWithdraw);
		var cancelled = Assert.Single(plan.Drafts.CancelDrafts);
		Assert.Equal(101, cancelled.ReportId);
		Assert.Equal("Withdrawn by detection", cancelled.Reason);
		Assert.Equal(1, plan.Detection.NewEvent!.Level);
		Assert.Equal(0, plan.Detection.NewEvent.PreviousLevel);
		Assert.Equal(new[] { NewRef }, plan.Drafts.CreateForEventRefs);
	}

	// BR-EVR-003: an EVR already acted on is never changed silently: its event goes NeedsReview and the EVR is flagged.
	[Fact]
	public void BR_EVR_003_Correction_BelowApprovedEvr_FlagsIt()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Consumed), new ExistingEvent(11, 2, EvrLevelEventStatus.Consumed)],
			[
				new PlannerReport(100, 10, EvrReportStatus.Approved, false, null, "EVR-2026-0001"),
				new PlannerReport(101, 11, EvrReportStatus.Approved, false, null, "EVR-2026-0002"),
			],
			V1());

		Assert.Equal(new[] { 11 }, plan.Detection.EventIdsToFlag);
		Assert.Equal(new[] { 101 }, plan.Drafts.FlagReportIds);
		Assert.Empty(plan.Drafts.CancelDrafts);
		Assert.Null(plan.Detection.NewEvent);
	}

	// BR-EVR-003: a reverted EVR (holding an EVR- number) whose event a correction withdraws is flagged, never cancelled.
	[Fact]
	public void BR_EVR_003_Correction_RevertedEvr_IsFlaggedNotCancelled()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Consumed), new ExistingEvent(11, 2, EvrLevelEventStatus.Pending)],
			[
				new PlannerReport(100, 10, EvrReportStatus.Approved, false, null, "EVR-2026-0001"),
				Draft(101, 11, "EVR-2026-0004"),
			],
			V1());

		Assert.Equal(new[] { 11 }, plan.Detection.EventIdsToWithdraw);
		Assert.Empty(plan.Drafts.CancelDrafts);
		Assert.Equal(new[] { 101 }, plan.Drafts.FlagReportIds);
	}

	// BR-EVR-003: re-running on unchanged data changes nothing.
	[Fact]
	public void BR_EVR_003_RerunUnchanged_ChangesNothing()
	{
		var daily = new[] { Absent(0), Late(1, 10) };
		var first = EvrTraineePlanner.Plan(daily, [], [], [], V1());

		var second = EvrTraineePlanner.Plan(
			daily, AsExisting(first.Detection),
			[new ExistingEvent(10, first.Detection.NewEvent!.Level, EvrLevelEventStatus.Pending)],
			[Draft(100, 10)],
			V1());

		Assert.All(second.Detection.Occurrences, o => Assert.False(o.IsChanged));
		Assert.Empty(second.Detection.OccurrenceIdsToDelete);
		Assert.Null(second.Detection.NewEvent);
		Assert.Empty(second.Detection.EventIdsToWithdraw);
		Assert.Empty(second.Detection.EventIdsToFlag);
		Assert.Empty(second.Drafts.CreateForEventRefs);
		Assert.Empty(second.Drafts.CancelDrafts);
		Assert.Empty(second.Drafts.WithdrawEventRefs);
		Assert.Empty(second.Drafts.FlagReportIds);
		Assert.Empty(second.Drafts.UpdateReportIds);
	}

	// BR-EVR-003: an EVR cancelled while its event was Pending leaves the event Consumed: the level is not drafted again.
	[Fact]
	public void BR_EVR_003_CancelledWhilePending_NotDraftedAgain()
	{
		var plan = EvrTraineePlanner.Plan(
			[Absent(0)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Consumed)],
			[new PlannerReport(100, 10, EvrReportStatus.Cancelled, false, null, "DRAFT-2026-0001")],
			V1());
		Assert.Null(plan.Detection.NewEvent);
		Assert.Empty(plan.Drafts.CreateForEventRefs);
	}

	// BR-EVR-003 (Task 2b addendum; old EvrDetectionService.cs:390-391): only an event at the trainee's current level
	// takes the current counts. The event created this run already has them, so it is never in RefreshEventRefs.
	[Fact]
	public void BR_EVR_003_RefreshEventRefs_SkipTheNewEventAndOtherLevels()
	{
		var first = EvrTraineePlanner.Plan([Absent(0)], [], [], [], V1());
		Assert.Equal(new[] { NewRef }, first.Drafts.CreateForEventRefs);
		Assert.Empty(first.Drafts.RefreshEventRefs);

		// Level 2 was approved (event Consumed) while a Level 1 draft stayed pending: the Level 1 draft is still
		// refreshed from its event, but the Level 1 event does not take Level 2's counts.
		var second = EvrTraineePlanner.Plan(
			[Absent(0), Absent(1)], [],
			[new ExistingEvent(10, 1, EvrLevelEventStatus.Pending), new ExistingEvent(20, 2, EvrLevelEventStatus.Consumed)],
			[Draft(100, 10), new PlannerReport(200, 20, EvrReportStatus.Approved, false, null, "EVR-2026-0001")],
			V1());
		Assert.Equal(2, second.Detection.Level.Level);
		Assert.Equal(new[] { 100 }, second.Drafts.RefreshReportIds);
		Assert.Empty(second.Drafts.RefreshEventRefs);

		// At the current level the pending event is refreshed.
		var third = EvrTraineePlanner.Plan(
			[Absent(0)], [], [new ExistingEvent(10, 1, EvrLevelEventStatus.Pending)], [Draft(100, 10)], V1());
		Assert.Equal(new[] { 10 }, third.Drafts.RefreshEventRefs);
	}
}
