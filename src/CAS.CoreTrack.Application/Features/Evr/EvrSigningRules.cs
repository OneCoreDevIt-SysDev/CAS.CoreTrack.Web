using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// An EVR's signing facts, as the rules read them (EvrSigningRules.cs:3-4). <see cref="ActiveHeadEmployeeId"/> is the
/// head named on the Active request; <see cref="HeadSigned"/> / <see cref="TraineeSigned"/> are the signatures present.
/// </summary>
public sealed record SigningSnapshot(
	string ReportStatus, bool HasActiveRequest, int? ActiveHeadEmployeeId, bool HeadSigned, bool TraineeSigned, int TraineeEmployeeId);

/// <summary>A refused signing action: <see cref="Status"/> 403 or 409 and the message (EvrSigningRules.cs:6).</summary>
public sealed record SigningBlock(int Status, string Message)
{
	/// <summary>The exception the middleware maps to <see cref="Status"/>: 403 <see cref="ForbiddenException"/>, otherwise 409 <see cref="ConflictException"/>.</summary>
	public Exception ToException() => Status == 403 ? new ForbiddenException(Message) : new ConflictException(Message);
}

/// <summary>Who a send would go to, as the precheck reads it (EvrSigningRules.cs:8-10). HasLogin = a CoreTrack <c>app.UserAccess</c> login.</summary>
public sealed record SendCandidate(
	int TraineeEmployeeId, int? HeadEmployeeId, bool HeadIsActive, string? HeadEmail, bool HeadHasLogin,
	string? TraineeEmail, bool TraineeHasLogin);

/// <summary>
/// BR-EVR-004: who may act on an EVR's signing, and when. Pure: the service loads, this decides; a block becomes its
/// exception through <see cref="SigningBlock.ToException"/>. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrSigningRules.cs:12-92, Training wording only (ruling R2). CHANGED: the precheck's
/// "OPS Portal login" reads "CoreTrack login" (branding, as ruling R4 for the alert).
/// </summary>
public static class EvrSigningRules
{
	public const string NotSignerMessage = "You are not the signer for this EVR.";

	/// <summary>Ruling R37 (open question (cc)): the chosen head is neither the default head nor anyone who reaches the trainee.</summary>
	public const string HeadOutOfReachMessage =
		"Choose the trainee's default head or someone whose CoreTrack access covers this trainee (an Administrator, " +
		"Operations Manager, Business Process Manager, or a lead with the trainee on their Team Roster team).";
	public const int MaxReasonLength = 500;
	public const int MaxExplanationLength = 2000;

	/// <summary>Send for signing: only an Issued EVR, one Active request at a time (EvrSigningRules.cs:19-24).</summary>
	public static SigningBlock? SendBlocker(string? reportStatus, bool hasActiveRequest)
	{
		if (!Is(reportStatus, EvrReportStatus.Issued)) return new(409, "Only an issued EVR can be sent for signing.");
		if (hasActiveRequest) return new(409, "This EVR is already out for signing. Resend or void it instead.");
		return null;
	}

	/// <summary>Sign as head: only the head named on the Active request, once (EvrSigningRules.cs:26-34).</summary>
	public static SigningBlock? HeadSignBlocker(SigningSnapshot s, int callerEmployeeId)
	{
		if (Is(s.ReportStatus, EvrReportStatus.Signed)) return new(409, "This EVR has already been signed.");
		if (!Is(s.ReportStatus, EvrReportStatus.Issued)) return new(409, "This EVR can no longer be signed.");
		if (!s.HasActiveRequest) return new(409, "This EVR is not out for signing.");
		if (callerEmployeeId <= 0 || s.ActiveHeadEmployeeId != callerEmployeeId) return new(403, NotSignerMessage);
		if (s.HeadSigned) return new(409, "You have already signed this EVR.");
		return null;
	}

