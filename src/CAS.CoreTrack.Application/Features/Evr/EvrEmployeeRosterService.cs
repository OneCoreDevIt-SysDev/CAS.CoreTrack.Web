using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Team Roster assignments on the shared app.EmployeeRosters (BR-EVR-007; old Persistence/Applications/
/// EmployeeRosterService.cs). Same access as <see cref="EvrRosterTeamService"/> (a caller who reaches every trainee,
/// else 403). The invariants every module's team reach relies on (EmployeeDirectorySource.ActiveRosterAsync,
/// RosterTeamNames): at most one active row per employee (409, backed by UX_EmployeeRosters_EmployeeId_Active), only on
/// an active team, a lead who is an active employee and never the employee themselves; removal is soft
/// (<c>IsActive = 0</c>); EmployeeSystemName, the SFR3 name link (BR-SFR3-004), is never set anew: edit keeps it and
/// Assign carries the employee's own link over from their removed row (ruling R28).
/// </summary>
public sealed class EvrEmployeeRosterService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser) : IEvrEmployeeRosterService
{
	public async Task<ApiResponse<List<EvrEmployeeRosterDto>>> ListAsync(EvrEmployeeRosterFilter filter, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);

		// Every operations employee (old EmployeeRosterRepository.GetListAsync:58-81: a left join, so the unassigned show),
		// and, NEW, everyone else still holding an active assignment (a leaver, a transfer out of operations), so that
		// row stays visible and removable; the old page hid it while it still counted against a team delete.
		var operations = (await executor.ToListAsync(uow.Repository<VwEvrTraineeEmployee>().Query()
			.Where(EvrRosterLookups.IsTeamRosterEmployee), ct)).DistinctBy(e => e.EmployeeId).ToList();
		var lines = await LinesAsync(uow.Repository<EmployeeRoster>().Query().Where(r => r.IsActive), ct);

		var others = lines.Keys.Except(operations.Select(e => e.EmployeeId)).ToList();
		var employees = operations.ToDictionary(e => e.EmployeeId);
		foreach (var (id, employee) in await EvrPeople.EmployeesAsync(uow, executor, others, ct))
			employees[id] = employee;

