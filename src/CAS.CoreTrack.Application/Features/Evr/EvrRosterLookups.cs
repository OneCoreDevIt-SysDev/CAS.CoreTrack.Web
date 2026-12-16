using System.Linq.Expressions;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Features.Scorecards;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The look-ups the Team Roster services share (BR-EVR-007). The ids written to app.RosterTeams / app.EmployeeRosters
/// decide team reach in every module (BR-ACC-001, ADR 0011), so each one is checked against an active row first: the
/// referential guards answer 409 (CONVENTIONS).
/// </summary>
internal static class EvrRosterLookups
{
	/// <summary>
	/// The Team Roster's employee set (old EmployeeRosterRepository.cs:61, over app.TraineeEmployeeView here): active,
	/// and in department 15 or an operations core service.
	/// </summary>
	public static readonly Expression<Func<VwEvrTraineeEmployee, bool>> IsTeamRosterEmployee = e =>
		e.IsActive && (e.DepartmentId == OperationsEmployees.ExtraDepartmentId || e.CoreServiceId == OperationsEmployees.CoreServiceId);

	/// <summary>
	/// The Roster page's set (old RosterService via EvrTraineeRepository.GetRosterAsync:200): active, operations
	/// department group and core service.
	/// </summary>
	public static readonly Expression<Func<VwEvrTraineeEmployee, bool>> IsRosterPageEmployee = e =>
		e.IsActive && e.DepartmentGroupId == OperationsEmployees.DepartmentGroupId && e.CoreServiceId == OperationsEmployees.CoreServiceId;

	/// <summary>BR-EVR-007: the team of an assignment must be active (TeamRosterRules.cs:29), else 409.</summary>
	public static async Task EnsureTeamActiveAsync(IUnitOfWork uow, int teamId, CancellationToken ct)
	{
		if (!await uow.Repository<RosterTeam>().ExistsAsync(t => t.TeamId == teamId && t.IsActive, ct))
			throw new ConflictException(EvrRosterRules.TeamMissing);
	}

	/// <summary>A team lead (own or default) must be an active HRIS employee, else 409 (the picker offers exactly those).</summary>
	public static async Task EnsureActiveLeadAsync(IUnitOfWork uow, IQueryExecutor executor, int leadId, CancellationToken ct)
	{
		var active = await executor.CountAsync(uow.Repository<VwEvrTraineeEmployee>().Query().Where(e => e.EmployeeId == leadId && e.IsActive), ct);
		if (active == 0) throw new ConflictException(EvrRosterRules.TeamLeadNotActive);
	}

	/// <summary>A team's department must be an active HRIS department (app.DepartmentsView lists only those), else 409.</summary>
	public static async Task EnsureDepartmentAsync(IUnitOfWork uow, IQueryExecutor executor, int departmentId, CancellationToken ct)
	{
		var found = await executor.CountAsync(uow.Repository<VwDepartment>().Query().Where(d => d.Id == departmentId), ct);
		if (found == 0) throw new ConflictException(EvrRosterRules.DepartmentMissing);
	}

	/// <summary>"First Last" per employee id (any HRIS status), one query.</summary>
	public static async Task<Dictionary<int, string>> NamesAsync(
		IUnitOfWork uow, IQueryExecutor executor, IEnumerable<int?> employeeIds, CancellationToken ct)
	{
		var ids = employeeIds.OfType<int>().Distinct().ToList();
		var employees = await EvrPeople.EmployeesAsync(uow, executor, ids, ct);
		return employees.ToDictionary(e => e.Key, e => EvrPeople.NameOf(e.Value, e.Key));
	}

	/// <summary>By name ignoring case, then by id (the old pickers' ORDER BY).</summary>
	public static List<T> SortedBy<T>(IEnumerable<T> items, Func<T, string> name, Func<T, int> id) =>
		items.OrderBy(name, StringComparer.OrdinalIgnoreCase).ThenBy(id).ToList();
}
