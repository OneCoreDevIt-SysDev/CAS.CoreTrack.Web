using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance: Team Violation Reports (Plan 09 Task 2c). The EVRs within the caller's reach
/// (<c>ScopePolicies.Evr</c>, 404 outside it), bulk sign as head, bulk cancel of Issued EVRs and the memo. BR-EVR-008:
/// no DELETE. No write is <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/team")]
public class EvrTeamController(IEvrTeamService team) : ApiControllerBase
{
	/// <summary>The team's EVRs (optional <c>status</c>, default all).</summary>
	[HttpGet("reports")]
	[NoStore]
	[HasPermission(EvrPermissions.Team)]
	public async Task<ActionResult<ApiResponse<List<EvrTeamReportDto>>>> List([FromQuery] string? status, CancellationToken ct) =>
		Ok(await team.ListAsync(status, ct));

	/// <summary>Ruling R6: the memo PDF of a team EVR, rendered on demand.</summary>
	[HttpGet("{id:int}/memo")]
	[NoStore]
	[HasPermission(EvrPermissions.Team)]
	public async Task<IActionResult> Memo(int id, CancellationToken ct)
	{
		var memo = await team.GetMemoAsync(id, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		return File(memo.Content, EvrMemoFile.ContentType, memo.FileName);
	}

	/// <summary>Sign up to 10 as the named head with one signature; always 200 with each item's outcome.</summary>
	[HttpPost("sign-many")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Team)]
	public async Task<ActionResult<ApiResponse<EvrBulkResultDto>>> SignMany(TeamSignManyEvrRequest request, CancellationToken ct) =>
		Ok(await team.SignManyAsync(request, ct));

	/// <summary>Cancel up to 10 Issued EVRs with one reason; always 200 with each item's outcome.</summary>
	[HttpPost("cancel-many")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Team)]
	public async Task<ActionResult<ApiResponse<EvrBulkResultDto>>> CancelMany(TeamCancelManyEvrRequest request, CancellationToken ct) =>
		Ok(await team.CancelManyAsync(request, ct));
}
