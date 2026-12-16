using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-002 (ruling R1): the closed table of nine moves. Ported from the old portal's EvrStatusMachineTests.cs
/// (the CWD overloads dropped, ruling R2), plus the full from x to theory the plan names.
/// </summary>
public class EvrStateMachineTests
{
	private static readonly string[] States =
	[
		EvrReportStatus.DraftReady, EvrReportStatus.Approved, EvrReportStatus.Issued, EvrReportStatus.Signed, EvrReportStatus.Cancelled,
	];

	private static readonly HashSet<(string, string)> Allowed =
	[
		(EvrReportStatus.DraftReady, EvrReportStatus.Approved),
		(EvrReportStatus.DraftReady, EvrReportStatus.Cancelled),
		(EvrReportStatus.Approved, EvrReportStatus.Issued),
		(EvrReportStatus.Approved, EvrReportStatus.Cancelled),
		(EvrReportStatus.Approved, EvrReportStatus.DraftReady),
		(EvrReportStatus.Issued, EvrReportStatus.Signed),
		(EvrReportStatus.Issued, EvrReportStatus.Cancelled),
		(EvrReportStatus.Issued, EvrReportStatus.DraftReady),
		(EvrReportStatus.Signed, EvrReportStatus.Cancelled),
	];

	public static TheoryData<string, string, bool> EveryPair()
	{
		var data = new TheoryData<string, string, bool>();
		foreach (var from in States)
			foreach (var to in States)
				data.Add(from, to, Allowed.Contains((from, to)));
		return data;
	}

	// BR-EVR-002: every (from, to) pair of the five states, Cancelled as a source included: exactly nine are allowed.
	[Theory]
	[MemberData(nameof(EveryPair))]
	public void BR_EVR_002_transitions(string from, string to, bool allowed) =>
		Assert.Equal(allowed, EvrStateMachine.CanTransition(from, to));

	[Fact]
	public void BR_EVR_002_ExactlyNineMoves() => Assert.Equal(9, EvrStateMachine.Moves.Count);

	[Fact]
	public void BR_EVR_002_CancelledIsTerminal() =>
		Assert.All(States, to => Assert.False(EvrStateMachine.CanTransition(EvrReportStatus.Cancelled, to)));

	[Theory]
	[InlineData("Unknown", EvrReportStatus.Approved)]
	[InlineData(null, EvrReportStatus.Approved)]
	[InlineData(EvrReportStatus.DraftReady, "")]
	[InlineData(EvrReportStatus.DraftReady, null)]
	public void BR_EVR_002_UnknownOrBlankState_IsRefused(string? from, string? to) =>
		Assert.False(EvrStateMachine.CanTransition(from, to));

	[Fact]
	public void BR_EVR_002_CanTransition_IsCaseInsensitive() => Assert.True(EvrStateMachine.CanTransition("draft ready", "APPROVED"));

	[Fact]
	public void BR_EVR_002_IsRevert_OnlyApprovedOrIssuedBackToDraft()
	{
		Assert.True(EvrStateMachine.IsRevert(EvrReportStatus.Approved, EvrReportStatus.DraftReady));
		Assert.True(EvrStateMachine.IsRevert(EvrReportStatus.Issued, EvrReportStatus.DraftReady));
		Assert.False(EvrStateMachine.IsRevert(EvrReportStatus.Signed, EvrReportStatus.DraftReady));
		Assert.False(EvrStateMachine.IsRevert(EvrReportStatus.DraftReady, EvrReportStatus.Approved));
	}

	[Theory]
	[InlineData(EvrReportStatus.DraftReady, EvrReportStatus.Issued, "An EVR in status 'Draft Ready' cannot be issued.")]
	[InlineData(EvrReportStatus.Signed, EvrReportStatus.DraftReady, "An EVR in status 'Signed' cannot be reverted.")]
	[InlineData(EvrReportStatus.Cancelled, EvrReportStatus.Approved, "An EVR in status 'Cancelled' cannot be approved.")]
	[InlineData(EvrReportStatus.Cancelled, EvrReportStatus.Cancelled, "An EVR in status 'Cancelled' cannot be cancelled.")]
	[InlineData(EvrReportStatus.Approved, EvrReportStatus.Approved, "An EVR in status 'Approved' cannot be approved.")]
	public void BR_EVR_002_RefusedMove_Is409WithTheStatus(string from, string to, string message)
	{
		var conflict = Assert.Throws<ConflictException>(() => EvrStateMachine.EnsureCanTransition(from, to));
		Assert.Equal(message, conflict.Message);
	}

	[Fact]
	public void BR_EVR_002_PermittedMove_DoesNotThrow() =>
		EvrStateMachine.EnsureCanTransition(EvrReportStatus.Issued, EvrReportStatus.DraftReady);

	[Theory]
	[InlineData(true, EvrLevelEventStatus.Pending)]
	[InlineData(false, EvrLevelEventStatus.Withdrawn)]
	[InlineData(false, EvrLevelEventStatus.NeedsReview)]
	[InlineData(true, null)]
	public void BR_EVR_002_ApprovalBlocker_FlaggedOrWithdrawn_Blocks(bool needsReview, string? eventStatus)
	{
		Assert.Equal(EvrStateMachine.NeedsReviewMessage, EvrStateMachine.ApprovalBlocker(needsReview, eventStatus));
		var conflict = Assert.Throws<ConflictException>(() => EvrStateMachine.EnsureCanApprove(needsReview, eventStatus));
		Assert.Equal("This EVR needs review. Cancel it or ask an admin before approving.", conflict.Message);
	}

	[Theory]
	[InlineData(EvrLevelEventStatus.Pending)]
	[InlineData(EvrLevelEventStatus.Consumed)]
	[InlineData(null)] // manual EVR: no level event
	public void BR_EVR_002_ApprovalBlocker_CleanEvr_IsNull(string? eventStatus)
	{
		Assert.Null(EvrStateMachine.ApprovalBlocker(false, eventStatus));
		EvrStateMachine.EnsureCanApprove(false, eventStatus);
	}
}
