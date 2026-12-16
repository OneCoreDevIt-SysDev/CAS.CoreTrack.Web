using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Roster page (BR-EVR-007; old Persistence/Applications/RosterService.cs and EvrTraineeRepository.GetRosterAsync):
/// active operations employees with EID, position, department, hire and regularisation dates, and their CURRENT Team
/// Roster team (ADR 0011 section 6; the old page showed the HRIS team, ruling R13 (bv)). Like every Team Roster call
/// (ruling R27), only a caller whose type reaches every trainee under <see cref="ScopePolicies.Evr"/> reads it (Admin,
/// OM, BPM); anyone else is 403. The rows still pass through the record scope, a no-op for reach All.
/// </summary>
public sealed class EvrRosterService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope) : IEvrRosterService
{
	public async Task<ApiResponse<List<EvrRosterRowDto>>> ListAsync(EvrRosterFilter filter, CancellationToken ct = default)
	{
		// BR-EVR-007 / ruling R27: reads need reach All, as the Team Roster's (EvrAccess.EnsureReachesAllAsync, 403).
		await currentUser.EnsureReachesAllAsync(ct);

		var query = await scope.ApplyAsync(
			uow.Repository<VwEvrTraineeEmployee>().Query().Where(EvrRosterLookups.IsRosterPageEmployee),
			ScopePolicies.Evr, e => e.EmployeeId, ct);
		if (filter.DepartmentId is { } department) query = query.Where(e => e.DepartmentId == department);
		if (filter.TeamId is { } team)
		{
			var members = RosterTeamNames.MemberIds(uow, team);
			query = query.Where(e => members.Contains(e.EmployeeId));
		}

		var employees = (await executor.ToListAsync(query, ct)).DistinctBy(e => e.EmployeeId).ToList();
		// EvrTraineeRepository.cs:203-205: part of "First Last" or of the EID, ignoring case.
		var term = filter.Search?.Trim();
		if (!string.IsNullOrEmpty(term))
			employees = employees.Where(e => $"{e.FirstName} {e.LastName}".Contains(term, StringComparison.OrdinalIgnoreCase)
				|| (e.Eid ?? string.Empty).Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

		var teams = await RosterTeamNames.CurrentTeamsAsync(uow, executor, employees.Select(e => e.EmployeeId).ToList(), ct);
		return ApiResponses.Ok(employees
			.OrderBy(e => e.LastName, StringComparer.OrdinalIgnoreCase)
			.ThenBy(e => e.FirstName, StringComparer.OrdinalIgnoreCase)
			.ThenBy(e => e.EmployeeId)
			.Select(e =>
			{
				var current = teams.GetValueOrDefault(e.EmployeeId);
				return new EvrRosterRowDto
				{
					EmployeeId = e.EmployeeId,
					Eid = e.Eid,
					Name = $"{e.FirstName} {e.LastName}".Trim(),
					SortName = $"{e.LastName}, {e.FirstName}".Trim(' ', ','),
					Position = e.Position,
					DepartmentId = e.DepartmentId,
					DepartmentName = e.DepartmentName,
					TeamId = current?.TeamId,
					TeamName = current?.TeamName,
					DateHired = e.DateHired,
					RegularizationDate = EvrRosterRules.DisplayRegularizationDate(e.DateHired, e.RegularizationDate)
				};
			}).ToList());
	}
}
