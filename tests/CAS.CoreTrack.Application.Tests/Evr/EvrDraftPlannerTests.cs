using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-003: one EVR per live level event. Ported from the old portal's EvrDraftPlannerTests.cs; where the old
/// planner deleted a draft, this one cancels it with the reason (ruling R11).
/// </summary>
public class EvrDraftPlannerTests
{
	private static PlannerEvent Ev(int id, int level, string status) => new(id, level, status);
	private static PlannerReport Rp(int id, int? eventRef, string status, bool needsReview = false, string? superseded = null, string code = "DRAFT-2026-0001") =>
		new(id, eventRef, status, needsReview, superseded, code);

	private static IEnumerable<int> Cancelled(DraftPlan plan) => plan.CancelDrafts.Select(c => c.ReportId);

	[Fact]
	public void BR_EVR_003_PendingEventWithoutReport_CreatesDraft()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 1, EvrLevelEventStatus.Pending)], []);
		Assert.Equal(new[] { 10 }, plan.CreateForEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Empty(plan.WithdrawEventRefs);
		Assert.False(plan.SupersededLevelsByEventRef.ContainsKey(10));
	}

	[Fact]
	public void BR_EVR_003_Rerun_ChangesNothing()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 1, EvrLevelEventStatus.Pending)], [Rp(100, 10, EvrReportStatus.DraftReady)]);
		Assert.Empty(plan.CreateForEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Empty(plan.WithdrawEventRefs);
		Assert.Empty(plan.FlagReportIds);
		Assert.Empty(plan.UpdateReportIds);
	}

	// R11: the old planner deleted this draft (EvrDraftPlanner.cs:73); CoreTrack cancels it.
	[Fact]
	public void BR_EVR_003_WithdrawnEvent_CancelsItsDraft()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.Withdrawn)], [Rp(100, 10, EvrReportStatus.DraftReady)]);
		Assert.Equal(new[] { new DraftCancellation(100, "Withdrawn by detection") }, plan.CancelDrafts);
	}

	[Fact]
	public void BR_EVR_003_HigherLevel_SupersedesLowerDraft()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Pending), Ev(-1, 2, EvrLevelEventStatus.Pending)],
			[Rp(100, 10, EvrReportStatus.DraftReady)]);
		Assert.Equal(new[] { 10 }, plan.WithdrawEventRefs);
		Assert.Equal(new[] { new DraftCancellation(100, "Superseded by Level 2") }, plan.CancelDrafts);
		Assert.Equal(new[] { -1 }, plan.CreateForEventRefs);
		Assert.Equal("1", plan.SupersededLevelsByEventRef[-1]);
	}

	[Fact]
	public void BR_EVR_003_HigherLevel_DoesNotSupersedeApprovedLowerEvr()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Consumed), Ev(-1, 2, EvrLevelEventStatus.Pending)],
			[Rp(100, 10, EvrReportStatus.Approved)]);
		Assert.Empty(plan.WithdrawEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Equal(new[] { -1 }, plan.CreateForEventRefs);
		Assert.False(plan.SupersededLevelsByEventRef.ContainsKey(-1));
	}

	[Fact]
	public void BR_EVR_003_Backfill_TwoPendingNoReports_SupersedesLower()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 1, EvrLevelEventStatus.Pending), Ev(11, 2, EvrLevelEventStatus.Pending)], []);
		Assert.Equal(new[] { 10 }, plan.WithdrawEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Equal(new[] { 11 }, plan.CreateForEventRefs);
		Assert.Equal("1", plan.SupersededLevelsByEventRef[11]);
	}

	[Fact]
	public void BR_EVR_003_SupersedeChain_CarriesEarlierSupersededLevels()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Withdrawn), Ev(11, 2, EvrLevelEventStatus.Pending), Ev(-1, 3, EvrLevelEventStatus.Pending)],
			[Rp(101, 11, EvrReportStatus.DraftReady, superseded: "1")]);
		Assert.Equal(new[] { 11 }, plan.WithdrawEventRefs);
		Assert.Equal(new[] { new DraftCancellation(101, "Superseded by Level 3") }, plan.CancelDrafts);
		Assert.Equal(new[] { -1 }, plan.CreateForEventRefs);
		Assert.Equal("1,2", plan.SupersededLevelsByEventRef[-1]);
	}

	[Fact]
	public void BR_EVR_003_ExistingHigherDraft_GainsSupersededLevel()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Pending), Ev(11, 2, EvrLevelEventStatus.Pending)],
			[Rp(100, 10, EvrReportStatus.DraftReady), Rp(101, 11, EvrReportStatus.DraftReady)]);
		Assert.Equal(new[] { 10 }, plan.WithdrawEventRefs);
		Assert.Equal(new[] { 100 }, Cancelled(plan));
		Assert.Empty(plan.CreateForEventRefs);
		Assert.Equal(new[] { 101 }, plan.UpdateReportIds);
		Assert.Equal("1", plan.SupersededLevelsByEventRef[11]);
	}

	[Fact]
	public void BR_EVR_003_NeedsReviewEvent_FlagsItsEvrOnce()
	{
		var first = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.NeedsReview)], [Rp(100, 10, EvrReportStatus.Issued)]);
		Assert.Equal(new[] { 100 }, first.FlagReportIds);

		var again = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.NeedsReview)], [Rp(100, 10, EvrReportStatus.Issued, needsReview: true)]);
		Assert.Empty(again.FlagReportIds);
	}

	[Fact]
	public void BR_EVR_003_ConsumedEventWithCancelledEvr_ChangesNothing()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 1, EvrLevelEventStatus.Consumed)], [Rp(100, 10, EvrReportStatus.Cancelled)]);
		Assert.Empty(plan.CreateForEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Empty(plan.FlagReportIds);
	}

	[Fact]
	public void BR_EVR_003_SameLevelOccurrences_CreateNoNewDraft()
	{
		// Further occurrences inside a level create no new event, so the plan stays empty.
		var plan = EvrDraftPlanner.Plan([Ev(10, 1, EvrLevelEventStatus.Consumed)], [Rp(100, 10, EvrReportStatus.Approved)]);
		Assert.Empty(plan.CreateForEventRefs);
	}

	[Fact]
	public void BR_EVR_003_RevertedLowerEvr_IsNotSuperseded()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Pending), Ev(-1, 2, EvrLevelEventStatus.Pending)],
			[Rp(100, 10, EvrReportStatus.DraftReady, code: "EVR-2026-0005")]);
		Assert.Empty(plan.WithdrawEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Equal(new[] { -1 }, plan.CreateForEventRefs);
		Assert.False(plan.SupersededLevelsByEventRef.ContainsKey(-1));
	}

	[Fact]
	public void BR_EVR_003_WithdrawnEventWithRevertedEvr_FlagsInsteadOfCancelling()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.Withdrawn)], [Rp(100, 10, EvrReportStatus.DraftReady, code: "EVR-2026-0005")]);
		Assert.Empty(plan.CancelDrafts);
		Assert.Equal(new[] { 100 }, plan.FlagReportIds);
	}

	[Fact]
	public void BR_EVR_003_WithdrawnEventWithFlaggedRevertedEvr_IsNotFlaggedAgain()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.Withdrawn)],
			[Rp(100, 10, EvrReportStatus.DraftReady, needsReview: true, code: "EVR-2026-0005")]);
		Assert.Empty(plan.FlagReportIds);
	}

	// R11: a draft cancelled by an earlier run stays as a row; later runs leave it alone.
	[Fact]
	public void BR_EVR_003_WithdrawnEventWithCancelledDraft_ChangesNothing()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.Withdrawn)], [Rp(100, 10, EvrReportStatus.Cancelled)]);
		Assert.Empty(plan.CancelDrafts);
		Assert.Empty(plan.FlagReportIds);
		Assert.Empty(plan.CreateForEventRefs);
	}

	[Fact]
	public void BR_EVR_003_NeedsReviewWithCancelledEvr_IsNotFlagged()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.NeedsReview)], [Rp(100, 10, EvrReportStatus.Cancelled)]);
		Assert.Empty(plan.FlagReportIds);
	}

	[Fact]
	public void BR_EVR_003_PendingEventWithReplaceableDraft_RefreshesBoth()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.Pending)], [Rp(100, 10, EvrReportStatus.DraftReady)]);
		Assert.Equal(new[] { 10 }, plan.RefreshEventRefs);
		Assert.Equal(new[] { 100 }, plan.RefreshReportIds);
	}

	[Fact]
	public void BR_EVR_003_RevertedEvr_IsNotRefreshed()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 2, EvrLevelEventStatus.Pending)], [Rp(100, 10, EvrReportStatus.DraftReady, code: "EVR-2026-0005")]);
		Assert.Empty(plan.RefreshEventRefs);
		Assert.Empty(plan.RefreshReportIds);
	}

	[Fact]
	public void BR_EVR_003_PendingEventWithoutReport_RefreshesEventBeforeDrafting()
	{
		var plan = EvrDraftPlanner.Plan([Ev(10, 1, EvrLevelEventStatus.Pending)], []);
		Assert.Equal(new[] { 10 }, plan.RefreshEventRefs);
		Assert.Empty(plan.RefreshReportIds);
	}

	[Fact]
	public void BR_EVR_003_SupersededOrWithdrawnDrafts_AreNotRefreshed()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Pending), Ev(11, 3, EvrLevelEventStatus.Withdrawn), Ev(-1, 2, EvrLevelEventStatus.Pending)],
			[Rp(100, 10, EvrReportStatus.DraftReady), Rp(101, 11, EvrReportStatus.DraftReady, code: "DRAFT-2026-0002")]);
		Assert.Equal(new[] { -1 }, plan.RefreshEventRefs);
		Assert.Empty(plan.RefreshReportIds);
		Assert.Equal(
			new[] { new DraftCancellation(100, "Superseded by Level 2"), new DraftCancellation(101, "Withdrawn by detection") },
			plan.CancelDrafts);
	}

	// Guard: an EVR with no level event (a manual one) must be left alone even if it reaches the planner.
	[Fact]
	public void BR_EVR_003_ReportsWithoutLevelEvent_AreIgnored()
	{
		var plan = EvrDraftPlanner.Plan(
			[Ev(10, 1, EvrLevelEventStatus.Pending)],
			[Rp(100, 10, EvrReportStatus.DraftReady), Rp(200, null, EvrReportStatus.DraftReady, code: "DRAFT-2026-0002"),
				Rp(201, null, EvrReportStatus.Approved, code: "EVR-2026-0001")]);
		Assert.Empty(plan.CreateForEventRefs);
		Assert.Empty(plan.CancelDrafts);
		Assert.Empty(plan.FlagReportIds);
		Assert.Empty(plan.UpdateReportIds);
		Assert.Equal(new[] { 100 }, plan.RefreshReportIds);
	}

	[Theory]
	[InlineData(EvrReportStatus.DraftReady, "DRAFT-2026-0001", true)]
	[InlineData(EvrReportStatus.DraftReady, "EVR-2026-0001", false)]
	[InlineData(EvrReportStatus.Cancelled, "DRAFT-2026-0001", false)]
	[InlineData(EvrReportStatus.Approved, "EVR-2026-0001", false)]
	public void BR_EVR_003_IsReplaceableDraft(string status, string code, bool expected) =>
		Assert.Equal(expected, EvrDraftPlanner.IsReplaceableDraft(status, code));
}
