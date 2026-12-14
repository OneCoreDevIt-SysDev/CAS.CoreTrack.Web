using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Shared.Roster;

/// <summary>
/// Departments, business units (roster teams) and employees for the record pickers, from
/// <c>app.RosterTeams</c> / <c>app.EmployeeRosters</c> (ADR 0011). Each list is derived from the roster rows
/// the caller's record scope reaches (ADR 0006), and the caller is removed first (BR-ACC-004), so a Team Lead
/// rostered on another team is not offered that team. Departments are the roster teams' departments.
/// </summary>
public sealed class RosterPickerService(
	IUnitOfWork unitOfWork,
	IQueryExecutor executor,
	IRecordScope scope,
	IEmployeeDirectory directory) : IRosterPickerService
{
	public async Task<ApiResponse<List<DropDownDto>>> GetDepartmentsAsync(ScopePolicy policy, CancellationToken ct = default)
	{
		var ids = await executor.ToListAsync(
			(await ReachableAsync(policy, ct))
				.Where(r => r.TeamDepartmentId != null)
				.Select(r => r.TeamDepartmentId!.Value)
				.Distinct(), ct);

		var names = ids.Count == 0
			? []
			: await executor.ToListAsync(
				unitOfWork.Repository<VwDepartment>().Query().Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, d.Name }), ct);

		return ApiResponses.Ok(Sorted(ids.Select(id =>
			new DropDownDto(id, names.FirstOrDefault(n => n.Id == id)?.Name ?? $"Department {id}"))));
	}

	public async Task<ApiResponse<List<DropDownDto>>> GetBusinessUnitsAsync(ScopePolicy policy, int departmentId, CancellationToken ct = default)
	{
		var rows = await executor.ToListAsync(
			(await ReachableAsync(policy, ct))
				.Where(r => r.TeamDepartmentId == departmentId)
				.Select(r => new { r.TeamId, r.TeamName })
				.Distinct(), ct);

		return ApiResponses.Ok(Sorted(rows.Select(r => new DropDownDto(r.TeamId, r.TeamName))));
	}

	public async Task<ApiResponse<List<DropDownDto>>> GetEmployeesAsync(ScopePolicy policy, int departmentId, int businessUnitId, CancellationToken ct = default)
	{
		var rows = await executor.ToListAsync(
			(await ReachableAsync(policy, ct))
				.Where(r => r.TeamId == businessUnitId && r.TeamDepartmentId == departmentId)
				.Select(r => new { r.EmployeeId, r.EmployeeName })
				.Distinct(), ct);

		return ApiResponses.Ok(Sorted(rows.Select(r => new DropDownDto(r.EmployeeId, r.EmployeeName))));
	}

	public async Task<IReadOnlySet<int>> OfferedBusinessUnitIdsAsync(ScopePolicy policy, IReadOnlyCollection<int> businessUnitIds,
		CancellationToken ct = default)
	{
		var ids = businessUnitIds.Distinct().ToList();
		if (ids.Count == 0) return new HashSet<int>();

		// The union of GetBusinessUnitsAsync over every department: a team with no department is offered under none.
		return (await executor.ToListAsync(
			(await ReachableAsync(policy, ct))
				.Where(r => r.TeamDepartmentId != null && ids.Contains(r.TeamId))
				.Select(r => r.TeamId)
				.Distinct(), ct)).ToHashSet();
	}

	/// <summary>
	/// Active roster rows on active roster teams, for employees active in HRIS, that the caller's scope reaches
	/// (ADR 0006), without the caller (BR-ACC-004). The department overload works for every policy.
	/// </summary>
	private async Task<IQueryable<RosterPickerRow>> ReachableAsync(ScopePolicy policy, CancellationToken ct)
	{
		var me = await directory.CurrentEmployeeIdAsync(ct);

		var rows =
			from member in unitOfWork.Repository<EmployeeRoster>().Query()
			join team in unitOfWork.Repository<RosterTeam>().Query() on member.TeamId equals team.TeamId
			join employee in unitOfWork.Repository<VwEvrTraineeEmployee>().Query() on member.EmployeeId equals employee.EmployeeId
			where member.IsActive && team.IsActive && employee.IsActive
			select new RosterPickerRow
			{
				EmployeeId = member.EmployeeId,
				EmployeeName = member.EmployeeName,
				TeamId = team.TeamId,
				TeamName = team.TeamName,
				TeamDepartmentId = team.DepartmentId,
				EmployeeDepartmentId = employee.DepartmentId
			};

		if (me is { } self)
			rows = rows.Where(r => r.EmployeeId != self);

		return await scope.ApplyAsync(rows, policy, r => r.EmployeeId, r => r.EmployeeDepartmentId, ct);
	}

	/// <summary>By name, ignoring case like the old pickers' SQL ORDER BY, then by id.</summary>
	private static List<DropDownDto> Sorted(IEnumerable<DropDownDto> items) =>
		items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id).ToList();

	internal sealed class RosterPickerRow
	{
		public int EmployeeId { get; set; }
		public string EmployeeName { get; set; } = string.Empty;
		public int TeamId { get; set; }
		public string TeamName { get; set; } = string.Empty;
		public int? TeamDepartmentId { get; set; }
		public int? EmployeeDepartmentId { get; set; }
	}
}
