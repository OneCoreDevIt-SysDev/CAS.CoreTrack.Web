using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Team Roster assignments on the shared <c>app.EmployeeRosters</c> (Plan 09 Task 2d, BR-EVR-007; ADR 0011: these rows
/// decide team reach in every module). Every action needs <c>evr.roster</c> (Admin, OM, BPM), reads included: the Team
/// Roster menu is granted to exactly its holders. DELETE removes an employee from their team by <c>IsActive = 0</c> (an
/// <c>app</c> row, not an <c>evr</c> record, ruling R14). No write is <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/employee-rosters")]
public class EvrEmployeeRostersController(IEvrEmployeeRosterService rosters) : ApiControllerBase
{
	/// <summary>The Employees tab: every active operations employee with their assignment (unassigned ones included).</summary>
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<List<EvrEmployeeRosterDto>>>> List([FromQuery] EvrEmployeeRosterFilter filter, CancellationToken ct) =>
		Ok(await rosters.ListAsync(filter, ct));

	/// <summary>The Team Lead and Default Team Lead pickers (active HRIS employees).</summary>
	[HttpGet("team-lead-candidates")]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetTeamLeadCandidates(CancellationToken ct) =>
		Ok(await rosters.GetTeamLeadCandidatesAsync(ct));

	/// <summary>An active assignment (404 when removed or unknown).</summary>
	[HttpGet("{id:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<EvrEmployeeRosterDto>>> GetById(int id, CancellationToken ct) =>
		Ok(await rosters.GetByIdAsync(id, ct));

	/// <summary>Assign to Team.</summary>
	[HttpPost]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<EvrEmployeeRosterDto>>> Assign([FromBody] AssignEvrEmployeeRosterRequest request, CancellationToken ct) =>
		Ok(await rosters.AssignAsync(request, ct));

	/// <summary>Edit Assignment: team and team lead only; the employee is fixed.</summary>
	[HttpPut("{id:int}")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<EvrEmployeeRosterDto>>> Update(int id, [FromBody] UpdateEvrEmployeeRosterRequest request, CancellationToken ct) =>
		Ok(await rosters.UpdateAsync(id, request, ct));

	/// <summary>Remove from Team (soft).</summary>
	[HttpDelete("{id:int}")]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse>> Remove(int id, CancellationToken ct) =>
		Ok(await rosters.RemoveAsync(id, ct));
}
