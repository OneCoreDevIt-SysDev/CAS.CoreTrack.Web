using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-004: who may act on an EVR's signing, and when. Ported from the old portal's EvrSigningRulesTests.cs and
/// EvrSigningStateTests.cs (the CWD wording cases dropped, ruling R2; "OPS Portal login" now "CoreTrack login").
/// </summary>
public class EvrSigningRulesTests
{
	private const int Head = 500;
	private const int Trainee = 100;

	private static SigningSnapshot S(string status = EvrReportStatus.Issued, bool active = true, bool head = false, bool trainee = false) =>
		new(status, active, active ? Head : null, head, trainee, Trainee);

	[Fact]
	public void BR_EVR_004_SendBlocker_IssuedNoRequest_IsNull() => Assert.Null(EvrSigningRules.SendBlocker(EvrReportStatus.Issued, false));

	[Fact]
	public void BR_EVR_004_SendBlocker_NotIssued_Is409()
	{
		var block = EvrSigningRules.SendBlocker(EvrReportStatus.Approved, false)!;
		Assert.Equal(409, block.Status);
		Assert.Equal("Only an issued EVR can be sent for signing.", block.Message);
	}

	[Fact]
	public void BR_EVR_004_SendBlocker_AlreadyOut_Is409() =>
		Assert.Equal("This EVR is already out for signing. Resend or void it instead.", EvrSigningRules.SendBlocker(EvrReportStatus.Issued, true)!.Message);

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_AssignedHead_IsNull() => Assert.Null(EvrSigningRules.HeadSignBlocker(S(), Head));

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_WrongEmployee_Is403()
	{
		var block = EvrSigningRules.HeadSignBlocker(S(), 999)!;
		Assert.Equal(403, block.Status);
		Assert.Equal("You are not the signer for this EVR.", block.Message);
	}

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_ZeroEmployee_Is403() => Assert.Equal(403, EvrSigningRules.HeadSignBlocker(S(), 0)!.Status);

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_AlreadySigned_Is409()
	{
		var block = EvrSigningRules.HeadSignBlocker(S(head: true), Head)!;
		Assert.Equal(409, block.Status);
		Assert.Equal("You have already signed this EVR.", block.Message);
	}

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_NoActiveRequest_Is409() => Assert.Equal(409, EvrSigningRules.HeadSignBlocker(S(active: false), Head)!.Status);

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_NotIssued_Is409() => Assert.Equal(409, EvrSigningRules.HeadSignBlocker(S(EvrReportStatus.DraftReady), Head)!.Status);

	[Fact]
	public void BR_EVR_004_HeadSignBlocker_Signed_Is409AlreadySigned() =>
		Assert.Equal("This EVR has already been signed.", EvrSigningRules.HeadSignBlocker(S(EvrReportStatus.Signed), Head)!.Message);

	[Fact]
	public void BR_EVR_004_TraineeSignBlocker_AfterHead_IsNull() => Assert.Null(EvrSigningRules.TraineeSignBlocker(S(head: true), Trainee));

	[Fact]
	public void BR_EVR_004_TraineeSignBlocker_WrongEmployee_Is403() => Assert.Equal(403, EvrSigningRules.TraineeSignBlocker(S(head: true), Head)!.Status);

	[Fact]
	public void BR_EVR_004_TraineeSignBlocker_HeadNotSigned_Is409()
	{
		var block = EvrSigningRules.TraineeSignBlocker(S(), Trainee)!;
		Assert.Equal(409, block.Status);
		Assert.Equal("Your immediate head must sign first.", block.Message);
	}

	[Fact]
	public void BR_EVR_004_TraineeSignBlocker_AlreadySigned_Is409() =>
		Assert.Equal(409, EvrSigningRules.TraineeSignBlocker(S(EvrReportStatus.Signed, active: false, head: true, trainee: true), Trainee)!.Status);

	[Fact]
	public void BR_EVR_004_TraineeSignBlocker_NotSent_Is409() => Assert.Equal(409, EvrSigningRules.TraineeSignBlocker(S(active: false), Trainee)!.Status);

