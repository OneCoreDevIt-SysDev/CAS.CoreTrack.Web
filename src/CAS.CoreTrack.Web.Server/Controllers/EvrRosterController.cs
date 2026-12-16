using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Trainee Attendance Roster page (Plan 09 Task 2d, BR-EVR-007): a view-only list of active operations employees and
/// their Team Roster team. Read with <c>evr.roster</c>: the Roster menu is granted to exactly its holders (Admin, OM,
/// BPM; App_Menus_And_Grants.sql), so nobody without the menu reads the whole roster. The service scopes the rows by
/// <c>ScopePolicies.Evr</c>.
/// </summary>
[Route("api/evr/roster")]
public class EvrRosterController(IEvrRosterService roster) : ApiControllerBase
{
	[HttpGet]
	[NoStore]
	[HasPermission(EvrPermissions.Roster)]
	public async Task<ActionResult<ApiResponse<List<EvrRosterRowDto>>>> List([FromQuery] EvrRosterFilter filter, CancellationToken ct) =>
		Ok(await roster.ListAsync(filter, ct));
}
