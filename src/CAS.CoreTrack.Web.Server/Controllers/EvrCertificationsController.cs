using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance Certification Summary: read with <c>evr.view</c> under <c>ScopePolicies.Evr</c> (404 out of scope),
/// recompute with <c>evr.settings</c> (Admin, BR-EVR-006). No DELETE (BR-EVR-008). The Excel export is not in Task 2b.
/// </summary>
[Route("api/evr/certifications")]
public class EvrCertificationsController(IEvrCertificationService certifications) : ApiControllerBase
{
	/// <summary>One row per trainee in scope: frozen once finalised, live before.</summary>
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<EvrCertificationRowDto>>>> List([FromQuery] EvrCertificationFilter filter, CancellationToken ct) =>
		Ok(await certifications.ListAsync(filter, ct));

	/// <summary>One frozen summary with its history (404 when the period is not finalised yet).</summary>
	[HttpGet("{enrolmentId:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<EvrCertificationDetailDto>>> Get(int enrolmentId, CancellationToken ct) =>
		Ok(await certifications.GetAsync(enrolmentId, ct));

	/// <summary>Re-evaluates a frozen summary from attendance with the enrolment's own rule set; the reason is required.</summary>
	[HttpPost("{enrolmentId:int}/recompute")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Settings)]
	public async Task<ActionResult<ApiResponse<EvrCertificationDetailDto>>> Recompute(int enrolmentId,
		[FromBody] RecomputeEvrCertificationRequest request, CancellationToken ct) =>
		Ok(await certifications.RecomputeAsync(enrolmentId, request, ct));
}
