using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Extensions;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// Policies (Plan 06), in the shape of PipsController. Document access is applied in the services (ruling R1,
/// BR-POL-001): a document neither managed nor assigned is 404, a rule broken on a visible document 409, a missing
/// permission 403 (HR_PERSONNEL holds no policy permission, decision #2 = D2).
/// </summary>
[Route("api/policies")]
public class PoliciesController(
	IPolicyService service,
	IPolicySignatureService signatures,
	IPolicyDocumentService documents,
	IRosterPickerService pickers) : ApiControllerBase
{
	/// <summary>
	/// BR-POL-003: one .docx of at most 10 MB (10,485,760 bytes, the PolicyDocument purpose default) plus the form
	/// fields (a 550-character name and the id lists) and the multipart framing. 11,000,000 bytes, below IIS's default
	/// maxAllowedContentLength (30,000,000), so the server needs no change for this route.
	/// </summary>
	public const long CreateRequestLimit = 11_000_000;

	/// <summary>A signature image (500,000 characters at most, SignatureImage.MaxLength) and an id: as PIP's acknowledge.</summary>
	public const long SignatureRequestLimit = 1_000_000;

	/// <summary>At most 500 employee ids (PolicyRules.MaxEmployeesPerAdd).</summary>
	public const long AddEmployeesRequestLimit = 100_000;

	[HttpPost("table")]
	[ReadDuringPreview] // a read sent as POST: allowed during an Admin role preview
	[NoStore] // personal data, never cached
	[HasPermission(PolicyPermissions.View)]
	public async Task<ActionResult<ApiResponse<DataTableResponse<PolicyListItemDto>>>> GetTable(
		[FromBody] PolicyTableRequest request, CancellationToken ct) =>
		Ok(await service.GetTableAsync(request, ct));

	/// <summary>Ruling R10: signers and each employee's status; <c>status</c> = all (default) | acknowledged | pending.</summary>
	[HttpGet("{id:int}/summary")]
	[NoStore]
	[HasPermission(PolicyPermissions.View)]
	public async Task<ActionResult<ApiResponse<PolicySummaryDto>>> GetSummary(
		int id, [FromQuery] PolicySummaryRequest request, CancellationToken ct) =>
		Ok(await service.GetSummaryAsync(id, request, ct));

	/// <summary>My Records: live documents assigned to me with my status.</summary>
	[HttpGet("mine")]
	[NoStore]
	[HasPermission(PolicyPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse<List<PolicyMineItemDto>>>> GetMine(CancellationToken ct) =>
		Ok(await service.GetMineAsync(ct));

	/// <summary>The employee page header (acknowledge and sign).</summary>
	[HttpGet("{id:int}")]
	[NoStore]
	[HasPermission(PolicyPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse<PolicyDocumentHeaderDto>>> GetById(int id, CancellationToken ct) =>
		Ok(await service.GetByIdAsync(id, ct));

	/// <summary>BR-POL-006: the active signer roles for the upload picker.</summary>
	[HttpGet("management-roles")]
	[HasPermission(PolicyPermissions.Create)]
	public async Task<ActionResult<ApiResponse<List<PolicyManagementRoleDto>>>> GetManagementRoles(CancellationToken ct) =>
		Ok(await service.GetManagementRolesAsync(ct));

	/// <summary>
	/// multipart/form-data: <c>DocumentName</c>, exactly one of <c>DepartmentIds</c> / <c>BusinessUnitIds</c> /
	/// <c>EmployeeIds</c>, optional <c>ManagementRoleIds</c>, and the .docx in <c>file</c>.
	/// </summary>
	[HttpPost]
	[RequestSizeLimit(CreateRequestLimit)]
	[RequestFormLimits(MultipartBodyLengthLimit = CreateRequestLimit)]
	[HasPermission(PolicyPermissions.Create)]
	public async Task<ActionResult<ApiResponse<PolicyListItemDto>>> Create(
		[FromForm] CreatePolicyRequest request, IFormFile? file, CancellationToken ct) =>
		Ok(await service.CreateAsync(request, file.AsUpload(), ct));

	/// <summary>Ruling R9: add employees later; answers <c>added</c> and <c>skipped</c> with reasons.</summary>
	[HttpPost("{id:int}/employees")]
	[RequestSizeLimit(AddEmployeesRequestLimit)]
	[HasPermission(PolicyPermissions.Edit)]
	public async Task<ActionResult<ApiResponse<AddPolicyEmployeesResultDto>>> AddEmployees(
		int id, [FromBody] AddPolicyEmployeesRequest request, CancellationToken ct) =>
		Ok(await service.AddEmployeesAsync(id, request, ct));

	/// <summary>Ruling R6: Sign / Re-sign as one of the document's required roles.</summary>
	[HttpPost("{id:int}/management-signatures")]
	[RequestSizeLimit(SignatureRequestLimit)]
	[HasPermission(PolicyPermissions.Sign)]
	public async Task<ActionResult<ApiResponse>> SignManagement(
		int id, [FromBody] SignPolicyRequest request, CancellationToken ct) =>
		Ok(await signatures.SignAsync(id, request, ct));

	/// <summary>Ruling R6: Sign Copy / Re-sign Copy of an acknowledged employee's copy.</summary>
	[HttpPost("{id:int}/employees/{employeeId:int}/copy-signature")]
	[RequestSizeLimit(SignatureRequestLimit)]
	[HasPermission(PolicyPermissions.Sign)]
	public async Task<ActionResult<ApiResponse>> SignCopy(
		int id, int employeeId, [FromBody] SignPolicyCopyRequest request, CancellationToken ct) =>
		Ok(await signatures.SignCopyAsync(id, employeeId, request, ct));

	/// <summary>BR-POL-005: acknowledge and sign (once).</summary>
	[HttpPost("{id:int}/acknowledge")]
	[RequestSizeLimit(SignatureRequestLimit)]
	[HasPermission(PolicyPermissions.Acknowledge)]
	public async Task<ActionResult<ApiResponse>> Acknowledge(
		int id, [FromBody] AcknowledgePolicyRequest request, CancellationToken ct) =>
		Ok(await signatures.AcknowledgeAsync(id, request, ct));

	[HttpDelete("{id:int}")]
	[HasPermission(PolicyPermissions.Delete)]
	public async Task<ActionResult<ApiResponse>> Delete(int id, CancellationToken ct) =>
		Ok(await service.DeleteAsync(id, ct));

	/// <summary>
	/// Ruling R7: the stamped .docx (the client renders it with docx-preview). Attachment, nosniff, no-store. A manager
	/// (policy.view) or an assignee (policy.acknowledge); the service decides which copy, or 404.
	/// </summary>
	[HttpGet("{id:int}/preview")]
	[NoStore]
	[HasAnyPermission(PolicyPermissions.View, PolicyPermissions.Acknowledge)]
	public async Task<IActionResult> Preview(int id, CancellationToken ct)
	{
		var file = await documents.PreviewAsync(id, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		// fileDownloadName makes it Content-Disposition: attachment (the name cleaned).
		return File(file.Content, PolicyFile.ContentType, file.FileName);
	}

	/// <summary>Ruling R7: an employee's stamped copy; <c>employeeId</c> omitted = my own.</summary>
	[HttpGet("{id:int}/download")]
	[NoStore]
	[HasAnyPermission(PolicyPermissions.View, PolicyPermissions.Acknowledge)]
	public async Task<IActionResult> Download(int id, [FromQuery] int? employeeId, CancellationToken ct)
	{
		var file = await documents.DownloadAsync(id, employeeId, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		return File(file.Content, PolicyFile.ContentType, file.FileName);
	}

	// ISS-010 (ADR 0011 decision 8, BR-ACC-010): the publish pickers come from the Team Roster, as the record modules',
	// scoped by ScopePolicies.Policy (no senior-staff overlay; never the caller), under policy.create. A Department
	// Lead's lists are the roster teams holding someone from their department (ruling R2). Business Unit ids are
	// app.RosterTeams ids, the ids Create's BusinessUnitIds takes.

	[HttpGet("dropdowns/departments")]
	[HasPermission(PolicyPermissions.Create)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetDepartments(CancellationToken ct) =>
		Ok(await pickers.GetDepartmentsAsync(ScopePolicies.Policy, ct));

	[HttpGet("dropdowns/business-units")]
	[HasPermission(PolicyPermissions.Create)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetBusinessUnits(
		[FromQuery] int departmentId, CancellationToken ct) =>
		Ok(await pickers.GetBusinessUnitsAsync(ScopePolicies.Policy, departmentId, ct));

	[HttpGet("dropdowns/employees")]
	[HasPermission(PolicyPermissions.Create)]
	public async Task<ActionResult<ApiResponse<List<DropDownDto>>>> GetEmployees(
		[FromQuery] int departmentId, [FromQuery, BindRequired] int businessUnitId, CancellationToken ct) =>
		Ok(await pickers.GetEmployeesAsync(ScopePolicies.Policy, departmentId, businessUnitId, ct));
}
