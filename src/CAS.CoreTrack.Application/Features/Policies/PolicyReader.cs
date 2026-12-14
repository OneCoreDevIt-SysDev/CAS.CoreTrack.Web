using System.Linq.Expressions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Pol;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Policies;

/// <summary>
/// One (document, employee) pair of the required set (BR-POL-004). A class with settable members so EF can project
/// it on both sides of a UNION and filter on it afterwards.
/// </summary>
public sealed class PolicyRequiredPair
{
	public int DocumentId { get; set; }
	public int EmployeeId { get; set; }
}

/// <summary>
/// An HRIS employee as the Policies pages show them (app.OperationEmployeeView, the old portal's source). No HRIS team:
/// a Policies Business Unit is a Team Roster team (ISS-010, ADR 0011 decision 8).
/// </summary>
internal sealed record PolicyPerson(int EmployeeId, string FirstName, string LastName, int? DepartmentId,
	string? DepartmentName, bool IsActive)
{
	public string FullName => $"{FirstName} {LastName}";
}

/// <summary>A required signer of a document with its role (BR-POL-006).</summary>
internal sealed record PolicySignerRole(int DocumentId, int ManagementRoleId, string RoleLabel, string TemplatePlaceholder, int? DisplayOrder);

/// <summary>
/// Reads for the Policies services. Available rows only (ADR 0002): pol.Documents has no query filter, so every read
/// filters IsDeleted here. No access check here: callers go through <see cref="PolicyAccess"/> first.
/// </summary>
internal sealed class PolicyReader(IUnitOfWork unitOfWork, IQueryExecutor executor)
{
	/// <summary>The seeded default signer (BR-POL-006, ruling R6).</summary>
	public const string ManagementRoleCode = "Management";

	/// <summary>ADR 0002 / BR-POL-001: a deleted document is the same 404 as a missing one.</summary>
	public IQueryable<PolicyDocument> LiveDocuments() =>
		unitOfWork.Repository<PolicyDocument>().Query().Where(d => !d.IsDeleted);

	public IQueryable<PolicyAcknowledgment> Acknowledgments() => unitOfWork.Repository<PolicyAcknowledgment>().Query();

	/// <summary>Assignment rows of LIVE documents (ruling R3).</summary>
	public IQueryable<PolicyDocumentPermission> Permissions() =>
		unitOfWork.Repository<PolicyDocumentPermission>().Query().Where(p => !p.Document.IsDeleted);

	/// <summary>The employee directory the required set and the names read (may repeat an employee; never joined for names).</summary>
	public IQueryable<VwOperationEmployee> Employees() => unitOfWork.Repository<VwOperationEmployee>().Query();

	/// <summary>
	/// BR-POL-004 / ruling R4, THE required set: the ACTIVE employees matching any assignment row of a LIVE document,
	/// computed at query time and never stored. A department row matches the employee's current HRIS department; a
	/// business-unit row (a Team Roster team, ISS-010) the employees with an active <c>app.EmployeeRosters</c> row on
	/// that team while the team is active (membership only: the row's department does not filter); an employee row the
	/// employee id alone (a specifically assigned employee who transfers stays assigned). Three equi-joins UNIONed, so it
	/// is one SQL-translatable building block (distinct pairs, even when the directory repeats an employee or the roster
	/// holds two active rows). The table, the summary, <c>/mine</c>, acknowledge, add-employees, Home awaiting and the
	/// tile all read it, so they cannot disagree.
	/// </summary>
	public IQueryable<PolicyRequiredPair> RequiredPairs()
	{
		var rows = unitOfWork.Repository<PolicyDocumentPermission>().Query().Where(p => !p.Document.IsDeleted);
		var active = Employees().Where(e => e.IsActive);

		var byDepartment =
			from p in rows.Where(p => p.TeamId == null && p.EmployeeId == null)
			join e in active on (int?)p.DepartmentId equals e.DepartmentId
			select new PolicyRequiredPair { DocumentId = p.DocumentId, EmployeeId = e.EmployeeId };

		// ISS-010: TeamId is an app.RosterTeams id; never the HRIS team (an unrelated id space).
		var byTeam =
			from p in rows.Where(p => p.TeamId != null && p.EmployeeId == null)
			join member in unitOfWork.Repository<EmployeeRoster>().Query().Where(m => m.IsActive)
				on p.TeamId equals (int?)member.TeamId
			join team in unitOfWork.Repository<RosterTeam>().Query().Where(t => t.IsActive)
				on member.TeamId equals team.TeamId
			join e in active on member.EmployeeId equals e.EmployeeId
			select new PolicyRequiredPair { DocumentId = p.DocumentId, EmployeeId = e.EmployeeId };

		var byEmployee =
			from p in rows.Where(p => p.EmployeeId != null)
			join e in active on p.EmployeeId equals (int?)e.EmployeeId
			select new PolicyRequiredPair { DocumentId = p.DocumentId, EmployeeId = e.EmployeeId };

		return byDepartment.Union(byTeam).Union(byEmployee);
	}

