using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Dashboard;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Tests.Documents;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Tests.Policies.PolicyDb;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>
/// Plan 06 final fix wave on SQLite (the real unit of work, RecordScope, file store and package inspector): the package
/// check at upload and before every stamp (security audit H1/H2/M1/L1), acknowledge needs a readable file (final review
/// I3), the Department Lead narrowing (security audit M2), deleted-document 404s (3a M5), the signer messages (3a M7)
/// and the Add Employees race filter (final review minor 6).
/// </summary>
public sealed class PolicyFinalFixWaveTests : PolicyTestBase
{
	private const int AdminId = PolicyDb.Admin;

	private Task<int> AwaitingAsync(int employeeId) => Home(employeeId);

	private async Task<int> Home(int employeeId)
	{
		await using var request = Pol.Request(employeeId);
		var source = request.ServiceProvider.GetServices<IAwaitingSignatureSource>().OfType<PolicyAwaitingSource>().Single();
		return await source.CountAsync();
	}

	private void Unavailable(int id) => Pol.Db.Exec($"UPDATE pol.Documents SET StoredFileName = NULL WHERE DocumentId = {id}");

	// ---- item 1: the package inspector ------------------------------------------------------

	[Fact]
	public async Task SEC_H1_an_upload_the_inspector_refuses_is_400_on_File_and_purges_the_stored_file()
	{
		var refused = await Assert.ThrowsAsync<ValidationException>(() =>
			CreateAsync(AdminId, ToDepartments(Department19), Docx(bytes: PolicyPackages.Nested(1_000))));

		Assert.Equal([PolicyMessages.FileUnusable], Errors(refused)["File"]);
		Assert.Empty(Pol.StoredFiles());
		Assert.Equal(0, Pol.Count("Documents"));
	}

	[Theory]
	[InlineData("bomb")]
	[InlineData("macro")]
	[InlineData("remote-template")]
	public async Task SEC_H2_M1_hostile_uploads_are_refused_and_leave_nothing(string kind)
	{
		var bytes = kind switch
		{
			"bomb" => PolicyPackages.Bomb(60),
			"macro" => PolicyPackages.Minimal(mainType: PolicyPackages.MacroMainType),
			_ => PolicyPackages.Minimal(documentRelationships:
				PolicyPackages.Relationship("attachedTemplate", "https://attacker.test/t.dotm", external: true))
		};

		var refused = await Assert.ThrowsAsync<ValidationException>(() =>
			CreateAsync(AdminId, ToDepartments(Department19), Docx(bytes: bytes)));

		Assert.Equal([PolicyMessages.FileUnusable], Errors(refused)["File"]);
		Assert.Empty(Pol.StoredFiles());
		Assert.Equal(0, Pol.Count("Documents"));
	}

