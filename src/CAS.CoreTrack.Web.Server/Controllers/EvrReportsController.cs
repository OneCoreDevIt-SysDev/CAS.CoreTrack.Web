using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance: the Violation Reports page (Plan 09 Task 2c) - list, detail, manual EVR, override, notes, approve,
/// issue, revert, cancel, mark reviewed, the memo (ruling R6) and the signing requests. Each action carries the permission
/// of BR-EVR-001 (403 when missing); the services apply <c>ScopePolicies.Evr</c> (404 out of scope) before the state
/// machine (409, BR-EVR-002). BR-EVR-008: no DELETE - an EVR leaves by <c>POST {id}/cancel</c>. No write is
/// <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/reports")]
public class EvrReportsController(IEvrReportService reports, IEvrSigningRequestService signing) : ApiControllerBase
{
	/// <summary>
	/// R38 (SEC M2): the body limit of every EVR write (the PIP acknowledge precedent, SECURITY-NOTES Plan 05 I2). The
	/// largest real body is a signature image (at most 500 KB), so 1 MB fits; a Cc list of 100,000 addresses does not.
	/// </summary>
	public const long WriteRequestLimit = 1_000_000;

	/// <summary>The Violation Reports list (filters: status, level, department, roster team, created range, flagged, signing state).</summary>
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<EvrReportRowDto>>>> List([FromQuery] EvrReportFilter filter, CancellationToken ct) =>
		Ok(await reports.ListAsync(filter, ct));

	/// <summary>One EVR with its signatures, signing requests, notes and history.</summary>
	[HttpGet("{id:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<EvrReportDetailDto>>> Get(int id, CancellationToken ct) =>
		Ok(await reports.GetAsync(id, ct));

	/// <summary>Raise a manual EVR (a Draft Ready with a DRAFT- code).</summary>
	[HttpPost]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse<EvrManualResultDto>>> CreateManual(CreateManualEvrRequest request, CancellationToken ct) =>
		Ok(await reports.CreateManualAsync(request, ct));

	/// <summary>Set or clear the sanction / policy basis override of a Draft Ready EVR.</summary>
	[HttpPut("{id:int}/override")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> Override(int id, OverrideEvrRequest request, CancellationToken ct) =>
		Ok(await reports.OverrideAsync(id, request, ct));

	[HttpPost("{id:int}/notes")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Note)]
	public async Task<ActionResult<ApiResponse<EvrReportNoteDto>>> AddNote(int id, AddEvrNoteRequest request, CancellationToken ct) =>
		Ok(await reports.AddNoteAsync(id, request, ct));

	/// <summary>BR-EVR-004: approve with the Approver signature; the first approval assigns the EVR- number.</summary>
	[HttpPost("{id:int}/approve")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Approve)]
	public async Task<ActionResult<ApiResponse>> Approve(int id, ApproveEvrRequest request, CancellationToken ct) =>
		Ok(await reports.ApproveAsync(id, request, ct));

	/// <summary>Approve up to 10 with one signature; always 200 with each item's outcome.</summary>
	[HttpPost("approve-many")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Approve)]
	public async Task<ActionResult<ApiResponse<EvrBulkResultDto>>> ApproveMany(ApproveManyEvrRequest request, CancellationToken ct) =>
		Ok(await reports.ApproveManyAsync(request, ct));

	[HttpPost("{id:int}/issue")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Approve)]
	public async Task<ActionResult<ApiResponse>> Issue(int id, CancellationToken ct) =>
		Ok(await reports.IssueAsync(id, ct));

	[HttpPost("{id:int}/revert")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Approve)]
	public async Task<ActionResult<ApiResponse>> Revert(int id, EvrReasonRequest request, CancellationToken ct) =>
		Ok(await reports.RevertAsync(id, request, ct));

	[HttpPost("{id:int}/cancel")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Approve)]
	public async Task<ActionResult<ApiResponse>> Cancel(int id, EvrReasonRequest request, CancellationToken ct) =>
		Ok(await reports.CancelAsync(id, request, ct));

	/// <summary>BR-EVR-003: clear the review flag of an Approved, Issued or Signed EVR.</summary>
	[HttpPost("{id:int}/mark-reviewed")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> MarkReviewed(int id, EvrReasonRequest request, CancellationToken ct) =>
		Ok(await reports.MarkReviewedAsync(id, request, ct));

	/// <summary>Ruling R6: the memo PDF, rendered on demand (a draft is watermarked; a cancelled EVR has none, 409).</summary>
	[HttpGet("{id:int}/memo")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<IActionResult> Memo(int id, CancellationToken ct)
	{
		var memo = await reports.GetMemoAsync(id, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		return File(memo.Content, EvrMemoFile.ContentType, memo.FileName);
	}

	/// <summary>Render the memo again and record whether it rendered (Issue needs MemoStatus Generated).</summary>
	[HttpPost("{id:int}/memo/regenerate")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse<EvrMemoStateDto>>> RegenerateMemo(int id, CancellationToken ct) =>
		Ok(await reports.RegenerateMemoAsync(id, ct));

	// ---- Signing requests (BR-EVR-004) ------------------------------------------------------------------------------

	/// <summary>Send an Issued EVR to its head (the default head unless one is chosen), with optional Cc.</summary>
	[HttpPost("{id:int}/signing/send")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> Send(int id, SendEvrForSigningRequest request, CancellationToken ct) =>
		Ok(await signing.SendAsync(id, request, ct));

	/// <summary>Send up to 10 to their default heads; always 200 with each item's outcome.</summary>
	[HttpPost("signing/send-many")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse<EvrBulkResultDto>>> SendMany(SendManyEvrForSigningRequest request, CancellationToken ct) =>
		Ok(await signing.SendManyAsync(request, ct));

	/// <summary>The default head and the blocker (if any) of 1 to 50 EVRs, before a send.</summary>
	[HttpPost("signing/preview")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse<List<EvrSigningPreviewDto>>>> Preview(EvrSigningPreviewRequest request, CancellationToken ct) =>
		Ok(await signing.PreviewAsync(request, ct));

	[HttpGet("{id:int}/signing/head-candidates")]
	[NoStore]
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse<List<EvrHeadCandidateDto>>>> HeadCandidates(int id, [FromQuery] string? search, CancellationToken ct) =>
		Ok(await signing.GetHeadCandidatesAsync(id, search, ct));

	[HttpPost("{id:int}/signing/resend")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> Resend(int id, CancellationToken ct) =>
		Ok(await signing.ResendAsync(id, ct));

	[HttpPost("{id:int}/signing/void")]
	[RequestSizeLimit(WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> Void(int id, EvrReasonRequest request, CancellationToken ct) =>
		Ok(await signing.VoidAsync(id, request, ct));
}