	/// <summary>The pair has an acknowledgement (status Acknowledged, BR-POL-004), translatable.</summary>
	public Expression<Func<PolicyRequiredPair, bool>> IsAcknowledged()
	{
		var acks = Acknowledgments();
		return p => acks.Any(a => a.DocumentId == p.DocumentId && a.EmployeeId == p.EmployeeId);
	}

	/// <summary>The table / card row's SQL part; the figures and flags are added for the page (PolicyService).</summary>
	public IQueryable<PolicyListItemDto> ListItems(IQueryable<PolicyDocument> documents) =>
		documents.Select(d => new PolicyListItemDto
		{
			Id = d.DocumentId,
			DocumentName = d.DocumentName,
			// BR-POL-002 / ruling R3: the derived label, Department over Business Unit over Specific Employees, from the
			// rows in SQL, so employees added later never change it (fixes OP§12.9).
			AssignmentLevel = d.Permissions.Any(p => p.TeamId == null && p.EmployeeId == null) ? PolicyAssignmentLevels.Department
				: d.Permissions.Any(p => p.TeamId != null && p.EmployeeId == null) ? PolicyAssignmentLevels.BusinessUnit
				: PolicyAssignmentLevels.SpecificEmployees,
			FileAvailable = d.StoredFileName != null,
			CreatedAt = d.CreatedAt
		});

	/// <summary>
	/// Required and acknowledged-and-required counts per document (BR-POL-004), for the given documents, over
	/// <paramref name="requiredPairs"/> (the required set, narrowed to the caller's reach for a Department Lead: final
	/// fix wave, security audit M2).
	/// </summary>
	public async Task<Dictionary<int, (int Required, int Acknowledged)>> FiguresAsync(IReadOnlyCollection<int> documentIds,
		IQueryable<PolicyRequiredPair> requiredPairs, CancellationToken ct)
	{
		if (documentIds.Count == 0) return [];
		var ids = documentIds.ToList();
		var pairs = requiredPairs.Where(p => ids.Contains(p.DocumentId));
		var required = await executor.ToListAsync(
			pairs.GroupBy(p => p.DocumentId).Select(g => new { DocumentId = g.Key, Count = g.Count() }), ct);
		var acknowledged = await executor.ToListAsync(
			pairs.Where(IsAcknowledged()).GroupBy(p => p.DocumentId).Select(g => new { DocumentId = g.Key, Count = g.Count() }), ct);

		var acknowledgedById = acknowledged.ToDictionary(r => r.DocumentId, r => r.Count);
		return ids.Distinct().ToDictionary(id => id, id =>
			(required.FirstOrDefault(r => r.DocumentId == id)?.Count ?? 0, acknowledgedById.GetValueOrDefault(id)));
	}

	/// <summary>
	/// BR-POL-006 / ruling R6: each document's required signers, by DisplayOrder: its DocumentManagementRoleMap rows
	/// joined to ACTIVE roles; a document with NO active mapped role (no map rows, or every mapped role since made
	/// inactive; R6 refinement, fix round 1) has the single active role 'Management' (as today), so it never ends up
	/// with no signer.
	/// </summary>
	public async Task<ILookup<int, PolicySignerRole>> SignersAsync(IReadOnlyCollection<int> documentIds, CancellationToken ct)
	{
		var ids = documentIds.Distinct().ToList();
		if (ids.Count == 0) return Array.Empty<PolicySignerRole>().ToLookup(s => s.DocumentId);

		var maps = await executor.ToListAsync(
			unitOfWork.Repository<PolicyDocumentRoleMap>().Query().Where(m => ids.Contains(m.DocumentId))
				.Select(m => new
				{
					m.DocumentId, m.ManagementRoleId, m.ManagementRole.RoleLabel, m.ManagementRole.TemplatePlaceholder,
					m.ManagementRole.DisplayOrder, m.ManagementRole.IsActive
				}), ct);

		var mapped = maps.Where(m => m.IsActive).Select(m => m.DocumentId).ToHashSet();
		var management = ids.Any(id => !mapped.Contains(id))
			? await executor.FirstOrDefaultAsync(
				unitOfWork.Repository<PolicyManagementRole>().Query().Where(r => r.RoleCode == ManagementRoleCode && r.IsActive), ct)
			: null;

		var signers = maps.Where(m => m.IsActive)
			.Select(m => new PolicySignerRole(m.DocumentId, m.ManagementRoleId, m.RoleLabel, m.TemplatePlaceholder, m.DisplayOrder))
			.ToList();
		if (management is not null)
			signers.AddRange(ids.Where(id => !mapped.Contains(id)).Select(id => new PolicySignerRole(id,
				management.ManagementRoleId, management.RoleLabel, management.TemplatePlaceholder, management.DisplayOrder)));

		return signers.OrderBy(s => s.DisplayOrder ?? int.MaxValue).ThenBy(s => s.ManagementRoleId).ToLookup(s => s.DocumentId);
	}

