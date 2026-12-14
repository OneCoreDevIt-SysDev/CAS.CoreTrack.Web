using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;

namespace CAS.CoreTrack.Application.Features.Shared.Roster;

/// <summary>An employee's current active roster team (ADR 0011 section 6).</summary>
internal sealed record CurrentRosterTeam(int TeamId, string TeamName);

/// <summary>
/// The Team Roster as the Business Unit of a record's subject (ADR 0011 section 6): the team on the employee's
/// active <c>app.EmployeeRosters</c> row, on an active <c>app.RosterTeams</c> team. Not the HRIS team.
/// </summary>
internal static class RosterTeamNames
{
	/// <summary>
	/// Current active roster team name per employee, one query for the whole set. An employee with no active roster
	/// row on an active team has no entry (the Business Unit is then null, no HRIS fallback). With several active rows
	/// (the production unique index allows one, so this is a guard) the latest <c>UpdatedAt ?? CreatedAt</c> wins,
	/// then the highest EmployeeRosterId.
	/// </summary>
	public static async Task<Dictionary<int, string>> CurrentTeamNamesAsync(
		IUnitOfWork uow, IQueryExecutor executor, IReadOnlyCollection<int> employeeIds, CancellationToken ct) =>
		(await CurrentTeamsAsync(uow, executor, employeeIds, ct)).ToDictionary(t => t.Key, t => t.Value.TeamName);

	/// <summary>
	/// <see cref="CurrentTeamNamesAsync"/> with the roster team id: the team an employee row records (Policies ruling R3
	/// as changed by ISS-010). Same selection: no entry for an employee with no active row on an active team.
	/// </summary>
	public static async Task<Dictionary<int, CurrentRosterTeam>> CurrentTeamsAsync(
		IUnitOfWork uow, IQueryExecutor executor, IReadOnlyCollection<int> employeeIds, CancellationToken ct)
	{
		var wanted = employeeIds.Distinct().ToList();
		if (wanted.Count == 0) return [];

		var rows = await executor.ToListAsync(
			from member in uow.Repository<EmployeeRoster>().Query()
			join team in uow.Repository<RosterTeam>().Query() on member.TeamId equals team.TeamId
			where member.IsActive && team.IsActive && wanted.Contains(member.EmployeeId)
			select new { member.EmployeeId, member.EmployeeRosterId, team.TeamId, team.TeamName, At = member.UpdatedAt ?? member.CreatedAt }, ct);

		return rows.GroupBy(r => r.EmployeeId).ToDictionary(
			g => g.Key,
			g =>
			{
				var current = g.OrderByDescending(r => r.At).ThenByDescending(r => r.EmployeeRosterId).First();
				return new CurrentRosterTeam(current.TeamId, current.TeamName);
			});
	}

	/// <summary>
	/// The dashboard's Business Unit filter: the employees with an active roster row on this active team, as a
	/// subquery (<c>WHERE s.EmployeeId IN (SELECT ...)</c>) so it translates on SQL Server and SQLite alike.
	/// </summary>
	public static IQueryable<int> MemberIds(IUnitOfWork uow, int teamId) =>
		from member in uow.Repository<EmployeeRoster>().Query()
		join team in uow.Repository<RosterTeam>().Query() on member.TeamId equals team.TeamId
		where member.IsActive && team.IsActive && member.TeamId == teamId
		select member.EmployeeId;
}
