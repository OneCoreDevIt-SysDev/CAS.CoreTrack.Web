using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Team Roster teams on the shared app.RosterTeams (BR-EVR-007; old Persistence/Applications/RosterTeamService.cs). Every
/// call is for a caller who reaches every trainee under <c>ScopePolicies.Evr</c> (Admin, OM, BPM), else 403: a team and
/// its default lead decide who reaches whom in every module (ADR 0011), so a scoped type never edits them even if
/// granted <c>evr.roster</c>. Available rows only (ADR 0002): a deleted team (<c>IsActive = 0</c>) is 404.
/// </summary>
public sealed class EvrRosterTeamService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser) : IEvrRosterTeamService
{
	public async Task<ApiResponse<List<EvrRosterTeamDto>>> GetAllAsync(CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		var teams = await DtosAsync(uow.Repository<RosterTeam>().Query().Where(t => t.IsActive), ct);
		return ApiResponses.Ok(EvrRosterLookups.SortedBy(teams, t => t.TeamName, t => t.TeamId));
	}

	public async Task<ApiResponse<EvrRosterTeamDto>> GetByIdAsync(int teamId, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		return ApiResponses.Ok(await DtoAsync(teamId, ct));
	}

	public async Task<ApiResponse<List<DropDownDto>>> GetDepartmentsAsync(CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		var departments = await executor.ToListAsync(uow.Repository<VwDepartment>().Query().Select(d => new { d.Id, d.Name }), ct);
		return ApiResponses.Ok(EvrRosterLookups.SortedBy(
			departments.DistinctBy(d => d.Id).Select(d => new DropDownDto(d.Id, d.Name ?? $"Department {d.Id}")), d => d.Name, d => d.Id));
	}

	public async Task<ApiResponse<EvrRosterTeamDto>> CreateAsync(SaveEvrRosterTeamRequest request, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		// The interceptor stamps CreatedBy with the caller's HRIS id (ADR 0010); a login with none is refused here (403).
		await currentUser.ActorAsync(ct);

		var name = EvrRosterRules.NormalizeName(request.TeamName);
		await EnsureNameFreeAsync(name, exceptTeamId: null, ct);
		if (request.DepartmentId is { } department) await EvrRosterLookups.EnsureDepartmentAsync(uow, executor, department, ct);
		if (request.DefaultTeamLeadId is { } lead) await EvrRosterLookups.EnsureActiveLeadAsync(uow, executor, lead, ct);

		var team = new RosterTeam
		{
			TeamName = name,
			DepartmentId = request.DepartmentId,
			DefaultTeamLeadId = request.DefaultTeamLeadId,
			IsActive = true
		};
		await uow.Repository<RosterTeam>().AddAsync(team, ct);
		await SaveAsync(ct);
		return ApiResponses.Ok(await DtoAsync(team.TeamId, ct), "Team added successfully.");
	}

	public async Task<ApiResponse<EvrRosterTeamDto>> UpdateAsync(int teamId, SaveEvrRosterTeamRequest request, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		await currentUser.ActorAsync(ct);
		var team = await uow.Repository<RosterTeam>().GetTrackedAsync(t => t.TeamId == teamId && t.IsActive, ct)
			?? throw NotFound(teamId);

		var name = EvrRosterRules.NormalizeName(request.TeamName);
		await EnsureNameFreeAsync(name, teamId, ct);
		// Only a NEW reference is checked: a team already pointing at a retired department or a leaver can still be renamed.
		if (request.DepartmentId is { } department && department != team.DepartmentId)
			await EvrRosterLookups.EnsureDepartmentAsync(uow, executor, department, ct);
		if (request.DefaultTeamLeadId is { } lead && lead != team.DefaultTeamLeadId)
			await EvrRosterLookups.EnsureActiveLeadAsync(uow, executor, lead, ct);

		// RosterTeamService.cs:101-103: name, department and default lead.
		team.TeamName = name;
		team.DepartmentId = request.DepartmentId;
		team.DefaultTeamLeadId = request.DefaultTeamLeadId;
		await SaveAsync(ct);
		return ApiResponses.Ok(await DtoAsync(teamId, ct), "Team updated successfully.");
	}