	/// <summary>The active management signatures of the given documents (ADR 0002: superseded ones are history).</summary>
	public Task<List<PolicyManagementSignature>> ActiveManagementSignaturesAsync(IReadOnlyCollection<int> documentIds,
		CancellationToken ct)
	{
		var ids = documentIds.Distinct().ToList();
		return executor.ToListAsync(unitOfWork.Repository<PolicyManagementSignature>().Query()
			.Where(s => ids.Contains(s.DocumentId) && !s.IsDeleted), ct);
	}

	/// <summary>Every signer is signed; false for a document with no signer (nothing can be signed).</summary>
	public static bool AllSigned(IEnumerable<PolicySignerRole> signers, IEnumerable<PolicyManagementSignature> active)
	{
		var roles = signers.Select(s => s.ManagementRoleId).ToList();
		var signed = active.Select(s => s.ManagementRoleId).ToHashSet();
		return roles.Count > 0 && roles.All(signed.Contains);
	}

	/// <summary>HRIS people by id, one each (an active row wins when the view repeats an employee).</summary>
	public async Task<Dictionary<int, PolicyPerson>> PeopleAsync(IEnumerable<int> ids, CancellationToken ct)
	{
		var wanted = ids.Distinct().ToList();
		if (wanted.Count == 0) return [];
		var rows = await executor.ToListAsync(
			Employees().Where(e => wanted.Contains(e.EmployeeId))
				.Select(e => new PolicyPerson(e.EmployeeId, e.FirstName, e.LastName, e.DepartmentId,
					e.DepartmentName, e.IsActive)), ct);

		return rows.GroupBy(r => r.EmployeeId)
			.Select(g => g.OrderByDescending(r => r.IsActive).ThenBy(r => r.DepartmentId).First())
			.ToDictionary(r => r.EmployeeId);
	}

	/// <summary>
	/// The badges (ruling R10): the names at the label's level, by name. Department names come from the directory (no
	/// department view is mapped); business-unit names from <c>app.RosterTeams</c> (ISS-010). An id neither knows shows
	/// as "Department {id}" / "Business Unit {id}".
	/// </summary>
	/// <param name="visibleEmployees">Narrows the employee badges to these employees (a Department Lead's reach, final
	/// fix wave M2); null = every employee.</param>
	public async Task<Dictionary<int, IReadOnlyList<string>>> TargetsAsync(IReadOnlyDictionary<int, string> levels,
		Func<IReadOnlyCollection<int>, Task<IReadOnlySet<int>>>? visibleEmployees, CancellationToken ct)
	{
		var ids = levels.Keys.ToList();
		if (ids.Count == 0) return [];
		var rows = await executor.ToListAsync(
			unitOfWork.Repository<PolicyDocumentPermission>().Query().Where(p => ids.Contains(p.DocumentId))
				.Select(p => new { p.DocumentId, p.DepartmentId, p.TeamId, p.EmployeeId }), ct);
		if (visibleEmployees is not null)
		{
			var visible = await visibleEmployees(rows.Where(r => r.EmployeeId != null).Select(r => r.EmployeeId!.Value).Distinct().ToList());
			rows = rows.Where(r => r.EmployeeId is not { } e || visible.Contains(e)).ToList();
		}

		var departmentIds = rows.Select(r => r.DepartmentId).Distinct().ToList();
		var teamIds = rows.Where(r => r.TeamId != null && r.EmployeeId == null).Select(r => r.TeamId!.Value).Distinct().ToList();
		var departments = (await executor.ToListAsync(Employees()
				.Where(e => e.DepartmentId != null && departmentIds.Contains(e.DepartmentId.Value) && e.DepartmentName != null)
				.Select(e => new { Id = e.DepartmentId!.Value, Name = e.DepartmentName! }).Distinct(), ct))
			.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.Min(d => d.Name)!);
		// ISS-010: a business-unit row names its Team Roster team (an inactive team keeps its name on the label).
		var teams = teamIds.Count == 0
			? []
			: (await executor.ToListAsync(unitOfWork.Repository<RosterTeam>().Query()
					.Where(t => teamIds.Contains(t.TeamId))
					.Select(t => new { t.TeamId, t.TeamName }), ct))
				.ToDictionary(t => t.TeamId, t => t.TeamName);
		var people = await PeopleAsync(rows.Where(r => r.EmployeeId != null).Select(r => r.EmployeeId!.Value), ct);

		return rows.GroupBy(r => r.DocumentId).ToDictionary(g => g.Key, g =>
		{
			IEnumerable<string> names = levels[g.Key] switch
			{
				PolicyAssignmentLevels.Department => g.Where(r => r.TeamId == null && r.EmployeeId == null)
					.Select(r => departments.GetValueOrDefault(r.DepartmentId) ?? $"Department {r.DepartmentId}"),
				PolicyAssignmentLevels.BusinessUnit => g.Where(r => r.TeamId != null && r.EmployeeId == null)
					.Select(r => teams.GetValueOrDefault(r.TeamId!.Value) ?? $"Business Unit {r.TeamId}"),
				_ => g.Where(r => r.EmployeeId != null)
					.Select(r => people.GetValueOrDefault(r.EmployeeId!.Value)?.FullName ?? $"Employee {r.EmployeeId}")
			};
			return (IReadOnlyList<string>)names.Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
		});
	}
}
