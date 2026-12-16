using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance rule sets (BR-EVR-006): read with <c>evr.view</c>, a new version created with <c>evr.settings</c>
/// (Admin). Versions are never edited or deleted (BR-EVR-008): no PUT, no DELETE.
/// </summary>
[Route("api/evr/rule-sets")]
public class EvrRuleSetsController(IEvrRuleSetService ruleSets) : ApiControllerBase
{
	/// <summary>Every version, newest first, with its levels and mapped departments.</summary>
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<EvrRuleSetDto>>>> GetAll(CancellationToken ct) =>
		Ok(await ruleSets.GetAllAsync(ct));

	/// <summary>The global set effective today (404 when none).</summary>
	[HttpGet("active")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<EvrRuleSetDto>>> GetActive(CancellationToken ct) =>
		Ok(await ruleSets.GetActiveAsync(ct));

	/// <summary>Creates the next version (400 with every validation error at once).</summary>
	[HttpPost]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Settings)]
	public async Task<ActionResult<ApiResponse<EvrRuleSetDto>>> Create([FromBody] CreateEvrRuleSetRequest request, CancellationToken ct) =>
		Ok(await ruleSets.CreateAsync(request, ct));
}
