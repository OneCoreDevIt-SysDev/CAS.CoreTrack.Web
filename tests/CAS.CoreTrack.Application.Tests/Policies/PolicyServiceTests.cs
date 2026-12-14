using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Tests.Scorecard;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Policies;
using static CAS.CoreTrack.Application.Tests.Policies.PolicyDb;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>PolicyService on SQLite: access (BR-POL-001), publish (BR-POL-002/003/006), add employees and delete.</summary>
public sealed class PolicyServiceTests : PolicyTestBase
{
	private const int AdminId = PolicyDb.Admin;

	// ---- BR-POL-001: access --------------------------------------------------------------------

	[Fact]
	public async Task BR_POL_001_admin_om_and_bpm_list_every_live_document()
	{
		var a = await CreateIdAsync(ToDepartments(Department19));
		var b = await CreateIdAsync(ToDepartments(Department7));

		Assert.Equal([a, b], (await TableAsync(AdminId)).Data.Select(r => r.Id).Order());
		Assert.Equal([a, b], (await TableAsync(Om)).Data.Select(r => r.Id).Order());
		Assert.Equal([a, b], (await TableAsync(Om, codes: [AccessTypeCodes.BusinessProcessManager])).Data.Select(r => r.Id).Order());
		// The Department filter: documents with a row for that department.
		Assert.Equal([b], (await TableAsync(AdminId, Department7)).Data.Select(r => r.Id));
	}

	[Fact]
	public async Task BR_POL_001_department_lead_sees_own_department_and_gets_404_on_another()
	{
		var a = await CreateIdAsync(ToDepartments(Department19, Department7));
		var b = await CreateIdAsync(ToDepartments(Department7));

		Assert.Equal([a], (await TableAsync(Dl19)).Data.Select(r => r.Id));
		Assert.NotNull(await SummaryAsync(Dl19, a));
		var hidden = await Assert.ThrowsAsync<NotFoundException>(() => SummaryAsync(Dl19, b));
		Assert.Equal(Missing(b), hidden.Message);
		await Assert.ThrowsAsync<NotFoundException>(() => As(Dl19, s => s.DeleteAsync(b)));
	}