	/// <summary>Sign as trainee: only the EVR's own trainee, after the head, once (EvrSigningRules.cs:36-44).</summary>
	public static SigningBlock? TraineeSignBlocker(SigningSnapshot s, int callerEmployeeId)
	{
		if (callerEmployeeId <= 0 || callerEmployeeId != s.TraineeEmployeeId) return new(403, NotSignerMessage);
		if (Is(s.ReportStatus, EvrReportStatus.Signed) || s.TraineeSigned) return new(409, "You have already signed this EVR.");
		if (!Is(s.ReportStatus, EvrReportStatus.Issued)) return new(409, "This EVR can no longer be signed.");
		if (!s.HasActiveRequest) return new(409, "This EVR is not out for signing yet.");
		if (!s.HeadSigned) return new(409, "Your immediate head must sign first.");
		return null;
	}

	/// <summary>Whom a resend e-mails: the head until they sign, then the trainee (EvrSigningRules.cs:46-52). Role is an <see cref="EvrSignatureRole"/>.</summary>
	public static (string? Role, SigningBlock? Block) ResendTarget(SigningSnapshot s)
	{
		if (!Is(s.ReportStatus, EvrReportStatus.Issued) || !s.HasActiveRequest)
			return (null, new(409, "This EVR is not out for signing."));
		return (s.HeadSigned ? EvrSignatureRole.Trainee : EvrSignatureRole.Head, null);
	}

	/// <summary>Void: only an Issued EVR with an Active request (EvrSigningRules.cs:54-55).</summary>
	public static SigningBlock? VoidBlocker(SigningSnapshot s) =>
		Is(s.ReportStatus, EvrReportStatus.Issued) && s.HasActiveRequest ? null : new(409, "There is no active signing request to void.");

	/// <summary>BR-EVR-003 Mark reviewed: a flagged Approved, Issued or Signed EVR only (EvrSigningRules.cs:57-63).</summary>
	public static SigningBlock? MarkReviewedBlocker(bool needsReview, string? reportStatus)
	{
		if (Is(reportStatus, EvrReportStatus.Cancelled)) return new(409, "A cancelled EVR cannot be marked reviewed.");
		if (!EvrReviewRules.IsReviewable(reportStatus)) return new(409, "A flagged draft cannot be marked reviewed. Cancel it instead.");
		if (!needsReview) return new(409, "This EVR is not flagged for review.");
		return null;
	}

	/// <summary>A required reason of at most 500 characters (revert, cancel, void; EvrSigningRules.cs:65-70). Null when fine.</summary>
	public static string? ReasonError(string? reason)
	{
		if (string.IsNullOrWhiteSpace(reason)) return "A reason is required.";
		if (reason.Trim().Length > MaxReasonLength) return $"The reason is limited to {MaxReasonLength} characters.";
		return null;
	}

	/// <summary>The trainee's optional explanation, at most 2,000 characters (EvrSigningRules.cs:72-75). Null when fine.</summary>
	public static string? ExplanationError(string? explanation) =>
		explanation is not null && explanation.Trim().Length > MaxExplanationLength
			? $"The explanation is limited to {MaxExplanationLength} characters."
			: null;

	/// <summary>
	/// Why a send cannot go out (409 text), or null: the head must be another active employee with an e-mail address
	/// and a login, and the trainee needs both (EvrSigningRules.cs:77-89).
	/// </summary>
	public static string? SendPrecheck(SendCandidate c)
	{
		if (c.HeadEmployeeId is null or <= 0) return "The trainee has no team lead on the roster and no immediate head in HRIS. Choose a head.";
		if (c.HeadEmployeeId == c.TraineeEmployeeId) return "The head cannot be the trainee.";
		if (!c.HeadIsActive) return "The head is not an active employee.";
		if (string.IsNullOrWhiteSpace(c.HeadEmail)) return "The head has no email address.";
		if (!c.HeadHasLogin) return "The head has no CoreTrack login.";
		if (string.IsNullOrWhiteSpace(c.TraineeEmail)) return "The trainee has no email address.";
		if (!c.TraineeHasLogin) return "The trainee has no CoreTrack login.";
		return null;
	}

	private static bool Is(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
