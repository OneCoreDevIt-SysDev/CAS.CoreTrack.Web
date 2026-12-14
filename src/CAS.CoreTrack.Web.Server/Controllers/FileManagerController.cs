using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.FileManager;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Extensions;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace CAS.CoreTrack.Web.Server.Controllers;

/// <summary>
/// File Manager (Plan 06), Admin only. Each action carries its <c>filemanager.*</c> permission (403 when missing); every
/// service method then refuses a caller whose effective access types lack ADMIN with 409 (BR-FMG-001, ruling R13).
/// Missing or trashed items are 404; a rule broken on a visible item is 409.
/// </summary>
[Route("api/file-manager")]
public class FileManagerController(
	IFileManagerService service,
	IFileManagerTrashService trash,
	IFileManagerFileService files) : ApiControllerBase
{
	/// <summary>
	/// BR-FMG-002: up to <see cref="FileManagerRules.MaxFilesPerUpload"/> (5) files of at most 10 MB each (the
	/// FileManager purpose default, 10,485,760 bytes; an fmg.AllowedFileTypes row can only lower it) = 52,428,800 bytes,
	/// plus the FolderId field and the multipart framing. 53,000,000 is ABOVE IIS's default maxAllowedContentLength
	/// (30,000,000): the server's limit must be raised, as Coaching already requires (70,000,000, which covers this).
	/// </summary>
	public const long UploadRequestLimit = 53_000_000;

	/// <summary>A name (255 characters) or a folder id in JSON.</summary>
	public const long SmallRequestLimit = 16_000;

	[HttpGet("folders/tree")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<FileManagerFolderNodeDto>>>> GetTree(CancellationToken ct) =>
		Ok(await service.GetTreeAsync(ct));

	[HttpGet("folders/root")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<ActionResult<ApiResponse<FileManagerFolderContentsDto>>> GetRoot(CancellationToken ct) =>
		Ok(await service.GetFolderAsync(null, ct));

	[HttpGet("folders/{id:int}")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<ActionResult<ApiResponse<FileManagerFolderContentsDto>>> GetFolder(int id, CancellationToken ct) =>
		Ok(await service.GetFolderAsync(id, ct));

	/// <summary>Ruling R14: the types the upload dialog may offer.</summary>
	[HttpGet("allowed-types")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<FileManagerAllowedTypeDto>>>> GetAllowedTypes(CancellationToken ct) =>
		Ok(await service.GetAllowedTypesAsync(ct));

	[HttpPost("folders")]
	[RequestSizeLimit(SmallRequestLimit)]
	[HasPermission(FileManagerPermissions.Create)]
	public async Task<ActionResult<ApiResponse<FileManagerFolderItemDto>>> CreateFolder(
		[FromBody] CreateFileManagerFolderRequest request, CancellationToken ct) =>
		Ok(await service.CreateFolderAsync(request, ct));

	[HttpPut("folders/{id:int}/rename")]
	[RequestSizeLimit(SmallRequestLimit)]
	[HasPermission(FileManagerPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> RenameFolder(
		int id, [FromBody] RenameFileManagerItemRequest request, CancellationToken ct) =>
		Ok(await service.RenameFolderAsync(id, request, ct));

	[HttpPut("folders/{id:int}/move")]
	[RequestSizeLimit(SmallRequestLimit)]
	[HasPermission(FileManagerPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> MoveFolder(
		int id, [FromBody] MoveFileManagerItemRequest request, CancellationToken ct) =>
		Ok(await service.MoveFolderAsync(id, request, ct));

	/// <summary>BR-FMG-003: to the Trash, with everything below it.</summary>
	[HttpDelete("folders/{id:int}")]
	[HasPermission(FileManagerPermissions.Delete)]
	public async Task<ActionResult<ApiResponse>> DeleteFolder(int id, CancellationToken ct) =>
		Ok(await service.DeleteFolderAsync(id, ct));

	/// <summary>multipart/form-data: <c>FolderId</c> (omitted = the top level) and the files in <c>files</c>.</summary>
	[HttpPost("files")]
	[RequestSizeLimit(UploadRequestLimit)]
	[RequestFormLimits(MultipartBodyLengthLimit = UploadRequestLimit)]
	[HasPermission(FileManagerPermissions.Create)]
	public async Task<ActionResult<ApiResponse<List<FileManagerFileItemDto>>>> Upload(
		[FromForm] UploadFileManagerFilesRequest request, [FromForm] List<IFormFile>? files, CancellationToken ct) =>
		Ok(await service.UploadAsync(request, files.AsUploads(), ct));

	[HttpPut("files/{id:int}/rename")]
	[RequestSizeLimit(SmallRequestLimit)]
	[HasPermission(FileManagerPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> RenameFile(
		int id, [FromBody] RenameFileManagerItemRequest request, CancellationToken ct) =>
		Ok(await service.RenameFileAsync(id, request, ct));

	[HttpPut("files/{id:int}/move")]
	[RequestSizeLimit(SmallRequestLimit)]
	[HasPermission(FileManagerPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> MoveFile(
		int id, [FromBody] MoveFileManagerItemRequest request, CancellationToken ct) =>
		Ok(await service.MoveFileAsync(id, request, ct));

	/// <summary>BR-FMG-003: to the Trash; the disk file stays.</summary>
	[HttpDelete("files/{id:int}")]
	[HasPermission(FileManagerPermissions.Delete)]
	public async Task<ActionResult<ApiResponse>> DeleteFile(int id, CancellationToken ct) =>
		Ok(await service.DeleteFileAsync(id, ct));

	/// <summary>
	/// BR-FMG-004 / ruling R15: inline only for an allowed type (CSP sandbox), otherwise an attachment; nosniff always.
	/// </summary>
	[HttpGet("files/{id:int}/view")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<IActionResult> ViewFile(int id, CancellationToken ct)
	{
		var file = await files.ViewAsync(id, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		if (!file.Inline)
			return File(file.Content, file.ContentType, file.FileName); // fileDownloadName = attachment

		Response.Headers.ContentSecurityPolicy = "sandbox";
		var disposition = new ContentDispositionHeaderValue("inline");
		disposition.SetHttpFileName(file.FileName);
		Response.Headers.ContentDisposition = disposition.ToString();
		return File(file.Content, file.ContentType);
	}

	/// <summary>BR-FMG-004: always an attachment under the cleaned original name.</summary>
	[HttpGet("files/{id:int}/download")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<IActionResult> Download(int id, CancellationToken ct)
	{
		var file = await files.DownloadAsync(id, ct);
		Response.Headers.XContentTypeOptions = "nosniff";
		return File(file.Content, file.ContentType, file.FileName);
	}

	[HttpGet("trash")]
	[NoStore]
	[HasPermission(FileManagerPermissions.View)]
	public async Task<ActionResult<ApiResponse<List<FileManagerTrashItemDto>>>> GetTrash(CancellationToken ct) =>
		Ok(await trash.GetTrashAsync(ct));

	[HttpPost("trash/folders/{id:int}/restore")]
	[HasPermission(FileManagerPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> RestoreFolder(int id, CancellationToken ct) =>
		Ok(await trash.RestoreFolderAsync(id, ct));

	[HttpPost("trash/files/{id:int}/restore")]
	[HasPermission(FileManagerPermissions.Edit)]
	public async Task<ActionResult<ApiResponse>> RestoreFile(int id, CancellationToken ct) =>
		Ok(await trash.RestoreFileAsync(id, ct));

	/// <summary>BR-FMG-003: removes the disk file of a trashed file; the row stays.</summary>
	[HttpDelete("trash/files/{id:int}")]
	[HasPermission(FileManagerPermissions.Delete)]
	public async Task<ActionResult<ApiResponse>> PurgeFile(int id, CancellationToken ct) =>
		Ok(await trash.PurgeFileAsync(id, ct));

	/// <summary>
	/// BR-FMG-003: removes the disk files of every trashed, unpurged file anywhere below the trashed folder, whatever its
	/// delete stamp (final review I1), and marks the folder and its sub-folders purged; the rows stay.
	/// </summary>
	[HttpDelete("trash/folders/{id:int}")]
	[HasPermission(FileManagerPermissions.Delete)]
	public async Task<ActionResult<ApiResponse>> PurgeFolder(int id, CancellationToken ct) =>
		Ok(await trash.PurgeFolderAsync(id, ct));
}
