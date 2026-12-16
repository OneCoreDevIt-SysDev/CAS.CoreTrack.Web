using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Violation Reports (old EvrReportService): the list, the EVR detail and every OPS move of BR-EVR-002 / BR-EVR-004.
/// Every call goes through <c>ScopePolicies.Evr</c> (BR-EVR-001): out of scope 404 (ADR 0006), about yourself or
/// read-only 409; every illegal move is a 409 from <see cref="EvrStateMachine"/>. An Agent (reach Own) has no
/// Violation Reports: an empty list and a 404 on every EVR (they read their own Issued and Signed EVRs on My EVRs).
/// </summary>
public interface IEvrReportService
{
	/// <summary>The EVRs in reach, newest first; Cancelled only when the status filter asks for them (BR-EVR-008).</summary>
	Task<ApiResponse<List<EvrReportRowDto>>> ListAsync(EvrReportFilter filter, CancellationToken ct = default);

	Task<ApiResponse<EvrReportDetailDto>> GetAsync(int reportId, CancellationToken ct = default);

	/// <summary>Raise a manual EVR: Draft Ready with a DRAFT- code, for an Active trainee whose period has not ended.</summary>
	Task<ApiResponse<EvrManualResultDto>> CreateManualAsync(CreateManualEvrRequest request, CancellationToken ct = default);

	/// <summary>Override the sanction or policy basis of a Draft Ready EVR (both blank clears the override).</summary>
	Task<ApiResponse> OverrideAsync(int reportId, OverrideEvrRequest request, CancellationToken ct = default);

	Task<ApiResponse<EvrReportNoteDto>> AddNoteAsync(int reportId, AddEvrNoteRequest request, CancellationToken ct = default);

	/// <summary>BR-EVR-004: Draft Ready to Approved with the Approver signature; the EVR- number is assigned once, race-safe.</summary>
	Task<ApiResponse> ApproveAsync(int reportId, ApproveEvrRequest request, CancellationToken ct = default);

	/// <summary>Approve up to 10 with one signature; each EVR on its own (one failure never undoes another).</summary>
	Task<ApiResponse<EvrBulkResultDto>> ApproveManyAsync(ApproveManyEvrRequest request, CancellationToken ct = default);

	/// <summary>Approved to Issued; needs the memo Generated (BR-EVR-002).</summary>
	Task<ApiResponse> IssueAsync(int reportId, CancellationToken ct = default);

	/// <summary>Approved or Issued back to Draft Ready; keeps the EVR- number (BR-EVR-002, BR-EVR-004).</summary>
	Task<ApiResponse> RevertAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default);

	/// <summary>Any state but Cancelled to Cancelled, with a reason (BR-EVR-002).</summary>
	Task<ApiResponse> CancelAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default);

	/// <summary>BR-EVR-003: clear NeedsReview on an Approved, Issued or Signed EVR.</summary>
	Task<ApiResponse> MarkReviewedAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default);

	/// <summary>The memo PDF, rendered on demand from the stored snapshot (ruling R6).</summary>
	Task<EvrMemoFile> GetMemoAsync(int reportId, CancellationToken ct = default);

	/// <summary>Re-render the memo and record MemoStatus Generated, or Failed with MemoError (ruling R6).</summary>
	Task<ApiResponse<EvrMemoStateDto>> RegenerateMemoAsync(int reportId, CancellationToken ct = default);
}

/// <summary>Signing requests, OPS side (old EvrSigningService.cs, BR-EVR-004): send, resend, void, preview, head pickers.</summary>
public interface IEvrSigningRequestService
{
	Task<ApiResponse> SendAsync(int reportId, SendEvrForSigningRequest request, CancellationToken ct = default);

	/// <summary>Send up to 10, each to its default head; each EVR on its own.</summary>
	Task<ApiResponse<EvrBulkResultDto>> SendManyAsync(SendManyEvrForSigningRequest request, CancellationToken ct = default);

	/// <summary>The default head and the blocker of 1 to 50 EVRs, before sending.</summary>
	Task<ApiResponse<List<EvrSigningPreviewDto>>> PreviewAsync(EvrSigningPreviewRequest request, CancellationToken ct = default);

	/// <summary>Active employees who could sign as head (at most 20; the trainee's department first).</summary>
	Task<ApiResponse<List<EvrHeadCandidateDto>>> GetHeadCandidatesAsync(int reportId, string? search, CancellationToken ct = default);

	/// <summary>E-mail the head again until they sign, then the trainee.</summary>
	Task<ApiResponse> ResendAsync(int reportId, CancellationToken ct = default);

	/// <summary>Void the Active request: its Head and Trainee signatures are removed (a history row first), the Approver's kept.</summary>
	Task<ApiResponse> VoidAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default);
}

/// <summary>
/// The signer's side (old EvrSigningService.Employee.cs): My EVRs, EVRs to sign, the sign page, its memo, and signing as
/// head or as trainee. The caller relates to the EVR as its trainee or as the head named on a non-voided request;
/// otherwise the EVR must be in their record scope (404 when not). Only Issued and Signed EVRs exist here (404 otherwise).
/// </summary>
public interface IEvrSigningService
{
	/// <summary>The caller's own Issued and Signed EVRs (R13 (bt)).</summary>
	Task<ApiResponse<List<EvrMyReportDto>>> GetMineAsync(CancellationToken ct = default);

	/// <summary>EVRs waiting for the caller's head signature (and, with <paramref name="includeSigned"/>, the ones they signed).</summary>
	Task<ApiResponse<List<EvrMyReportDto>>> GetToSignAsync(bool includeSigned, CancellationToken ct = default);

	Task<ApiResponse<EvrSignPageDto>> GetSignPageAsync(int reportId, CancellationToken ct = default);

	Task<EvrMemoFile> GetMemoAsync(int reportId, CancellationToken ct = default);

	/// <summary>Only the head named on the Active request (403 otherwise), once (409).</summary>
	Task<ApiResponse> SignAsHeadAsync(int reportId, SignEvrRequest request, CancellationToken ct = default);

	/// <summary>Only the EVR's trainee, after the head, once; Issued to Signed and the request Completed.</summary>
	Task<ApiResponse> SignAsTraineeAsync(int reportId, SignEvrRequest request, CancellationToken ct = default);
}

/// <summary>Team Violation Reports (old EvrReportService.Team.cs, EvrSigningService.Team.cs): <c>evr.team</c>, team scope.</summary>
public interface IEvrTeamService
{
	/// <summary>The EVRs in the caller's reach, newest first; Cancelled only when <paramref name="status"/> asks for them.</summary>
	Task<ApiResponse<List<EvrTeamReportDto>>> ListAsync(string? status, CancellationToken ct = default);

	Task<EvrMemoFile> GetMemoAsync(int reportId, CancellationToken ct = default);

	/// <summary>Sign up to 10 as head with one signature.</summary>
	Task<ApiResponse<EvrBulkResultDto>> SignManyAsync(TeamSignManyEvrRequest request, CancellationToken ct = default);

	/// <summary>Cancel up to 10 Issued EVRs of the team (R13 (br)), with one reason.</summary>
	Task<ApiResponse<EvrBulkResultDto>> CancelManyAsync(TeamCancelManyEvrRequest request, CancellationToken ct = default);
}
