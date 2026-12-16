using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance: My EVRs and the EVR sign page (Plan 09 Task 2c, BR-EVR-004). The named head and the EVR's
/// trainee reach an Issued or Signed EVR here; anyone else answers 404 out of their record scope and 403 within it.
/// BR-EVR-008: no DELETE. No write is <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/signing")]
public class EvrSigningController(IEvrSigningService signing) : ApiControllerBase
{
	/// <summary>My EVRs: the caller's own Issued and Signed EVRs.</summary>
	[HttpGet("my")]
	[NoStore]
	[HasPermission(EvrPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse<List<EvrMyReportDto>>>> Mine(CancellationToken ct) =>
		Ok(await signing.GetMineAsync(ct));

	/// <summary>EVRs waiting on the caller (as head, or as trainee after the head); <c>includeSigned</c> adds the rest.</summary>
	[HttpGet("to-sign")]
	[NoStore]
	[HasPermission(EvrPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse<List<EvrMyReportDto>>>> ToSign([FromQuery] bool includeSigned, CancellationToken ct) =>
		Ok(await signing.GetToSignAsync(includeSigned, ct));

	/// <summary>The sign page (frontend route <c>/trainee-attendance/sign/{id}</c>, linked from the signing e-mails).</summary>
	[HttpGet("{id:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse<EvrSignPageDto>>> Get(int id, CancellationToken ct) =>
		Ok(await signing.GetSignPageAsync(id, ct));

	/// <summary>Ruling R6: the memo PDF for the head or the trainee, rendered on demand.</summary>
	[HttpGet("{id:int}/memo")]
	[NoStore]
	[HasPermission(EvrPermissions.Acknowledge)]
	public async Task<IActionResult> Memo(int id, CancellationToken ct)
	{
		var memo = await signing.GetMemoAsync(id, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		return File(memo.Content, EvrMemoFile.ContentType, memo.FileName);
	}

	[HttpPost("{id:int}/sign-head")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse>> SignAsHead(int id, SignEvrRequest request, CancellationToken ct) =>
		Ok(await signing.SignAsHeadAsync(id, request, ct));

	/// <summary>The trainee's acknowledgement (optional explanation, at most 2,000 characters); the EVR becomes Signed.</summary>
	[HttpPost("{id:int}/sign-trainee")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse>> SignAsTrainee(int id, SignEvrRequest request, CancellationToken ct) =>
		Ok(await signing.SignAsTraineeAsync(id, request, ct));
}
