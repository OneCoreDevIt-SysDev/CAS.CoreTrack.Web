using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance: the Tracker, Trainee Detail and enrolment writes (Plan 09 Task 2b). Each action carries the
/// permission of BR-EVR-001 (403 when missing); the service applies <c>ScopePolicies.Evr</c> (404 out of scope, 409
/// about yourself or read-only). BR-EVR-008: no DELETE; a trainee leaves the Tracker by <c>PUT {id}/exclude</c>. No write
/// is <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/trainees")]
public class EvrTraineesController(IEvrTraineeService trainees) : ApiControllerBase
{
	/// <summary>The Tracker rows and level tiles (status Active by default; Finalising, Completed, Excluded or All).</summary>
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<EvrTrackerDto>>> GetTracker([FromQuery] EvrTrackerFilter filter, CancellationToken ct) =>
		Ok(await trainees.GetTrackerAsync(filter, ct));

	/// <summary>The caller's Trainee Attendance permissions, for button state only.</summary>
	[HttpGet("permissions")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<EvrCapabilitiesDto>>> GetCapabilities(CancellationToken ct) =>
		Ok(await trainees.GetCapabilitiesAsync(ct));

	/// <summary>The Trainee Detail page (route <c>/trainee-attendance/trainee/{enrolmentId}</c>, ruling R21).</summary>
	[HttpGet("{id:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<EvrTraineeDetailDto>>> GetDetail(int id, CancellationToken ct) =>
		Ok(await trainees.GetDetailAsync(id, ct));

	/// <summary>The Day by day tab.</summary>
	[HttpGet("{id:int}/days")]
	[NoStore]
	[HasPermission(EvrPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<EvrTraineeDayDto>>>> GetDays(int id, CancellationToken ct) =>
		Ok(await trainees.GetDaysAsync(id, ct));

	/// <summary>Add a trainee (manual enrolment), or reinstate an Excluded one with the same start date.</summary>
	[HttpPost]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Enrol)]
	public async Task<ActionResult<ApiResponse<EvrEnrolmentResultDto>>> Enrol([FromBody] EnrolEvrTraineeRequest request, CancellationToken ct) =>
		Ok(await trainees.EnrolAsync(request, ct));

	/// <summary>Remove from the Tracker: Status Excluded, Pending level events Withdrawn (BR-EVR-008).</summary>
	[HttpPut("{id:int}/exclude")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Enrol)]
	public async Task<ActionResult<ApiResponse>> Exclude(int id, [FromBody] ExcludeEvrTraineeRequest request, CancellationToken ct) =>
		Ok(await trainees.ExcludeAsync(id, request, ct));

	/// <summary>Extend training by 1 to 90 days.</summary>
	[HttpPut("{id:int}/extend")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Enrol)]
	public async Task<ActionResult<ApiResponse>> Extend(int id, [FromBody] ExtendEvrTraineeRequest request, CancellationToken ct) =>
		Ok(await trainees.ExtendAsync(id, request, ct));

	/// <summary>Add a trainee remark.</summary>
	[HttpPost("{id:int}/remarks")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Note)]
	public async Task<ActionResult<ApiResponse<EvrTraineeRemarkDto>>> AddRemark(int id, [FromBody] AddEvrRemarkRequest request, CancellationToken ct) =>
		Ok(await trainees.AddRemarkAsync(id, request, ct));
}
