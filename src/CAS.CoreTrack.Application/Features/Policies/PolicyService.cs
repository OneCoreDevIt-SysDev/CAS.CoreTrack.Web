using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Pol;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Policies;

/// <summary>The permission codes the Policies controller gates on (identical strings on the client).</summary>
public static class PolicyPermissions
{
	public const string View = "policy.view";
	public const string Create = "policy.create";
	public const string Edit = "policy.edit";
	public const string Delete = "policy.delete";
	public const string Sign = "policy.sign";
	public const string Acknowledge = "policy.acknowledge";
}

/// <summary>
/// pol.Documents (Plan 06), in the shape of the sibling record services. Access is <see cref="PolicyAccess"/> on every
/// call (ruling R1); the required set is <see cref="PolicyReader.RequiredPairs"/> everywhere (ruling R4).
/// </summary>
public sealed class PolicyService(
	IUnitOfWork unitOfWork,
	IQueryExecutor executor,
	IDataTableBuilder dataTable,
	ICurrentUser currentUser,
	IEmployeeDirectory directory,
	IFileStore fileStore,
	IFileReader fileReader,
	IPolicyDocumentInspector inspector,
	IRecordScope scope,
	IRosterPickerService pickers,
	IDateTimeProvider clock,
	ILogger<PolicyService> logger) : IPolicyService
{
	/// <summary>The download base for an upload whose name is unusable.</summary>
	public const string DefaultFileName = "policy-document.docx";

	/// <summary>The assignment rows' unique key (ruling R9: an Add Employees race).</summary>
	public const string PermissionUnique = "UQ_DocumentPermissions_Document_Scope";

	/// <summary>Server-owned, named against <see cref="PolicyListItemDto"/>; searchable = string columns only.</summary>
	private static readonly DataTableOptions TableOptions = new()
	{
		DefaultSortColumn = "Id",
		SortableColumns = ["Id", "DocumentName", "CreatedAt"],
		SearchableColumns = ["DocumentName"]
	};

	private readonly PolicyReader _reader = new(unitOfWork, executor);
	private PolicyAccess? _access;

	private PolicyAccess Access => _access ??= new PolicyAccess(currentUser, directory, _reader, executor, scope);

	public async Task<ApiResponse<DataTableResponse<PolicyListItemDto>>> GetTableAsync(PolicyTableRequest request,
		CancellationToken ct = default)
	{
		// Ruling R10 / BR-POL-001: the caller's MANAGE reach only, before paging (STL / TL / Agent: no rows).
		var caller = await Access.CallerAsync(ct);
		var documents = PolicyAccess.Managed(_reader.LiveDocuments(), caller);
		if (request.DepartmentId is { } department)
			documents = documents.Where(d => d.Permissions.Any(p => p.DepartmentId == department));

		var page = await dataTable.BuildProjectedAsync(_reader.ListItems(documents), request, TableOptions, ct);
		page.Data = await CompleteAsync(page.Data, ct);
		return ApiResponses.Ok(page);
	}

	public async Task<ApiResponse<PolicySummaryDto>> GetSummaryAsync(int id, PolicySummaryRequest request,
		CancellationToken ct = default)
	{
		// BR-POL-001: manage reach (a DL's other-department document, or one the caller is only assigned, is 404).
		await Access.ManagedAsync(id, ct);
		var row = (await CompleteAsync(await executor.ToListAsync(_reader.ListItems(_reader.LiveDocuments().Where(d => d.DocumentId == id)), ct), ct)).Single();

		// BR-POL-004: required now, plus acknowledgements by employees no longer required (listed, never counted).
		// Final fix wave (security audit M2): a Department Lead sees only the employees in their reach.
		var requiredInReach = await Access.InReachAsync(_reader.RequiredPairs().Where(p => p.DocumentId == id), p => p.EmployeeId, ct);
		var acknowledgementsInReach = await Access.InReachAsync(_reader.Acknowledgments().Where(a => a.DocumentId == id), a => a.EmployeeId, ct);
		var required = (await executor.ToListAsync(requiredInReach.Select(p => p.EmployeeId), ct)).ToHashSet();
		var acknowledgements = (await executor.ToListAsync(acknowledgementsInReach
				.Select(a => new { a.EmployeeId, a.SignedAt }), ct))
			.GroupBy(a => a.EmployeeId).ToDictionary(g => g.Key, g => g.Min(a => a.SignedAt));
		var copies = (await executor.ToListAsync(unitOfWork.Repository<PolicyEmployeeAdminSignature>().Query()
				.Where(s => s.DocumentId == id && !s.IsDeleted)
				.Select(s => new { s.EmployeeId, s.SignedByName, s.SignedByEmployeeId, s.SignedAt }), ct))
			.GroupBy(s => s.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.SignedAt).First());

		var signers = (await _reader.SignersAsync([id], ct))[id].ToList();
		var signatures = await _reader.ActiveManagementSignaturesAsync([id], ct);
		var people = await _reader.PeopleAsync(required.Concat(acknowledgements.Keys)
			.Concat(signatures.Select(s => s.SignedByEmployeeId).OfType<int>())
			.Concat(copies.Values.Select(c => c.SignedByEmployeeId).OfType<int>()), ct);
		string? NameOf(string? snapshot, int? employeeId) =>
			snapshot ?? (employeeId is { } e ? people.GetValueOrDefault(e)?.FullName : null);
		// ISS-010 / ADR 0011 section 6: the Business Unit shown is the employee's current roster team (none: blank).
		var businessUnits = await RosterTeamNames.CurrentTeamNamesAsync(unitOfWork, executor,
			required.Union(acknowledgements.Keys).ToList(), ct);

		var canSign = await currentUser.HasPermissionAsync(PolicyPermissions.Sign, ct);
		// Final fix wave M2: the document-level signature needs the whole document in a Department Lead's department.
		var canSignDocument = canSign && (await Access.BeyondMyDepartmentAsync([id], ct)).Count == 0;
		var employees = required.Union(acknowledgements.Keys).Select(employeeId =>
		{
			var person = people.GetValueOrDefault(employeeId);
			var acknowledged = acknowledgements.TryGetValue(employeeId, out var at);
			var copy = copies.GetValueOrDefault(employeeId);
			return new PolicyEmployeeStatusDto
			{
				EmployeeId = employeeId,
				EmployeeName = person?.FullName,
				DepartmentName = person?.DepartmentName,
				BusinessUnit = businessUnits.GetValueOrDefault(employeeId),
				Status = acknowledged ? PolicyStatuses.Acknowledged : PolicyStatuses.Pending,
				AcknowledgedAt = acknowledged ? at : null,
				IsRequired = required.Contains(employeeId),
				CopySigned = copy is not null,
				CopySignedBy = copy is null ? null : NameOf(copy.SignedByName, copy.SignedByEmployeeId),
				CopySignedAt = copy?.SignedAt,
				// Ruling R6: Sign Copy only after the employee acknowledged (old EmployeeCopySignatureAction.jsx).
				CanSignCopy = acknowledged && canSign,
				// Ruling R7: a manager downloads an ACKNOWLEDGED employee's copy.
				CanDownload = acknowledged && row.FileAvailable
			};
		});

		// Ruling R10: default all (fixes OP§12.11), then the name search.
		var status = string.IsNullOrWhiteSpace(request.Status) ? PolicySummaryFilters.All : request.Status.Trim().ToLowerInvariant();
		employees = status switch
		{
			PolicySummaryFilters.Acknowledged => employees.Where(e => e.Status == PolicyStatuses.Acknowledged),
			PolicySummaryFilters.Pending => employees.Where(e => e.Status == PolicyStatuses.Pending),
			_ => employees
		};
		if (!string.IsNullOrWhiteSpace(request.Search))
		{
			var search = request.Search.Trim();
			employees = employees.Where(e => e.EmployeeName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
		}

		var signed = signatures.ToDictionary(s => s.ManagementRoleId);
		return ApiResponses.Ok(new PolicySummaryDto
		{
			DocumentId = row.Id,
			DocumentName = row.DocumentName,
			AssignmentLevel = row.AssignmentLevel,
			Targets = row.Targets,
			CreatedAt = row.CreatedAt,
			FileAvailable = row.FileAvailable,
			Required = row.Required,
			Acknowledged = row.Acknowledged,
			Pending = row.Pending,
			Progress = row.Progress,
			ManagementSigned = row.ManagementSigned,
			CanAddEmployees = await currentUser.HasPermissionAsync(PolicyPermissions.Edit, ct),
			CanDelete = row.CanDelete,
			Signers = signers.Select(s =>
			{
				var signature = signed.GetValueOrDefault(s.ManagementRoleId);
				return new PolicySignerDto
				{
					ManagementRoleId = s.ManagementRoleId,
					RoleLabel = s.RoleLabel,
					Signed = signature is not null,
					SignerName = signature is null ? null : NameOf(signature.SignedByName, signature.SignedByEmployeeId),
					SignedAt = signature?.SignedAt,
					CanSign = canSignDocument
				};
			}).ToList(),
			Employees = employees.OrderBy(e => e.EmployeeName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
				.ThenBy(e => e.EmployeeId).ToList()
		});
	}

	public async Task<ApiResponse<List<PolicyMineItemDto>>> GetMineAsync(CancellationToken ct = default)
	{
		// BR-ACC-002 / ruling R10 (fix round 1): live documents assigned to me OR acknowledged by me (my signed copy is a
		// record about me, even after I left the audience). A login with no employee id has none.
		var caller = await Access.CallerAsync(ct);
		if (caller.EmployeeId is not { } me)
			return ApiResponses.Ok(new List<PolicyMineItemDto>());

		var acknowledgements = _reader.Acknowledgments();
		var rows = await executor.ToListAsync(
			Access.Mine(_reader.LiveDocuments(), caller)
				.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.DocumentId)
				.Select(d => new
				{
					d.DocumentId,
					d.DocumentName,
					d.CreatedAt,
					FileAvailable = d.StoredFileName != null,
					AcknowledgedAt = acknowledgements.Where(a => a.DocumentId == d.DocumentId && a.EmployeeId == me)
						.Select(a => (DateTime?)a.SignedAt).FirstOrDefault()
				}), ct);

		return ApiResponses.Ok(rows.Select(r => new PolicyMineItemDto
		{
			DocumentId = r.DocumentId,
			DocumentName = r.DocumentName,
			Status = r.AcknowledgedAt is null ? PolicyStatuses.Pending : PolicyStatuses.Acknowledged,
			AcknowledgedAt = r.AcknowledgedAt,
			CreatedAt = r.CreatedAt,
			FileAvailable = r.FileAvailable
		}).ToList());
	}

	public async Task<ApiResponse<PolicyDocumentHeaderDto>> GetByIdAsync(int id, CancellationToken ct = default)
	{
		var document = await Access.VisibleAsync(id, ct);
		var caller = await Access.CallerAsync(ct);
		var acknowledgedAt = caller.EmployeeId is { } me
			? await executor.FirstOrDefaultAsync(_reader.Acknowledgments().Where(a => a.DocumentId == id && a.EmployeeId == me)
				.Select(a => (DateTime?)a.SignedAt), ct)
			: null;

		return ApiResponses.Ok(new PolicyDocumentHeaderDto
		{
			DocumentId = document.DocumentId,
			DocumentName = document.DocumentName,
			AcknowledgedAt = acknowledgedAt,
			IsAssigned = document.Assigned,
			// Final fix wave (final review I3): nobody signs what they cannot read, so a document whose file is not
			// available (migrated, not copied yet) cannot be acknowledged.
			CanAcknowledge = document.Assigned && acknowledgedAt is null && document.StoredFileName is not null,
			FileAvailable = document.StoredFileName is not null
		});
	}

	public async Task<ApiResponse<List<PolicyManagementRoleDto>>> GetManagementRolesAsync(CancellationToken ct = default) =>
		ApiResponses.Ok(await executor.ToListAsync(
			unitOfWork.Repository<PolicyManagementRole>().Query().Where(r => r.IsActive) // ADR 0002
				.OrderBy(r => r.DisplayOrder ?? int.MaxValue).ThenBy(r => r.ManagementRoleId)
				.Select(r => new PolicyManagementRoleDto
				{
					ManagementRoleId = r.ManagementRoleId,
					RoleCode = r.RoleCode,
					RoleLabel = r.RoleLabel,
					TemplatePlaceholder = r.TemplatePlaceholder,
					DisplayOrder = r.DisplayOrder
				}), ct));

	public async Task<ApiResponse<PolicyListItemDto>> CreateAsync(CreatePolicyRequest request, FileUpload? file,
		CancellationToken ct = default)
	{
		var caller = await Access.CallerAsync(ct);
		// ADR 0010: the interceptor would refuse the save (403) after the upload; refuse first so nothing is stored.
		if (caller.EmployeeId is null) throw new ForbiddenException(PolicyMessages.NotAnEmployee);
		// Ruling R1 / R2: publishing needs manage reach (a policy.create holder without it is refused on the rule).
		if (!caller.ManagesAny) throw new ConflictException(PolicyMessages.CannotPublish);
		if (file is null) throw Refused("File", PolicyMessages.FileRequired);

		// Every lookup before the upload: a refused request stores nothing.
		var targets = await TargetRowsAsync(request, caller, ct);
		var roleIds = await RoleIdsAsync(request.ManagementRoleIds, ct);

		// BR-POL-003: .docx only, the purpose's 10 MB, a generated name; the original name kept for display / download.
		var name = FileUpload.DisplayName(file.FileName, DefaultFileName);
		var stored = await StoreAsync(file, name, ct);

		var now = clock.Now; // ADR 0009: pol.DocumentPermissions.CreatedAt is not an audit-interceptor column
		var document = new PolicyDocument
		{
			DocumentName = request.DocumentName!.Trim(),
			FileName = name,
			StoredFileName = stored,
			IsDeleted = false
		};
		foreach (var target in targets)
			document.Permissions.Add(new PolicyDocumentPermission
			{
				DepartmentId = target.DepartmentId, TeamId = target.TeamId, EmployeeId = target.EmployeeId, CreatedAt = now
			});
		foreach (var roleId in roleIds)
			document.RoleMaps.Add(new PolicyDocumentRoleMap { ManagementRoleId = roleId });

		// BR-POL-002 (fixes OP§12.2): the row is saved only after the file is stored; if the save fails, the file goes.
		try
		{
			// Final fix wave (security audit H1/H2/M1/L1): the stored package must pass the inspector, else 400 + purge.
			await EnsureUsableAsync(stored, ct);
			await unitOfWork.Repository<PolicyDocument>().AddAsync(document, ct);
			await unitOfWork.SaveChangesAsync(ct);
		}
		catch
		{
			await PurgeAsync(stored);
			throw;
		}

		var row = (await CompleteAsync(await executor.ToListAsync(
			_reader.ListItems(_reader.LiveDocuments().Where(d => d.DocumentId == document.DocumentId)), ct), ct)).Single();
		return ApiResponses.Ok(row, PolicyMessages.Submitted);
	}

	public async Task<ApiResponse<AddPolicyEmployeesResultDto>> AddEmployeesAsync(int id, AddPolicyEmployeesRequest request,
		CancellationToken ct = default)
	{
		// BR-POL-001: manage reach (404 otherwise).
		await Access.ManagedAsync(id, ct);
		var caller = await Access.CallerAsync(ct);
		var ids = request.EmployeeIds!.Distinct().ToList();

		var people = await _reader.PeopleAsync(ids, ct);
		var acknowledged = (await executor.ToListAsync(_reader.Acknowledgments()
			.Where(a => a.DocumentId == id && ids.Contains(a.EmployeeId)).Select(a => a.EmployeeId), ct)).ToHashSet();
		var required = (await executor.ToListAsync(_reader.RequiredPairs()
			.Where(p => p.DocumentId == id && ids.Contains(p.EmployeeId)).Select(p => p.EmployeeId), ct)).ToHashSet();
		var ownDepartment = caller.ManagesAll ? null : caller.ManagedDepartmentId;
		// ISS-010: the row records the current roster team when there is one. No roster row is required: a policy is not
		// a record about the employee, so BR-ACC-010's 409 does not apply.
		var rosterTeams = await RosterTeamNames.CurrentTeamsAsync(unitOfWork, executor, ids, ct);

		var added = new List<int>();
		var skipped = new List<PolicySkippedEmployeeDto>();
		var now = clock.Now;
		foreach (var employeeId in ids)
		{
			// BR-POL-004 / ruling R9, in this order. An employee HRIS gives no department cannot be assigned
			// (DepartmentId is NOT NULL), so it is not_found like an unknown one.
			// ISS-006: for a caller without All reach, outside_department (ruling R2) comes before every reason that
			// describes the employee (active, acknowledged, assigned), so a Department Lead never learns anything
			// about an employee outside their department.
			var reason =
				!people.TryGetValue(employeeId, out var person) || person.DepartmentId is null ? PolicySkipReasons.NotFound
				: ownDepartment is { } own && person.DepartmentId != own ? PolicySkipReasons.OutsideDepartment
				: !person.IsActive ? PolicySkipReasons.NotFound
				: acknowledged.Contains(employeeId) ? PolicySkipReasons.AlreadyAcknowledged
				: required.Contains(employeeId) ? PolicySkipReasons.AlreadyAssigned // covered by a department / team row too
				: null;
			if (reason is not null)
			{
				skipped.Add(new PolicySkippedEmployeeDto(employeeId, reason));
				continue;
			}

			// Ruling R3's employee row: the employee's current HRIS department and current roster team (ISS-010), or none.
			await unitOfWork.Repository<PolicyDocumentPermission>().AddAsync(new PolicyDocumentPermission
			{
				DocumentId = id, DepartmentId = person!.DepartmentId!.Value, TeamId = rosterTeams.GetValueOrDefault(employeeId)?.TeamId,
				EmployeeId = employeeId, CreatedAt = now
			}, ct);
			added.Add(employeeId);
		}

		if (added.Count > 0)
		{
			try
			{
				await unitOfWork.SaveChangesAsync(ct);
			}
			catch (UniqueConstraintException race) when (race.Is(PermissionUnique))
			{
				// Another request added the same employee first (final review minor 6: only this constraint).
				throw new ConflictException(PolicyMessages.EmployeesAddedConcurrently, race);
			}
		}

		var message = added.Count > 0 ? string.Format(PolicyMessages.EmployeesAdded, added.Count) : PolicyMessages.NoEmployeesAdded;
		return ApiResponses.Ok(new AddPolicyEmployeesResultDto { Added = added, Skipped = skipped }, message);
	}

	public async Task<ApiResponse> DeleteAsync(int id, CancellationToken ct = default)
	{
		// BR-POL-001 / ruling R8: manage reach; an already deleted document is the 404 of a missing one.
		await Access.ManagedAsync(id, ct);
		// Final fix wave (security audit M2): a Department Lead deletes only a document wholly in their department.
		await Access.EnsureWholeDocumentInMyDepartmentAsync(id, ct);
		var document = await unitOfWork.Repository<PolicyDocument>().GetTrackedAsync(d => d.DocumentId == id && !d.IsDeleted, ct)
			?? throw PolicyAccess.Ref(id).NotFound();

		// ADR 0002 / BR-SIG-007: soft; the interceptor stamps UpdatedBy / UpdatedAt. Files, rows, acknowledgements and
		// signatures are kept.
		document.IsDeleted = true;
		await unitOfWork.SaveChangesAsync(ct);

		return ApiResponses.Ok(PolicyMessages.Deleted);
	}

	// ---- helpers ------------------------------------------------------------------------------

	/// <summary>
	/// The page's figures (BR-POL-004), badges, signed flag (BR-POL-006) and caller flag, for the given rows. Final fix
	/// wave (security audit M2): for a caller without All manage reach (a Department Lead) the figures count only the
	/// employees in their reach, the employee badges name only those, and <c>CanDelete</c> needs the whole document in
	/// their department.
	/// </summary>
	private async Task<List<PolicyListItemDto>> CompleteAsync(IReadOnlyList<PolicyListItemDto> rows, CancellationToken ct)
	{
		var ids = rows.Select(r => r.Id).ToList();
		var caller = await Access.CallerAsync(ct);
		var pairs = await Access.InReachAsync(_reader.RequiredPairs(), p => p.EmployeeId, ct);
		var figures = await _reader.FiguresAsync(ids, pairs, ct);
		var targets = await _reader.TargetsAsync(rows.ToDictionary(r => r.Id, r => r.AssignmentLevel),
			caller.ManagesAll ? null : employeeIds => Access.EmployeesInReachAsync(employeeIds, ct), ct);
		var signers = await _reader.SignersAsync(ids, ct);
		var signatures = (await _reader.ActiveManagementSignaturesAsync(ids, ct)).ToLookup(s => s.DocumentId);
		var canDelete = await currentUser.HasPermissionAsync(PolicyPermissions.Delete, ct);
		var beyond = await Access.BeyondMyDepartmentAsync(ids, ct);

		return rows.Select(r =>
		{
			var (required, acknowledged) = figures.GetValueOrDefault(r.Id);
			return r with
			{
				Targets = targets.GetValueOrDefault(r.Id) ?? [],
				Required = required,
				Acknowledged = acknowledged,
				Pending = required - acknowledged,
				Progress = PolicyRules.Progress(acknowledged, required),
				ManagementSigned = PolicyReader.AllSigned(signers[r.Id], signatures[r.Id]),
				CanDelete = canDelete && !beyond.Contains(r.Id)
			};
		}).ToList();
	}

	private sealed record TargetRow(int DepartmentId, int? TeamId, int? EmployeeId);

	/// <summary>
	/// BR-POL-002 / rulings R2, R3: the rows of the ONE non-empty level (the validator made sure there is exactly one),
	/// de-duplicated; unknown or inactive ids, an employee with no department, and a Department Lead's target outside
	/// their department are 400 keyed to the field. Departments and employees are checked against the active HRIS
	/// directory; business units against the Team Roster pickers (ISS-010).
	/// </summary>
	private async Task<List<TargetRow>> TargetRowsAsync(CreatePolicyRequest request, PolicyCaller caller, CancellationToken ct)
	{
		var own = caller.ManagesAll ? null : caller.ManagedDepartmentId;
		var active = _reader.Employees().Where(e => e.IsActive);

		if (request.DepartmentIds is { Count: > 0 } departmentIds)
		{
			const string field = nameof(CreatePolicyRequest.DepartmentIds);
			var ids = departmentIds.Distinct().ToList();
			if (own is { } d && ids.Any(i => i != d)) throw Refused(field, PolicyMessages.DepartmentOutsideOwn);
			var known = (await executor.ToListAsync(active.Where(e => e.DepartmentId != null && ids.Contains(e.DepartmentId.Value))
				.Select(e => e.DepartmentId!.Value).Distinct(), ct)).ToHashSet();
			if (!ids.All(known.Contains)) throw Refused(field, PolicyMessages.DepartmentUnknown);
			return ids.Select(i => new TargetRow(i, null, null)).ToList();
		}

		if (request.BusinessUnitIds is { Count: > 0 } teamIds)
		{
			const string field = nameof(CreatePolicyRequest.BusinessUnitIds);
			var ids = teamIds.Distinct().ToList();
			// ISS-010 (ADR 0011 decision 8): an ACTIVE app.RosterTeams team with a department; the row stores the roster
			// team's department. An HRIS team id is unknown here (the two id spaces are unrelated).
			var teams = (await executor.ToListAsync(unitOfWork.Repository<RosterTeam>().Query()
					.Where(t => t.IsActive && t.DepartmentId != null && ids.Contains(t.TeamId))
					.Select(t => new { t.TeamId, Department = t.DepartmentId!.Value }), ct))
				.ToDictionary(t => t.TeamId, t => t.Department);
			if (!ids.All(teams.ContainsKey)) throw Refused(field, PolicyMessages.BusinessUnitUnknown);
			// Ruling R2 first, so a Department Lead learns why another department's team is refused.
			if (own is { } d && ids.Any(i => teams[i] != d)) throw Refused(field, PolicyMessages.BusinessUnitOutsideOwn);
			// ...and only a team the Business Unit picker offers this caller (a direct call gets no more than the picker).
			var offered = await pickers.OfferedBusinessUnitIdsAsync(ScopePolicies.Policy, ids, ct);
			if (!ids.All(offered.Contains)) throw Refused(field, PolicyMessages.BusinessUnitUnknown);
			return ids.Select(i => new TargetRow(teams[i], i, null)).ToList();
		}

		{
			const string field = nameof(CreatePolicyRequest.EmployeeIds);
			var ids = request.EmployeeIds!.Distinct().ToList();
			var people = await _reader.PeopleAsync(ids, ct);
			if (!ids.All(i => people.TryGetValue(i, out var p) && p.IsActive)) throw Refused(field, PolicyMessages.EmployeeUnknown);
			if (ids.Any(i => people[i].DepartmentId is null)) throw Refused(field, PolicyMessages.EmployeeWithoutDepartment);
			if (own is { } d && ids.Any(i => people[i].DepartmentId != d)) throw Refused(field, PolicyMessages.EmployeeOutsideOwn);
			// Ruling R3 as changed by ISS-010: the HRIS department and the current roster team, or none (not required).
			var rosterTeams = await RosterTeamNames.CurrentTeamsAsync(unitOfWork, executor, ids, ct);
			return ids.Select(i => new TargetRow(people[i].DepartmentId!.Value, rosterTeams.GetValueOrDefault(i)?.TeamId, i)).ToList();
		}
	}

	/// <summary>BR-POL-006: the named roles must all be active (else 400); none named = the Management default.</summary>
	private async Task<List<int>> RoleIdsAsync(IReadOnlyList<int>? requested, CancellationToken ct)
	{
		var ids = requested?.Distinct().ToList() ?? [];
		if (ids.Count == 0) return ids;
		var active = await executor.CountAsync(
			unitOfWork.Repository<PolicyManagementRole>().Query().Where(r => ids.Contains(r.ManagementRoleId) && r.IsActive), ct);
		if (active != ids.Count) throw Refused(nameof(CreatePolicyRequest.ManagementRoleIds), PolicyMessages.RoleUnknown);
		return ids;
	}

	private async Task<string> StoreAsync(FileUpload file, string name, CancellationToken ct)
	{
		try
		{
			await using var content = file.Open();
			return (await fileStore.SaveAsync(content, FilePurpose.PolicyDocument, name, ct)).StoredFileName;
		}
		catch (ValidationException refused)
		{
			// The store's messages never echo the name; keyed to the form's file field.
			throw new ValidationException(new Dictionary<string, string[]>
			{
				["File"] = refused.Errors.SelectMany(e => e.Value).ToArray()
			});
		}
	}

	/// <summary>
	/// The stored file (opened by the name the store just returned) through <see cref="IPolicyDocumentInspector"/>: a
	/// refused package is 400 keyed <c>File</c> (the caller's catch purges it). The reason is logged as a fixed phrase
	/// with the stored GUID name only.
	/// </summary>
	private async Task EnsureUsableAsync(string storedFileName, CancellationToken ct)
	{
		PolicyPackageVerdict verdict;
		await using (var content = await fileReader.OpenReadAsync(storedFileName, FilePurpose.PolicyDocument, ct))
			verdict = await inspector.InspectAsync(content, ct);
		if (verdict.Usable) return;

		logger.LogWarning("An uploaded policy document ({StoredFileName}) was refused by the package check: {Reason}.",
			storedFileName, verdict.Reason);
		throw Refused("File", PolicyMessages.FileUnusable);
	}

	/// <summary>Compensation only (the save failed): CancellationToken.None; logged by type and stored name (a GUID).</summary>
	private async Task PurgeAsync(string storedFileName)
	{
		try
		{
			await fileStore.PurgeAsync(storedFileName, FilePurpose.PolicyDocument, CancellationToken.None);
		}
		catch (Exception ex)
		{
			logger.LogError(
				"A policy document ({StoredFileName}) could not be purged after a failed save ({ExceptionType}); the file is an orphan.",
				storedFileName, ex.GetType().Name);
		}
	}

	internal static ValidationException Refused(string field, string message) =>
		new(new Dictionary<string, string[]> { [field] = [message] });
}