	[Fact]
	public async Task SEC_H1_a_stored_bad_file_is_409_on_preview_and_download_and_is_never_stamped()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);
		// A migrated (or tampered) file that never passed the upload check.
		File.WriteAllBytes(Assert.Single(Pol.StoredFiles()), PolicyPackages.Nested(1_000));
		var stamped = Pol.Stamper.Models.Count;

		var preview = await Assert.ThrowsAsync<ConflictException>(() => Files(Agent10, s => s.PreviewAsync(id)));
		Assert.Equal(PolicyMessages.CannotDisplay, preview.Message);
		var download = await Assert.ThrowsAsync<ConflictException>(() => Files(AdminId, s => s.DownloadAsync(id, Agent10)));
		Assert.Equal(PolicyMessages.CannotDisplay, download.Message);
		Assert.Equal(stamped, Pol.Stamper.Models.Count);
		// The migrated "not available" text stays distinct.
		Assert.NotEqual(PolicyMessages.FileNotAvailable, PolicyMessages.CannotDisplay);
	}

	[Fact]
	public async Task CT06_R1_a_stored_package_with_a_dangling_relationship_is_409_on_preview_and_download_and_is_never_stamped()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);
		// The OpenXML SDK throws InvalidOperationException on this package (a 500), so it must never reach the stamper.
		File.WriteAllBytes(Assert.Single(Pol.StoredFiles()),
			PolicyPackages.Minimal(documentRelationships: PolicyPackages.Relationship("image", "media/missing.png")));
		var stamped = Pol.Stamper.Models.Count;

		var preview = await Assert.ThrowsAsync<ConflictException>(() => Files(Agent10, s => s.PreviewAsync(id)));
		Assert.Equal(PolicyMessages.CannotDisplay, preview.Message);
		var download = await Assert.ThrowsAsync<ConflictException>(() => Files(AdminId, s => s.DownloadAsync(id, Agent10)));
		Assert.Equal(PolicyMessages.CannotDisplay, download.Message);
		Assert.Equal(stamped, Pol.Stamper.Models.Count);
	}

	[Fact]
	public async Task CT06_R2_an_upload_with_a_duplicate_part_name_is_400_on_File_and_leaves_nothing()
	{
		var bytes = PolicyPackages.Append(PolicyPackages.Minimal(), "[content_types].xml", PolicyPackages.Utf8("<Types/>"));

		var refused = await Assert.ThrowsAsync<ValidationException>(() =>
			CreateAsync(AdminId, ToDepartments(Department19), Docx(bytes: bytes)));

		Assert.Equal([PolicyMessages.FileUnusable], Errors(refused)["File"]);
		Assert.Empty(Pol.StoredFiles());
		Assert.Equal(0, Pol.Count("Documents"));
	}

	[Fact]
	public async Task BR_POL_003_ISS_012_preview_and_download_of_a_stored_DDEAUTO_document_return_a_copy_without_it()
	{
		// The upload check does not look inside the text, so the file is stored as uploaded; every copy is stripped.
		const string dde = "<w:p><w:r><w:t xml:space=\"preserve\">Read this: </w:t></w:r>"
			+ "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
			+ "<w:r><w:instrText xml:space=\"preserve\"> DDEAUTO c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\" </w:instrText></w:r>"
			+ "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>Shown text</w:t></w:r>"
			+ "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>";
		Pol.Stamper.Real = new CAS.CoreTrack.Infrastructure.Documents.OpenXmlPolicyDocumentStamper();
		var id = (await CreateAsync(AdminId, ToDepartments(Department19),
			Docx(bytes: PolicyPackages.Minimal(body: dde + PolicyPackages.Body)))).Data!.Id;
		Assert.Contains("DDEAUTO", PolicyPackages.TextOf(File.ReadAllBytes(Assert.Single(Pol.StoredFiles()))));
		await AcknowledgeAsync(Agent10, id);

		var preview = await Files(Agent10, s => s.PreviewAsync(id));
		var download = await Files(AdminId, s => s.DownloadAsync(id, Agent10));

		foreach (var copy in new[] { preview.Content, download.Content })
		{
			var xml = PolicyPackages.TextOf(copy);
			Assert.DoesNotContain("DDEAUTO", xml, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("cmd.exe", xml, StringComparison.OrdinalIgnoreCase);
			Assert.Contains("Shown text", xml);
			Assert.DoesNotContain("{EmployeeSignature}", xml);
		}
	}

	// ---- item 2: acknowledge needs a readable file -----------------------------------------------

	[Fact]
	public async Task BR_POL_005_acknowledge_with_the_file_unavailable_is_409_after_the_other_checks()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent11, id);
		Unavailable(id);

		// 404 first (out of reach)...
		await Assert.ThrowsAsync<NotFoundException>(() => AcknowledgeAsync(Agent20, id));
		// ...then already acknowledged...
		var again = await Assert.ThrowsAsync<ConflictException>(() => AcknowledgeAsync(Agent11, id));
		Assert.Equal(PolicyMessages.AlreadyAcknowledged, again.Message);
		// ...then not assigned (a manager outside the audience)...
		var notMine = await Assert.ThrowsAsync<ConflictException>(() => AcknowledgeAsync(Om, id));
		Assert.Equal(PolicyMessages.NotAssigned, notMine.Message);
		// ...then the file (R7 text): nobody signs what they cannot read.
		var unreadable = await Assert.ThrowsAsync<ConflictException>(() => AcknowledgeAsync(Agent10, id));
		Assert.Equal(PolicyMessages.FileNotAvailable, unreadable.Message);
		Assert.Equal(0, Pol.Count("Acknowledgments", $"EmployeeId = {Agent10}"));
	}

	[Fact]
	public async Task BR_POL_005_can_acknowledge_needs_the_file()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		Assert.True((await As(Agent10, s => s.GetByIdAsync(id))).Data!.CanAcknowledge);

		Unavailable(id);

		var header = (await As(Agent10, s => s.GetByIdAsync(id))).Data!;
		Assert.Equal((true, false, false), (header.IsAssigned, header.CanAcknowledge, header.FileAvailable));
	}

	[Fact]
	public async Task BR_ACC_007_policy_awaiting_excludes_documents_whose_file_is_unavailable()
	{
		var readable = await CreateIdAsync(ToDepartments(Department19));
		var migrated = await CreateIdAsync(ToBusinessUnits(RosterAlpha));
		Assert.Equal(2, await AwaitingAsync(Agent10));

		Unavailable(migrated);

		Assert.Equal(1, await AwaitingAsync(Agent10));
		await AcknowledgeAsync(Agent10, readable);
		Assert.Equal(0, await AwaitingAsync(Agent10));
	}

	// ---- item 4: Department Lead narrowing ----------------------------------------------------

	[Fact]
	public async Task SEC_M2_department_lead_on_a_two_department_document_sees_and_reaches_only_their_department()
	{
		var id = await CreateIdAsync(ToDepartments(Department19, Department7));
		await AcknowledgeAsync(Agent10, id);
		await AcknowledgeAsync(Agent20, id);

		// Summary rows and figures: department 19 only (the Admin sees both departments).
		var mine = await SummaryAsync(Dl19, id);
		var all = await SummaryAsync(AdminId, id);
		Assert.DoesNotContain(mine.Employees, e => e.EmployeeId == Agent20);
		Assert.Contains(mine.Employees, e => e.EmployeeId == Agent10);
		Assert.Contains(all.Employees, e => e.EmployeeId == Agent20);
		Assert.Equal(5, mine.Required);
		Assert.Equal((1, 4, 20), (mine.Acknowledged, mine.Pending, mine.Progress));
		Assert.Equal(11, all.Required);
		Assert.False(mine.CanDelete);
		Assert.All(mine.Signers, s => Assert.False(s.CanSign));
		Assert.True(all.CanDelete);
		Assert.All(all.Signers, s => Assert.True(s.CanSign));

		// The table row carries the same narrowed figures and no delete.
		var row = (await TableAsync(Dl19)).Data.Single();
		Assert.Equal((5, 1, false), (row.Required, row.Acknowledged, row.CanDelete));
		Assert.Equal(11, (await TableAsync(AdminId)).Data.Single().Required);

		// The other department's copy and copy signature: 404 as a missing employee.
		var copy = await Assert.ThrowsAsync<NotFoundException>(() => Files(Dl19, s => s.DownloadAsync(id, Agent20)));
		Assert.Equal(RecordRef.Employee(Agent20).NotFound().Message, copy.Message);
		await Assert.ThrowsAsync<NotFoundException>(() => SignCopyAsync(Dl19, id, Agent20));
		Assert.NotNull(await Files(Dl19, s => s.DownloadAsync(id, Agent10)));
		await SignCopyAsync(Dl19, id, Agent10);

		// Document-level actions: 409 while the document covers another department.
		var delete = await Assert.ThrowsAsync<ConflictException>(() => As(Dl19, s => s.DeleteAsync(id)));
		Assert.Equal(PolicyMessages.CoversOtherDepartments, delete.Message);
		var sign = await Assert.ThrowsAsync<ConflictException>(() => SignAsync(Dl19, id));
		Assert.Equal(PolicyMessages.CoversOtherDepartments, sign.Message);
		Assert.Equal(0, Pol.Count("ManagementSignatures"));
		Assert.Equal("0", Pol.Column("Documents", "IsDeleted", $"DocumentId = {id}"));

		// The Admin is unchanged.
		Assert.NotNull(await Files(AdminId, s => s.DownloadAsync(id, Agent20)));
		await SignCopyAsync(AdminId, id, Agent20);
		await SignAsync(AdminId, id);
		await As(AdminId, s => s.DeleteAsync(id));
	}

	[Fact]
	public async Task ISS_006_add_employees_never_tells_a_department_lead_about_another_departments_employee()
	{
		// A two-department document: Agent20 (department 7) acknowledged it, TlB (department 7) is assigned but pending.
		var id = await CreateIdAsync(ToDepartments(Department19, Department7));
		await AcknowledgeAsync(Agent20, id);

		// Dl19 learns only "outside your department", never whether the other department's employee acknowledged
		// or is already assigned (ISS-006: the department check runs first for a caller without All reach).
		var mine = (await As(Dl19, s => s.AddEmployeesAsync(id,
			new AddPolicyEmployeesRequest { EmployeeIds = [Agent20, TlB] }))).Data!;
		Assert.Empty(mine.Added);
		Assert.Equal(
			[
				new PolicySkippedEmployeeDto(Agent20, PolicySkipReasons.OutsideDepartment),
				new PolicySkippedEmployeeDto(TlB, PolicySkipReasons.OutsideDepartment)
			],
			mine.Skipped);

		// The Admin reaches every department, so the real reasons stay.
		var all = (await As(AdminId, s => s.AddEmployeesAsync(id,
			new AddPolicyEmployeesRequest { EmployeeIds = [Agent20, TlB] }))).Data!;
		Assert.Equal(
			[
				new PolicySkippedEmployeeDto(Agent20, PolicySkipReasons.AlreadyAcknowledged),
				new PolicySkippedEmployeeDto(TlB, PolicySkipReasons.AlreadyAssigned)
			],
			all.Skipped);
	}

	[Fact]
	public async Task SEC_M2_department_lead_on_an_own_department_document_is_unchanged()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);

		var summary = await SummaryAsync(Dl19, id);
		Assert.Equal(5, summary.Required);
		Assert.True(summary.CanDelete);
		Assert.All(summary.Signers, s => Assert.True(s.CanSign));
		Assert.True((await TableAsync(Dl19)).Data.Single().CanDelete);

		await SignAsync(Dl19, id);
		await SignCopyAsync(Dl19, id, Agent10);
		Assert.NotNull(await Files(Dl19, s => s.DownloadAsync(id, Agent10)));
		await As(Dl19, s => s.DeleteAsync(id));
		Assert.Equal("1", Pol.Column("Documents", "IsDeleted", $"DocumentId = {id}"));
	}

	[Fact]
	public async Task SEC_M2_department_lead_badges_name_only_employees_in_reach()
	{
		await CreateIdAsync(ToEmployees(Agent10, Agent20));

		Assert.Equal(["First10 Last10"], (await TableAsync(Dl19)).Data.Single().Targets);
		Assert.Equal(2, (await TableAsync(AdminId)).Data.Single().Targets.Count);
	}

	// ---- item 7: a deleted document is 404 everywhere (3a M5) ----------------------------------

	[Fact]
	public async Task BR_POL_001_deleted_document_is_404_on_download_sign_copy_sign_and_add_employees()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);
		await As(AdminId, s => s.DeleteAsync(id));

		await Assert.ThrowsAsync<NotFoundException>(() => Files(AdminId, s => s.DownloadAsync(id, Agent10)));
		await Assert.ThrowsAsync<NotFoundException>(() => Files(Agent10, s => s.DownloadAsync(id, null)));
		await Assert.ThrowsAsync<NotFoundException>(() => SignAsync(AdminId, id));
		await Assert.ThrowsAsync<NotFoundException>(() => SignCopyAsync(AdminId, id, Agent10));
		await Assert.ThrowsAsync<NotFoundException>(() =>
			As(AdminId, s => s.AddEmployeesAsync(id, new AddPolicyEmployeesRequest { EmployeeIds = [Agent20] })));
		Assert.Equal(0, Pol.Count("ManagementSignatures") + Pol.Count("EmployeeAdminSignatures"));
		Assert.Equal(1, Pol.Count("DocumentPermissions", $"DocumentId = {id}"));
	}

	// ---- item 9: an HRIS employee without a login user id (3a M7) ------------------------------

	[Fact]
	public async Task BR_POL_006_an_employee_session_without_a_user_id_gets_an_accurate_message()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await using var request = Pol.Request(AdminId, withoutUserId: true);
		var service = request.ServiceProvider.GetRequiredService<IPolicySignatureService>();

		var refused = await Assert.ThrowsAsync<ConflictException>(() =>
			service.SignAsync(id, new SignPolicyRequest { ManagementRoleId = ManagementRole, Signature = Png }));

		Assert.Equal(PolicyMessages.NoUserAccountSigner, refused.Message);
		Assert.NotEqual(PolicyMessages.NotAnEmployeeSigner, refused.Message);
	}

	// ---- item 10: only the assignment key's race is the Add Employees text (final review minor 6) --

	[Fact]
	public async Task BR_POL_004_add_employees_maps_only_its_own_unique_key_race()
	{
		var id = await CreateIdAsync(ToEmployees(Agent10));
		var add = new AddPolicyEmployeesRequest { EmployeeIds = [Agent11] };

		Pol.Db.BeforeNextSave = () => throw new UniqueConstraintException(PolicyService.PermissionUnique, new InvalidOperationException("race"));
		var own = await Assert.ThrowsAsync<ConflictException>(() => As(AdminId, s => s.AddEmployeesAsync(id, add)));
		Assert.Equal(PolicyMessages.EmployeesAddedConcurrently, own.Message);

		Pol.Db.BeforeNextSave = () => throw new UniqueConstraintException("UX_Something_Else", new InvalidOperationException("race"));
		var other = await Assert.ThrowsAsync<UniqueConstraintException>(() => As(AdminId, s => s.AddEmployeesAsync(id, add)));
		Assert.Equal(UniqueConstraintException.DefaultMessage, other.Message);
	}
}
