using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Extensions;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// SFR3 Analytics (Plan 08). Reads carry <c>sfr3.view</c>, the two imports, the link and the link's three employee-picker
/// GETs <c>sfr3.create</c> (BR-SFR3-001,
/// 403 when missing); the services also refuse any caller outside Admin, OM and BPM (<c>ScopePolicies.Sfr3</c>, 403).
/// No action is <c>[ReadDuringPreview]</c>: every read is a GET, and an Admin preview refuses the POSTs (ADR 0007).
/// BR-SFR3-007: imported rows are never edited or deleted, so this controller has no PUT, PATCH or DELETE (a reflection
/// test keeps it that way); a wrong row is corrected by importing it again (BR-SFR3-005).
/// </summary>
[Route("api/sfr3")]
public class Sfr3Controller(ISfr3ImportService imports, ISfr3RowService rows, ISfr3DashboardService dashboard)
	: ApiControllerBase
{
	/// <summary>
	/// One .xlsx of at most 20 MB (FilePurposes.ImportMaxBytes, the Sfr3Import purpose) plus the multipart framing.
	/// 21,000,000 bytes, below IIS's default maxAllowedContentLength (30,000,000), so the server needs no change.
	/// </summary>
	public const long ImportRequestLimit = 21_000_000;

	/// <summary>
	/// multipart/form-data with the Performance Metrics .xlsx in <c>file</c>. 409 when another import is running (ruling R26,
	/// one at a time); 400 for an unreadable, oversized (50 MB unpacked) or over-long (100,000 rows) workbook.
	/// </summary>
	[HttpPost("imports/metrics")]
	[RequestSizeLimit(ImportRequestLimit)]
	[RequestFormLimits(MultipartBodyLengthLimit = ImportRequestLimit)]
	[HasPermission(Sfr3Permissions.Create)]
	public async Task<ActionResult<ApiResponse<Sfr3ImportBatchDetailDto>>> ImportMetrics(IFormFile? file, CancellationToken ct) =>
		Ok(await imports.ImportMetricsAsync(file.AsUpload(), ct));

	/// <summary>multipart/form-data with the Scorecard Aggregate .xlsx in <c>file</c>; the same limits as the metrics import.</summary>
	[HttpPost("imports/aggregates")]
	[RequestSizeLimit(ImportRequestLimit)]
	[RequestFormLimits(MultipartBodyLengthLimit = ImportRequestLimit)]
	[HasPermission(Sfr3Permissions.Create)]
	public async Task<ActionResult<ApiResponse<Sfr3ImportBatchDetailDto>>> ImportAggregates(IFormFile? file, CancellationToken ct) =>
		Ok(await imports.ImportAggregatesAsync(file.AsUpload(), ct));

	/// <summary>The import batches, newest first (<c>?importType=PERFORMANCE_METRICS|SCORECARD_AGGREGATES</c>, paged).</summary>
	[HttpGet("imports")]
	[NoStore]
	[HasPermission(Sfr3Permissions.View)]
	public async Task<ActionResult<ApiResponse<DataTableResponse<Sfr3ImportBatchDto>>>> GetBatches(
		[FromQuery] Sfr3ImportBatchTableRequest request, CancellationToken ct) =>
		Ok(await imports.GetBatchesAsync(request, ct));

	/// <summary>One batch with its counts and row issues.</summary>
	[HttpGet("imports/{id:int}")]
	[NoStore]
	[HasPermission(Sfr3Permissions.View)]
	public async Task<ActionResult<ApiResponse<Sfr3ImportBatchDetailDto>>> GetBatch(int id, CancellationToken ct) =>
		Ok(await imports.GetBatchAsync(id, ct));

	/// <summary>Current rows with no employee id (BR-SFR3-004); <c>?type=metrics|aggregates</c> narrows to one table.</summary>
	[HttpGet("unmatched")]
	[NoStore]
	[HasPermission(Sfr3Permissions.View)]
	public async Task<ActionResult<ApiResponse<DataTableResponse<Sfr3UnmatchedRowDto>>>> GetUnmatched(
		[FromQuery] Sfr3UnmatchedTableRequest request, CancellationToken ct) =>
		Ok(await rows.GetUnmatchedAsync(request, ct));

	/// <summary>
	/// BR-SFR3-004 (ruling R11): body <c>{ "type": "metrics" | "aggregates", "employeeId": n }</c>. Sets EmployeeId on
	/// that row only; never writes the Team Roster.
	/// </summary>
	[HttpPost("unmatched/{id:int}/link")]
	[HasPermission(Sfr3Permissions.Create)]
	public async Task<ActionResult<ApiResponse>> Link(int id, [FromBody] LinkSfr3RowRequest request, CancellationToken ct) =>
		Ok(await rows.LinkAsync(id, request, ct));

	// The link's employee picker (ruling R18): the Team Roster pickers (ADR 0011) under ScopePolicies.Sfr3, with Coaching's
	// route shapes. Gated by sfr3.create, as only the link uses them; the service checks BR-SFR3-001 first. The caller is
	// never listed (BR-ACC-004).

	[HttpGet("dropdowns/departments")]
	[NoStore]
	[HasPermission(Sfr3Permissions.Create)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetDepartments(CancellationToken ct) =>
		Ok(await rows.GetLinkDepartmentsAsync(ct));

	[HttpGet("dropdowns/business-units")]
	[NoStore]
	[HasPermission(Sfr3Permissions.Create)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetBusinessUnits(
		[FromQuery] int departmentId, CancellationToken ct) =>
		Ok(await rows.GetLinkBusinessUnitsAsync(departmentId, ct));

	[HttpGet("dropdowns/employees")]
	[NoStore]
	[HasPermission(Sfr3Permissions.Create)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetEmployees(
		[FromQuery] int departmentId, [FromQuery, BindRequired] int businessUnitId, CancellationToken ct) =>
		Ok(await rows.GetLinkEmployeesAsync(departmentId, businessUnitId, ct));

	/// <summary>Read-only Performance Metrics list (ruling R6): current rows, <c>from</c>/<c>to</c>/<c>cadence</c>/<c>team</c>/search, paged.</summary>
	[HttpGet("metrics")]
	[NoStore]
	[HasPermission(Sfr3Permissions.View)]
	public async Task<ActionResult<ApiResponse<DataTableResponse<Sfr3MetricRowDto>>>> GetMetrics(
		[FromQuery] Sfr3MetricTableRequest request, CancellationToken ct) =>
		Ok(await rows.GetMetricsAsync(request, ct));

	/// <summary>Read-only Scorecard Aggregate list (ruling R6): current rows, <c>from</c>/<c>to</c>/<c>cadence</c>/<c>team</c>/search, paged.</summary>
	[HttpGet("aggregates")]
	[NoStore]
	[HasPermission(Sfr3Permissions.View)]
	public async Task<ActionResult<ApiResponse<DataTableResponse<Sfr3AggregateRowDto>>>> GetAggregates(
		[FromQuery] Sfr3AggregateTableRequest request, CancellationToken ct) =>
		Ok(await rows.GetAggregatesAsync(request, ct));

	/// <summary>
	/// The analytic dashboard (ruling R7): <c>?grain=Month|Quarter|Year</c> (default Month) and <c>?period=</c> (the grain's
	/// key, or a month <c>yyyy-MM</c> at any grain; default the latest period with data). 400 on a bad grain or period.
	/// </summary>
	[HttpGet("dashboard")]
	[NoStore]
	[HasPermission(Sfr3Permissions.View)]
	public async Task<ActionResult<ApiResponse<Sfr3DashboardDto>>> GetDashboard(
		[FromQuery] Sfr3DashboardRequest request, CancellationToken ct) =>
		Ok(await dashboard.GetDashboardAsync(request, ct));
}