	[Fact]
	public async Task BR_POL_001_team_lead_sees_only_assigned()
	{
		var assigned = await CreateIdAsync(ToDepartments(Department19));
		var other = await CreateIdAsync(ToDepartments(Department7));

		// No manage reach: an empty table (200), assigned documents through /mine and the employee page.
		Assert.Empty((await TableAsync(TlA)).Data);
		Assert.Equal([assigned], (await MineAsync(TlA)).Select(m => m.DocumentId));
		var header = (await As(TlA, s => s.GetByIdAsync(assigned))).Data!;
		Assert.True(header.IsAssigned && header.CanAcknowledge);

		// A manage action on an assigned document is outside manage reach: 404, as is anything not assigned.
		await Assert.ThrowsAsync<NotFoundException>(() => SummaryAsync(TlA, assigned));
		await Assert.ThrowsAsync<NotFoundException>(() =>
			As(TlA, s => s.AddEmployeesAsync(assigned, new AddPolicyEmployeesRequest { EmployeeIds = [Agent20] })));
		var hidden = await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetByIdAsync(other)));
		Assert.Equal(Missing(other), hidden.Message);
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetByIdAsync(9999)));
	}

	[Fact]
	public async Task BR_POL_001_senior_team_lead_team_lead_and_agent_get_an_empty_table()
	{
		await CreateIdAsync(ToDepartments(Department19, Department7));

		Assert.Empty((await TableAsync(Stl)).Data);
		Assert.Empty((await TableAsync(TlB)).Data);
		Assert.Empty((await TableAsync(Agent20)).Data);
		Assert.Empty((await TableAsync(Hr)).Data); // D2: HR manages nothing
	}

	[Fact]
	public async Task BR_POL_001_deleted_document_is_404_everywhere_and_keeps_its_rows()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);
		Pol.Db.SetNow(ScorecardDb.Now.AddMinutes(5));

		var deleted = await As(AdminId, s => s.DeleteAsync(id));
		Assert.Equal(PolicyMessages.Deleted, deleted.Message);

		// Soft: who and when stamped by the interceptor; files, rows and acknowledgements kept (ruling R8).
		Assert.Equal("1", Pol.Column("Documents", "IsDeleted", $"DocumentId = {id}"));
		Assert.Equal(AdminId.ToString(), Pol.Column("Documents", "UpdatedBy", $"DocumentId = {id}"));
		Assert.StartsWith("2026-12-03 10:05:00", Pol.Column("Documents", "UpdatedAt", $"DocumentId = {id}"));
		Assert.Equal(1, Pol.Count("Acknowledgments", $"DocumentId = {id}"));
		Assert.Equal(1, Pol.Count("DocumentPermissions", $"DocumentId = {id}"));
		Assert.Single(Pol.StoredFiles());

		await Assert.ThrowsAsync<NotFoundException>(() => As(AdminId, s => s.DeleteAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => SummaryAsync(AdminId, id));
		await Assert.ThrowsAsync<NotFoundException>(() => As(Agent11, s => s.GetByIdAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => AcknowledgeAsync(Agent11, id));
		await Assert.ThrowsAsync<NotFoundException>(() => Files(Agent10, s => s.PreviewAsync(id)));
		Assert.Empty((await TableAsync(AdminId)).Data);
		Assert.Empty(await MineAsync(Agent11));
	}

	// ---- BR-POL-002 / BR-POL-003: publish --------------------------------------------------------

	[Fact]
	public async Task BR_POL_002_rows_per_level_deduplicated_and_audit_stamped()
	{
		var created = await CreateAsync(AdminId, ToDepartments(Department19, Department19) with { DocumentName = "  Code of Conduct  " });
		var id = created.Data!.Id;

		Assert.Equal(PolicyMessages.Submitted, created.Message);
		Assert.Equal(1, Pol.Count("DocumentPermissions", $"DocumentId = {id}"));
		Assert.Equal("Code of Conduct", Pol.Column("Documents", "DocumentName", $"DocumentId = {id}"));
		// ADR 0010 / 0009: CreatedBy = the caller's HRIS id (interceptor), CreatedAt = server time; the row's too.
		Assert.Equal(AdminId.ToString(), Pol.Column("Documents", "CreatedBy", $"DocumentId = {id}"));
		Assert.StartsWith("2026-12-03 10:00:00", Pol.Column("Documents", "CreatedAt", $"DocumentId = {id}"));
		Assert.Equal(AdminId.ToString(), Pol.Column("DocumentPermissions", "CreatedBy", $"DocumentId = {id}"));
		Assert.StartsWith("2026-12-03 10:00:00", Pol.Column("DocumentPermissions", "CreatedAt", $"DocumentId = {id}"));

		var employees = (await CreateAsync(AdminId, ToEmployees(Agent10))).Data!;
		Assert.Equal(PolicyAssignmentLevels.SpecificEmployees, employees.AssignmentLevel);
		Assert.Equal(["First10 Last10"], employees.Targets);
	}

	[Fact]
	public async Task BR_POL_002_added_employees_keep_a_department_documents_label()
	{
		var id = await CreateIdAsync(ToDepartments(Department7));
		await As(AdminId, s => s.AddEmployeesAsync(id, new AddPolicyEmployeesRequest { EmployeeIds = [Agent10] }));

		Assert.Equal(PolicyAssignmentLevels.Department, (await TableAsync(AdminId)).Data.Single().AssignmentLevel);
	}

	[Fact]
	public async Task BR_POL_002_unknown_ids_and_an_employee_without_department_are_400()
	{
		var department = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(AdminId, ToDepartments(999)));
		Assert.Equal([PolicyMessages.DepartmentUnknown], department.Errors["DepartmentIds"]);
		var team = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(AdminId, ToBusinessUnits(999)));
		Assert.Equal([PolicyMessages.BusinessUnitUnknown], team.Errors["BusinessUnitIds"]);
		Pol.Deactivate(Agent20);
		var inactive = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(AdminId, ToEmployees(Agent20)));
		Assert.Equal([PolicyMessages.EmployeeUnknown], inactive.Errors["EmployeeIds"]);
		var noDepartment = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(AdminId, ToEmployees(NoDepartment)));
		Assert.Equal([PolicyMessages.EmployeeWithoutDepartment], noDepartment.Errors["EmployeeIds"]);

		Assert.Equal(0, Pol.Count("Documents"));
		Assert.Empty(Pol.StoredFiles()); // every lookup runs before the upload
	}

	[Fact]
	public async Task BR_POL_002_department_lead_publishes_only_into_own_department()
	{
		var department = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(Dl19, ToDepartments(Department7)));
		Assert.Equal([PolicyMessages.DepartmentOutsideOwn], department.Errors["DepartmentIds"]);
		var team = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(Dl19, ToBusinessUnits(RosterBravo)));
		Assert.Equal([PolicyMessages.BusinessUnitOutsideOwn], team.Errors["BusinessUnitIds"]);
		var employee = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(Dl19, ToEmployees(Agent20)));
		Assert.Equal([PolicyMessages.EmployeeOutsideOwn], employee.Errors["EmployeeIds"]);

		Assert.NotNull((await CreateAsync(Dl19, ToDepartments(Department19))).Data);
		Assert.NotNull((await CreateAsync(Dl19, ToBusinessUnits(RosterAlpha))).Data);
		Assert.NotNull((await CreateAsync(Dl19, ToEmployees(Agent10))).Data);
	}

	[Fact]
	public async Task BR_POL_003_non_word_refused()
	{
		var pdf = await Assert.ThrowsAsync<ValidationException>(() =>
			CreateAsync(AdminId, ToDepartments(Department19), Docx("policy.pdf", "%PDF-1.7 x"u8.ToArray())));
		Assert.True(pdf.Errors.ContainsKey("File"));
		// .doc: a valid OLE signature, still refused (it cannot be stamped, ruling R7).
		var doc = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(AdminId, ToDepartments(Department19),
			Docx("policy.doc", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 9])));
		Assert.True(doc.Errors.ContainsKey("File"));
		var none = await Assert.ThrowsAsync<ValidationException>(() =>
			As(AdminId, s => s.CreateAsync(ToDepartments(Department19), null)));
		Assert.Equal([PolicyMessages.FileRequired], none.Errors["File"]);

		Assert.Equal(0, Pol.Count("Documents"));
		Assert.Empty(Pol.StoredFiles());
	}

	[Fact]
	public async Task BR_POL_003_docx_stored_under_a_generated_name_with_the_original_kept()
	{
		var id = (await CreateAsync(AdminId, ToDepartments(Department19), Docx("Code of Conduct v2.docx"))).Data!.Id;

		var stored = Assert.Single(Pol.StoredFiles());
		Assert.Matches("^[0-9a-f]{32}\\.docx$", Path.GetFileName(stored));
		Assert.Equal(Path.GetFileName(stored), Pol.Column("Documents", "StoredFileName", $"DocumentId = {id}"));
		Assert.Equal("Code of Conduct v2.docx", Pol.Column("Documents", "FileName", $"DocumentId = {id}"));
	}

	[Fact]
	public async Task BR_POL_002_database_failure_after_upload_purges_the_stored_file()
	{
		Pol.Db.BeforeNextSave = () => throw new InvalidOperationException("database down");

		await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(AdminId, ToDepartments(Department19)));

		Assert.Equal(0, Pol.Count("Documents"));
		Assert.Empty(Pol.StoredFiles());
	}

	[Fact]
	public async Task BR_POL_002_a_login_with_no_hris_id_cannot_publish_and_stores_nothing()
	{
		var refused = await Assert.ThrowsAsync<ForbiddenException>(() =>
			As(null, s => s.CreateAsync(ToDepartments(Department19), Docx()), codes: [AccessTypeCodes.Admin]));

		Assert.Equal(PolicyMessages.NotAnEmployee, refused.Message);
		Assert.Empty(Pol.StoredFiles());
	}

	[Fact]
	public async Task BR_POL_006_default_signer_when_no_roles()
	{
		var none = await CreateIdAsync(ToDepartments(Department19));
		var named = await CreateIdAsync(ToDepartments(Department19) with { ManagementRoleIds = [ManagementRole, HrManagerRole] });

		Assert.Equal(["Management"], (await SummaryAsync(AdminId, none)).Signers.Select(s => s.RoleLabel));
		// In display order: HR Manager (1) before Management (2).
		Assert.Equal(["HR Manager", "Management"], (await SummaryAsync(AdminId, named)).Signers.Select(s => s.RoleLabel));
		Assert.Equal(0, Pol.Count("DocumentManagementRoleMap", $"DocumentId = {none}"));

		var inactive = await Assert.ThrowsAsync<ValidationException>(() =>
			CreateAsync(AdminId, ToDepartments(Department19) with { ManagementRoleIds = [RetiredRole] }));
		Assert.Equal([PolicyMessages.RoleUnknown], inactive.Errors["ManagementRoleIds"]);
	}

	[Fact]
	public async Task BR_POL_006_a_document_whose_mapped_roles_are_all_inactive_falls_back_to_management()
	{
		var id = await CreateIdAsync(ToDepartments(Department19) with { ManagementRoleIds = [HrManagerRole] });
		Pol.Db.Exec($"UPDATE pol.ManagementRoles SET IsActive = 0 WHERE ManagementRoleId = {HrManagerRole}");

		// R6 refinement (fix round 1): no dead end; Management applies, as for a document with no map rows.
		var signer = Assert.Single((await SummaryAsync(AdminId, id)).Signers);
		Assert.Equal((ManagementRole, "Management"), (signer.ManagementRoleId, signer.RoleLabel));
		await SignAsync(AdminId, id, ManagementRole);
		Assert.True((await TableAsync(AdminId)).Data.Single().ManagementSigned);
		await Assert.ThrowsAsync<ValidationException>(() => SignAsync(AdminId, id, HrManagerRole));
	}

	[Fact]
	public async Task BR_POL_006_management_roles_lists_active_roles_in_display_order()
	{
		var roles = (await As(AdminId, s => s.GetManagementRolesAsync())).Data!;
		Assert.Equal([HrManagerRole, ManagementRole], roles.Select(r => r.ManagementRoleId));
	}

	// ---- BR-POL-004: add employees, summary --------------------------------------------------------

	[Fact]
	public async Task BR_POL_004_add_employees_skip_reasons()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha), Dl19);
		await AcknowledgeAsync(Agent10, id);

		var result = (await As(Dl19, s => s.AddEmployeesAsync(id,
			new AddPolicyEmployeesRequest { EmployeeIds = [999, Agent10, Agent11, Agent20, Stl, Stl] }))).Data!;

		Assert.Equal([Stl], result.Added);
		Assert.Equal(
			[
				new PolicySkippedEmployeeDto(999, PolicySkipReasons.NotFound),
				new PolicySkippedEmployeeDto(Agent10, PolicySkipReasons.AlreadyAcknowledged),
				new PolicySkippedEmployeeDto(Agent11, PolicySkipReasons.AlreadyAssigned),
				new PolicySkippedEmployeeDto(Agent20, PolicySkipReasons.OutsideDepartment)
			],
			result.Skipped);
		// Ruling R3's employee row: the employee's current HRIS department and current roster team (ISS-010; Stl is
		// not rostered, so none, and never their HRIS team 300).
		Assert.Equal(1, Pol.Count("DocumentPermissions", $"DocumentId = {id} AND DepartmentId = 19 AND TeamId IS NULL AND EmployeeId = {Stl}"));
		Assert.Contains(Stl, (await SummaryAsync(AdminId, id)).Employees.Select(e => e.EmployeeId));

		var nothing = await As(AdminId, s => s.AddEmployeesAsync(id, new AddPolicyEmployeesRequest { EmployeeIds = [Stl] }));
		Assert.Equal(PolicyMessages.NoEmployeesAdded, nothing.Message);
		Assert.Equal(PolicySkipReasons.AlreadyAssigned, Assert.Single(nothing.Data!.Skipped).Reason);
	}

	[Fact]
	public void BR_POL_004_add_employees_empty_list_is_400()
	{
		var result = new AddPolicyEmployeesRequestValidator().Validate(new AddPolicyEmployeesRequest { EmployeeIds = [] });
		Assert.Equal(PolicyMessages.SelectEmployees, Assert.Single(result.Errors).ErrorMessage);
	}

	[Fact]
	public async Task BR_POL_004_summary_defaults_to_all_and_filters_by_status_and_name()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha));
		await AcknowledgeAsync(Agent10, id);

		var all = await SummaryAsync(AdminId, id);
		Assert.Equal([Agent10, Agent11], all.Employees.Select(e => e.EmployeeId).Order());
		Assert.Equal([Agent10], (await SummaryAsync(AdminId, id, "Acknowledged")).Employees.Select(e => e.EmployeeId));
		Assert.Equal([Agent11], (await SummaryAsync(AdminId, id, "pending")).Employees.Select(e => e.EmployeeId).Order());
		Assert.Equal([Agent11], (await SummaryAsync(AdminId, id, search: "first11")).Employees.Select(e => e.EmployeeId));

		var acknowledged = all.Employees.Single(e => e.EmployeeId == Agent10);
		Assert.True(acknowledged.CanSignCopy && acknowledged.CanDownload && !acknowledged.CopySigned);
		Assert.Equal(ScorecardDb.Now, acknowledged.AcknowledgedAt);
		Assert.False(all.Employees.Single(e => e.EmployeeId == Agent11).CanDownload);
	}

	[Fact]
	public async Task BR_POL_001_flags_follow_the_callers_permissions()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));

		var viewOnly = await As(AdminId, async s => (await s.GetSummaryAsync(id, new PolicySummaryRequest())).Data!,
			permissions: [PolicyPermissions.View]);
		Assert.False(viewOnly.CanDelete || viewOnly.CanAddEmployees || viewOnly.Signers.Any(s => s.CanSign));

		var full = await SummaryAsync(AdminId, id);
		Assert.True(full.CanDelete && full.CanAddEmployees && full.Signers.All(s => s.CanSign));
	}
}