	[Fact]
	public void BR_EVR_004_ResendTarget_AwaitingHead_IsHead() => Assert.Equal(EvrSignatureRole.Head, EvrSigningRules.ResendTarget(S()).Role);

	[Fact]
	public void BR_EVR_004_ResendTarget_AwaitingTrainee_IsTrainee() => Assert.Equal(EvrSignatureRole.Trainee, EvrSigningRules.ResendTarget(S(head: true)).Role);

	[Fact]
	public void BR_EVR_004_ResendTarget_NoActive_Blocks() => Assert.Equal(409, EvrSigningRules.ResendTarget(S(active: false)).Block!.Status);

	[Fact]
	public void BR_EVR_004_VoidBlocker_Active_IsNull() => Assert.Null(EvrSigningRules.VoidBlocker(S(head: true)));

	[Fact]
	public void BR_EVR_004_VoidBlocker_NoActive_Is409() => Assert.Equal(409, EvrSigningRules.VoidBlocker(S(EvrReportStatus.Signed, active: false))!.Status);

	[Fact]
	public void BR_EVR_003_MarkReviewedBlocker_Flagged_IsNull() => Assert.Null(EvrSigningRules.MarkReviewedBlocker(true, EvrReportStatus.Issued));

	[Fact]
	public void BR_EVR_003_MarkReviewedBlocker_NotFlagged_Is409() => Assert.Equal(409, EvrSigningRules.MarkReviewedBlocker(false, EvrReportStatus.Issued)!.Status);

	[Fact]
	public void BR_EVR_003_MarkReviewedBlocker_Cancelled_Is409() => Assert.Equal(409, EvrSigningRules.MarkReviewedBlocker(true, EvrReportStatus.Cancelled)!.Status);

	[Theory]
	[InlineData(EvrReportStatus.Approved)]
	[InlineData(EvrReportStatus.Signed)]
	public void BR_EVR_003_MarkReviewedBlocker_FlaggedApprovedOrSigned_IsNull(string status) => Assert.Null(EvrSigningRules.MarkReviewedBlocker(true, status));

