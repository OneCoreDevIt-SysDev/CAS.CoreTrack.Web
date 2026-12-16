using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance detection (BR-EVR-003, ruling R5: on demand only). Every action needs <c>evr.detect</c> (Admin, OM,
/// BPM; 403 when missing) and the service also refuses any type that does not reach every trainee (403). One run at a time
/// (409). No DELETE (BR-EVR-008); the run is not <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/detection")]
public class EvrDetectionController(IEvrDetectionService detection) : ApiControllerBase
{
	/// <summary>Runs detection now (TriggerType Manual); the end is clamped to the last settled day.</summary>
	[HttpPost("run")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Detect)]
	public async Task<ActionResult<ApiResponse<EvrDetectionRunDto>>> Run([FromBody] RunEvrDetectionRequest request, CancellationToken ct) =>
		Ok(await detection.RunAsync(request, ct));

	/// <summary>The latest 50 runs, newest first.</summary>
	[HttpGet("runs")]
	[NoStore]
	[HasPermission(EvrPermissions.Detect)]
	public async Task<ActionResult<ApiResponse<List<EvrDetectionRunDto>>>> GetRuns(CancellationToken ct) =>
		Ok(await detection.GetRunsAsync(ct));

	/// <summary>One run with its counters and errors.</summary>
	[HttpGet("runs/{id:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.Detect)]
	public async Task<ActionResult<ApiResponse<EvrDetectionRunDto>>> GetRun(int id, CancellationToken ct) =>
		Ok(await detection.GetRunAsync(id, ct));
}