	public async Task<ApiResponse> DeleteAsync(int teamId, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		await currentUser.ActorAsync(ct);
		var team = await uow.Repository<RosterTeam>().GetTrackedAsync(t => t.TeamId == teamId && t.IsActive, ct)
			?? throw NotFound(teamId);

		// BR-EVR-007: refused while the team has active members (TeamRosterRules.cs:19-22), so no active assignment is
		// ever left on an inactive team (team reach reads active rows on active teams only).
		var members = await executor.CountAsync(uow.Repository<EmployeeRoster>().Query().Where(r => r.IsActive && r.TeamId == teamId), ct);
		if (EvrRosterRules.DeleteBlocker(members) is { } blocker) throw new ConflictException(blocker);

		// BR-EVR-007 / ADR 0002: soft (RosterTeamService.cs:136); UpdatedBy/UpdatedAt are the interceptor's.
		team.IsActive = false;
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok("Team deleted successfully.");
	}

	// ---- Helpers --------------------------------------------------------------------------------------------------

	private static NotFoundException NotFound(int teamId) => NotFoundException.For("Team", teamId);

	/// <summary>BR-EVR-007: unique among active teams, ignoring case like the SQL Server collation (RosterTeamRepository.cs:23-25).</summary>
	private async Task EnsureNameFreeAsync(string name, int? exceptTeamId, CancellationToken ct)
	{
		var upper = name.ToUpperInvariant();
		var taken = await uow.Repository<RosterTeam>().ExistsAsync(
			t => t.IsActive && t.TeamName.ToUpper() == upper && (exceptTeamId == null || t.TeamId != exceptTeamId), ct);
		if (taken) throw new ConflictException(EvrRosterRules.TeamNameTaken(name));
	}

	/// <summary>A save that lost the name race to another request: the active-name unique index answers (RosterTeamService.cs:72-78).</summary>
	private async Task SaveAsync(CancellationToken ct)
	{
		try
		{
			await uow.SaveChangesAsync(ct);
		}
		catch (UniqueConstraintException race) when (race.Is(EvrRosterRules.TeamNameIndex))
		{
			uow.DiscardChanges();
			throw new ConflictException(EvrRosterRules.TeamNameRace, race);
		}
	}

	private async Task<EvrRosterTeamDto> DtoAsync(int teamId, CancellationToken ct) =>
		(await DtosAsync(uow.Repository<RosterTeam>().Query().Where(t => t.TeamId == teamId && t.IsActive), ct)).SingleOrDefault()
			?? throw NotFound(teamId);

	/// <summary>Teams with department name, default lead name and active member count (RosterTeamRepository.cs:32-45).</summary>
	private async Task<List<EvrRosterTeamDto>> DtosAsync(IQueryable<RosterTeam> query, CancellationToken ct)
	{
		var teams = await executor.ToListAsync(query.Select(t => new { t.TeamId, t.TeamName, t.DepartmentId, t.DefaultTeamLeadId }), ct);
		if (teams.Count == 0) return [];

		var ids = teams.Select(t => t.TeamId).ToList();
		var counts = (await executor.ToListAsync(uow.Repository<EmployeeRoster>().Query()
				.Where(r => r.IsActive && ids.Contains(r.TeamId))
				.GroupBy(r => r.TeamId)
				.Select(g => new { TeamId = g.Key, Count = g.Count() }), ct))
			.ToDictionary(c => c.TeamId, c => c.Count);
		var departmentIds = teams.Where(t => t.DepartmentId != null).Select(t => t.DepartmentId!.Value).Distinct().ToList();
		var departments = departmentIds.Count == 0
			? []
			: (await executor.ToListAsync(uow.Repository<VwDepartment>().Query().Where(d => departmentIds.Contains(d.Id))
				.Select(d => new { d.Id, d.Name }), ct)).DistinctBy(d => d.Id).ToDictionary(d => d.Id, d => d.Name);
		var leads = await EvrRosterLookups.NamesAsync(uow, executor, teams.Select(t => t.DefaultTeamLeadId), ct);

		return teams.Select(t => new EvrRosterTeamDto
		{
			TeamId = t.TeamId,
			TeamName = t.TeamName,
			DepartmentId = t.DepartmentId,
			DepartmentName = t.DepartmentId is { } d ? departments.GetValueOrDefault(d) : null,
			DefaultTeamLeadId = t.DefaultTeamLeadId,
			DefaultTeamLeadName = t.DefaultTeamLeadId is { } l ? leads.GetValueOrDefault(l) : null,
			MemberCount = counts.GetValueOrDefault(t.TeamId)
		}).ToList();
	}
}