		var rows = await RowsAsync(operations.Select(e => e.EmployeeId).Concat(others).ToList(), employees, lines, ct);
		var search = filter.Search?.Trim();
		var filtered = rows
			.Where(r => filter.DepartmentId is not { } department || r.DepartmentId == department)
			.Where(r => filter.TeamId is not { } team || r.TeamId == team)
			.Where(r => filter.TeamLeadId is not { } lead || r.TeamLeadId == lead)
			.Where(r => filter.Unassigned != true || r.EmployeeRosterId is null)
			.Where(r => string.IsNullOrEmpty(search)
				|| new[] { r.EmployeeName, r.DepartmentName, r.TeamName, r.TeamLeadName, r.EffectiveTeamLeadName, r.Position }
					.Any(v => v?.Contains(search, StringComparison.OrdinalIgnoreCase) == true));
		return ApiResponses.Ok(EvrRosterLookups.SortedBy(filtered, r => r.EmployeeName, r => r.EmployeeId));
	}

	public async Task<ApiResponse<EvrEmployeeRosterDto>> GetByIdAsync(int employeeRosterId, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		return ApiResponses.Ok(await DtoAsync(employeeRosterId, ct));
	}

	public async Task<ApiResponse<List<DropDownDto>>> GetTeamLeadCandidatesAsync(CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		// The set EnsureActiveLeadAsync accepts, so a crafted id gets no more than the picker offers.
		var people = await executor.ToListAsync(uow.Repository<VwEvrTraineeEmployee>().Query().Where(e => e.IsActive)
			.Select(e => new { e.EmployeeId, e.FirstName, e.LastName }), ct);
		return ApiResponses.Ok(EvrRosterLookups.SortedBy(
			people.DistinctBy(p => p.EmployeeId).Select(p => new DropDownDto(p.EmployeeId, $"{p.FirstName} {p.LastName}".Trim())),
			d => d.Name, d => d.Id));
	}

	public async Task<ApiResponse<EvrEmployeeRosterDto>> AssignAsync(AssignEvrEmployeeRosterRequest request, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		// The interceptor stamps CreatedBy with the caller's HRIS id (ADR 0010); a login with none is refused here (403).
		await currentUser.ActorAsync(ct);

		// BR-EVR-007 (TeamRosterRules.cs:24-32): the team must be active, and one active assignment per employee.
		await EvrRosterLookups.EnsureTeamActiveAsync(uow, request.TeamId, ct);
		if (await uow.Repository<EmployeeRoster>().ExistsAsync(r => r.EmployeeId == request.EmployeeId && r.IsActive, ct))
			throw new ConflictException(EvrRosterRules.AlreadyAssigned);

		// NEW: only someone the Employees tab lists can be put into team reach, and EmployeeName (NOT NULL) needs them.
		var employee = await executor.FirstOrDefaultAsync(uow.Repository<VwEvrTraineeEmployee>().Query()
			.Where(e => e.EmployeeId == request.EmployeeId).Where(EvrRosterLookups.IsTeamRosterEmployee), ct)
			?? throw new ConflictException(EvrRosterRules.EmployeeNotEligible);
		if (request.TeamLeadId is { } lead) await EvrRosterLookups.EnsureActiveLeadAsync(uow, executor, lead, ct);

		var row = new EmployeeRoster
		{
			EmployeeId = request.EmployeeId,
			EmployeeName = EvrPeople.NameOf(employee, request.EmployeeId),
			// BR-EVR-007 / ruling R28: Trainee Attendance never sets a new SFR3 name link (BR-SFR3-004); it only carries
			// the employee's own link over from their removed assignment, so Remove then Assign does not lose it.
			EmployeeSystemName = await CarriedSystemNameAsync(request.EmployeeId, ct),
			TeamId = request.TeamId,
			TeamLeadId = request.TeamLeadId,
			IsActive = true
		};
		await uow.Repository<EmployeeRoster>().AddAsync(row, ct);
		try
		{
			await uow.SaveChangesAsync(ct);
		}
		catch (UniqueConstraintException race) when (race.Is(EvrRosterRules.EmployeeIndex))
		{
			// Another request assigned the same employee between the check and the save (EmployeeRosterService.cs:84-90).
			// A race on UX_EmployeeRosters_EmployeeSystemName_Active (the carried name linked to someone else in between)
			// is not caught here: it stays the generic 409 "... saved at the same time ... try again", which is true.
			uow.DiscardChanges();
			throw new ConflictException(EvrRosterRules.AlreadyAssigned, race);
		}
		return ApiResponses.Ok(await DtoAsync(row.EmployeeRosterId, ct), "Employee assigned successfully.");
	}

	/// <summary>
	/// Ruling R28: the <c>EmployeeSystemName</c> of the employee's most recent removed assignment (latest
	/// <c>UpdatedAt ?? CreatedAt</c>, then highest id), or null when they have none, or when an active row now holds that
	/// name (<c>UX_EmployeeRosters_EmployeeSystemName_Active</c>: one active row per non-null name, case-insensitive), so
	/// the insert never trips that index.
	/// </summary>
	private async Task<string?> CarriedSystemNameAsync(int employeeId, CancellationToken ct)
	{
		var name = await executor.FirstOrDefaultAsync(uow.Repository<EmployeeRoster>().Query()
			.Where(r => r.EmployeeId == employeeId && !r.IsActive)
			.OrderByDescending(r => r.UpdatedAt ?? r.CreatedAt)
			.ThenByDescending(r => r.EmployeeRosterId)
			.Select(r => r.EmployeeSystemName), ct);
		if (string.IsNullOrEmpty(name)) return null;

		var upper = name.ToUpperInvariant();
		var held = await uow.Repository<EmployeeRoster>().ExistsAsync(
			r => r.IsActive && r.EmployeeSystemName != null && r.EmployeeSystemName.ToUpper() == upper, ct);
		return held ? null : name;
	}

	public async Task<ApiResponse<EvrEmployeeRosterDto>> UpdateAsync(int employeeRosterId, UpdateEvrEmployeeRosterRequest request,
		CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		await currentUser.ActorAsync(ct);
		var row = await uow.Repository<EmployeeRoster>().GetTrackedAsync(r => r.EmployeeRosterId == employeeRosterId && r.IsActive, ct)
			?? throw NotFound(employeeRosterId);

		// BR-EVR-007: the employee is fixed (EmployeeRosterService.cs:109-110), so request.EmployeeId is ignored and the
		// own-lead rule is judged against the stored employee.
		if (request.TeamLeadId == row.EmployeeId)
			throw new ValidationException(new Dictionary<string, string[]> { [nameof(request.TeamLeadId)] = [EvrRosterRules.OwnTeamLead] });
		await EvrRosterLookups.EnsureTeamActiveAsync(uow, request.TeamId, ct);
		// Only a NEW lead is checked, so an assignment under a lead who has since left can still be moved to another team.
		if (request.TeamLeadId is { } lead && lead != row.TeamLeadId)
			await EvrRosterLookups.EnsureActiveLeadAsync(uow, executor, lead, ct);

		// Team and team lead only (EmployeeRosterService.cs:116-117): EmployeeId, EmployeeName and EmployeeSystemName are
		// untouched, so the SFR3 link survives the edit.
		row.TeamId = request.TeamId;
		row.TeamLeadId = request.TeamLeadId;
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok(await DtoAsync(employeeRosterId, ct), "Assignment updated successfully.");
	}

	public async Task<ApiResponse> RemoveAsync(int employeeRosterId, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		await currentUser.ActorAsync(ct);
		var row = await uow.Repository<EmployeeRoster>().GetTrackedAsync(r => r.EmployeeRosterId == employeeRosterId && r.IsActive, ct)
			?? throw NotFound(employeeRosterId);

		// BR-EVR-007 / ADR 0002: soft (EmployeeRosterService.cs:141). The employee leaves team reach (BR-ACC-001) and no
		// record can be created about them until they are assigned again (BR-ACC-010). The row, with its
		// EmployeeSystemName, stays.
		row.IsActive = false;
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok("Assignment removed successfully.");
	}

	// ---- Helpers --------------------------------------------------------------------------------------------------

	private static NotFoundException NotFound(int id) => NotFoundException.For("Team Roster assignment", id);

	private sealed record Line(int EmployeeRosterId, int EmployeeId, string EmployeeName, int TeamId, string TeamName,
		int? TeamLeadId, int? DefaultTeamLeadId, DateTime At);

	/// <summary>
	/// Assignment rows with their team, keyed by employee. The team is joined whatever its state, so a legacy row on a
	/// deleted team still shows. With two active rows (the unique index allows one, so this is a guard) the latest
	/// <c>UpdatedAt ?? CreatedAt</c> wins, as in RosterTeamNames.
	/// </summary>
	private async Task<Dictionary<int, Line>> LinesAsync(IQueryable<EmployeeRoster> rows, CancellationToken ct)
	{
		var lines = await executor.ToListAsync(
			from r in rows
			join t in uow.Repository<RosterTeam>().Query() on r.TeamId equals t.TeamId
			select new Line(r.EmployeeRosterId, r.EmployeeId, r.EmployeeName, r.TeamId, t.TeamName, r.TeamLeadId, t.DefaultTeamLeadId,
				r.UpdatedAt ?? r.CreatedAt), ct);
		return lines.GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key,
			g => g.OrderByDescending(l => l.At).ThenByDescending(l => l.EmployeeRosterId).First());
	}

	private async Task<EvrEmployeeRosterDto> DtoAsync(int employeeRosterId, CancellationToken ct)
	{
		var lines = await LinesAsync(uow.Repository<EmployeeRoster>().Query()
			.Where(r => r.EmployeeRosterId == employeeRosterId && r.IsActive), ct);
		if (lines.Count == 0) throw NotFound(employeeRosterId);
		var employees = await EvrPeople.EmployeesAsync(uow, executor, lines.Keys, ct);
		return (await RowsAsync(lines.Keys.ToList(), employees, lines, ct)).Single();
	}

	private async Task<List<EvrEmployeeRosterDto>> RowsAsync(IReadOnlyList<int> employeeIds,
		IReadOnlyDictionary<int, VwEvrTraineeEmployee> employees, IReadOnlyDictionary<int, Line> lines, CancellationToken ct)
	{
		var leads = await EvrRosterLookups.NamesAsync(uow, executor,
			lines.Values.SelectMany(l => new[] { l.TeamLeadId, l.DefaultTeamLeadId }), ct);
		string? LeadName(int? id) => id is { } lead ? leads.GetValueOrDefault(lead) ?? $"Employee {lead}" : null;

		return employeeIds.Distinct().Select(id =>
		{
			var employee = employees.GetValueOrDefault(id);
			var line = lines.GetValueOrDefault(id);
			// BR-ACC-001: the effective lead is the assignment's own lead, else the team's default.
			var effective = line is null ? null : line.TeamLeadId ?? line.DefaultTeamLeadId;
			return new EvrEmployeeRosterDto
			{
				EmployeeRosterId = line?.EmployeeRosterId,
				EmployeeId = id,
				EmployeeName = employee is not null ? EvrPeople.NameOf(employee, id) : line?.EmployeeName ?? $"Employee {id}",
				Position = employee?.Position,
				DepartmentId = employee?.DepartmentId,
				DepartmentName = employee?.DepartmentName,
				IsActiveEmployee = employee?.IsActive == true,
				TeamId = line?.TeamId,
				TeamName = line?.TeamName,
				TeamLeadId = line?.TeamLeadId,
				TeamLeadName = LeadName(line?.TeamLeadId),
				EffectiveTeamLeadId = effective,
				EffectiveTeamLeadName = LeadName(effective)
			};
		}).ToList();
	}
}
