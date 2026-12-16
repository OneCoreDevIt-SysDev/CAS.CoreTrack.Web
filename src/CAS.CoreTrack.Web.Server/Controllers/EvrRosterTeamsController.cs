using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Team Roster teams on the shared <c>app.RosterTeams</c> (Plan 09 Task 2d, BR-EVR-007; ADR 0011: these rows decide team
/// reach in every module). Every action needs <c>evr.roster</c> (Admin, OM, BPM), reads included: the Team Roster menu
/// is granted to exactly its holders. DELETE is a soft delete (<c>IsActive = 0</c>) of an <c>app</c> row, not an
/// <c>evr</c> record, so the BR-EVR-008 no-DELETE rule does not cover it (ruling R14). No write is
/// <c>[ReadDuringPreview]</c> (ADR 0007).
/// </summary>
[Route("api/evr/roster-teams")]
public class EvrRosterTeamsController(IEvrRosterTeamService teams) : ApiControllerBase
{
	/// <summary>The active teams by name, with department, default lead and member count.</summary>
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<List<EvrRosterTeamDto>>>> GetAll(CancellationToken ct) =>
		Ok(await teams.GetAllAsync(ct));

	/// <summary>The team form's Department picker (active HRIS departments).</summary>
	[HttpGet("departments")]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetDepartments(CancellationToken ct) =>
		Ok(await teams.GetDepartmentsAsync(ct));

	/// <summary>An active team (404 when deleted or unknown).</summary>
	[HttpGet("{id:int}")]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<EvrRosterTeamDto>>> GetById(int id, CancellationToken ct) =>
		Ok(await teams.GetByIdAsync(id, ct));

	[HttpPost]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<EvrRosterTeamDto>>> Create([FromBody] SaveEvrRosterTeamRequest request, CancellationToken ct) =>
		Ok(await teams.CreateAsync(request, ct));

	[HttpPut("{id:int}")]
	[RequestSizeLimit(EvrReportsController.WriteRequestLimit)] // R38 (SEC M2)
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<EvrRosterTeamDto>>> Update(int id, [FromBody] SaveEvrRosterTeamRequest request, CancellationToken ct) =>
		Ok(await teams.UpdateAsync(id, request, ct));

	/// <summary>Soft delete; 409 while the team has active members.</summary>
	[HttpDelete("{id:int}")]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse>> Delete(int id, CancellationToken ct) =>
		Ok(await teams.DeleteAsync(id, ct));
}