	[Fact]
	public void BR_EVR_003_MarkReviewedBlocker_FlaggedDraft_IsCancelInstead()
	{
		var block = EvrSigningRules.MarkReviewedBlocker(true, EvrReportStatus.DraftReady)!;
		Assert.Equal(409, block.Status);
		Assert.Equal("A flagged draft cannot be marked reviewed. Cancel it instead.", block.Message);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void BR_EVR_002_ReasonError_Blank_IsRequired(string? reason) => Assert.Equal("A reason is required.", EvrSigningRules.ReasonError(reason));

	[Fact]
	public void BR_EVR_004_ReasonError_TooLong() =>
		Assert.Equal("The reason is limited to 500 characters.", EvrSigningRules.ReasonError(new string('x', 501)));

	[Fact]
	public void BR_EVR_004_ReasonError_500_IsFine() => Assert.Null(EvrSigningRules.ReasonError(new string('x', 500)));

	[Fact]
	public void BR_EVR_004_ExplanationError_Optional() => Assert.Null(EvrSigningRules.ExplanationError(null));

	[Fact]
	public void BR_EVR_004_ExplanationError_2000_IsFine() => Assert.Null(EvrSigningRules.ExplanationError(new string('x', 2000)));

	[Fact]
	public void BR_EVR_004_ExplanationError_TooLong() =>
		Assert.Equal("The explanation is limited to 2000 characters.", EvrSigningRules.ExplanationError(new string('x', 2001)));

	// ---------- the block as an exception ----------

	[Fact]
	public void BR_EVR_004_Block403_IsForbidden() =>
		Assert.IsType<ForbiddenException>(EvrSigningRules.HeadSignBlocker(S(), 999)!.ToException());

	[Fact]
	public void BR_EVR_004_Block409_IsConflictWithTheMessage()
	{
		var exception = Assert.IsType<ConflictException>(EvrSigningRules.TraineeSignBlocker(S(), Trainee)!.ToException());
		Assert.Equal("Your immediate head must sign first.", exception.Message);
	}

	// ---------- send precheck ----------

	private static SendCandidate C(int? head = Head, bool headActive = true, string? headEmail = "head@x.com", bool headLogin = true,
		string? traineeEmail = "t@x.com", bool traineeLogin = true) =>
		new(Trainee, head, headActive, headEmail, headLogin, traineeEmail, traineeLogin);

	[Fact]
	public void BR_EVR_004_SendPrecheck_AllGood_IsNull() => Assert.Null(EvrSigningRules.SendPrecheck(C()));

	[Fact]
	public void BR_EVR_004_SendPrecheck_NoHead() =>
		Assert.Equal("The trainee has no team lead on the roster and no immediate head in HRIS. Choose a head.", EvrSigningRules.SendPrecheck(C(head: null)));

	[Fact]
	public void BR_EVR_004_SendPrecheck_HeadIsTrainee() => Assert.Equal("The head cannot be the trainee.", EvrSigningRules.SendPrecheck(C(head: Trainee)));

	[Fact]
	public void BR_EVR_004_SendPrecheck_HeadInactive() => Assert.Equal("The head is not an active employee.", EvrSigningRules.SendPrecheck(C(headActive: false)));

	[Fact]
	public void BR_EVR_004_SendPrecheck_HeadNoEmail() => Assert.Equal("The head has no email address.", EvrSigningRules.SendPrecheck(C(headEmail: " ")));

	[Fact]
	public void BR_EVR_004_SendPrecheck_HeadNoLogin() => Assert.Equal("The head has no CoreTrack login.", EvrSigningRules.SendPrecheck(C(headLogin: false)));

	[Fact]
	public void BR_EVR_004_SendPrecheck_TraineeNoEmail() => Assert.Equal("The trainee has no email address.", EvrSigningRules.SendPrecheck(C(traineeEmail: null)));

	[Fact]
	public void BR_EVR_004_SendPrecheck_TraineeNoLogin() => Assert.Equal("The trainee has no CoreTrack login.", EvrSigningRules.SendPrecheck(C(traineeLogin: false)));

	// ---------- signing state (EvrSigningStateTests.cs) ----------

	[Theory]
	[InlineData(EvrReportStatus.DraftReady)]
	[InlineData(EvrReportStatus.Approved)]
	public void BR_EVR_004_State_BeforeIssue_IsNull(string status) => Assert.Null(EvrSigningState.For(status, false, false, false));

	[Fact]
	public void BR_EVR_004_State_IssuedWithoutRequest_IsNotSent() =>
		Assert.Equal(EvrSigningStateName.NotSent, EvrSigningState.For(EvrReportStatus.Issued, false, false, false));

	[Fact]
	public void BR_EVR_004_State_IssuedActiveNoHead_IsAwaitingHead() =>
		Assert.Equal(EvrSigningStateName.AwaitingHead, EvrSigningState.For(EvrReportStatus.Issued, true, false, false));

	[Fact]
	public void BR_EVR_004_State_IssuedActiveHeadSigned_IsAwaitingTrainee() =>
		Assert.Equal(EvrSigningStateName.AwaitingTrainee, EvrSigningState.For(EvrReportStatus.Issued, true, true, false));

	[Fact]
	public void BR_EVR_004_State_Signed_IsSigned() =>
		Assert.Equal(EvrSigningStateName.Signed, EvrSigningState.For(EvrReportStatus.Signed, false, true, true));

	[Fact]
	public void BR_EVR_004_State_CancelledAfterSigning_KeepsSigned() =>
		Assert.Equal(EvrSigningStateName.Signed, EvrSigningState.For(EvrReportStatus.Cancelled, false, true, true));

	[Fact]
	public void BR_EVR_004_State_CancelledNeverSigned_IsNull() => Assert.Null(EvrSigningState.For(EvrReportStatus.Cancelled, false, false, false));

	[Fact]
	public void BR_EVR_004_State_IsCaseInsensitive() =>
		Assert.Equal(EvrSigningStateName.NotSent, EvrSigningState.For("issued", false, false, false));
}
