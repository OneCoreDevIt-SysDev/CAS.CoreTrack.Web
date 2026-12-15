namespace CAS.CoreTrack.Application.Common.Files;

/// <summary>
/// The fixed per-purpose table: allowed extensions, default size limit and disk folder. Limits are
/// code defaults, overridable per purpose with configuration <c>Files:Purposes:&lt;Purpose&gt;:MaxBytes</c>.
/// </summary>
public static class FilePurposes
{
	public const long DocumentMaxBytes = 10L * 1024 * 1024;
	public const long ImageMaxBytes = 5L * 1024 * 1024;
	public const long ImportMaxBytes = 20L * 1024 * 1024;

	/// <summary>Allowed extensions; empty for <see cref="FilePurpose.FileManager"/> (see <see cref="IFileTypePolicySource"/>).</summary>
	public static IReadOnlySet<string> Extensions(FilePurpose purpose) => purpose switch
	{
		FilePurpose.CoachingAttachment => new HashSet<string> { "pdf" },
		// Plan 06 R7 / BR-POL-003: .docx only; a binary .doc cannot be stamped.
		FilePurpose.PolicyDocument => new HashSet<string> { "docx" },
		FilePurpose.FileManager => new HashSet<string>(),
		// Plan 08 ruling R5: the SFR3 import reads .xlsx only, so the purpose (and its deferred file storage) takes nothing else.
		FilePurpose.Sfr3Import => new HashSet<string> { "xlsx" },
		// No svg: an uploaded svg served back is stored XSS.
		FilePurpose.AnnouncementAsset => new HashSet<string> { "png", "jpg", "jpeg", "gif", "webp" },
		_ => throw new ArgumentOutOfRangeException(nameof(purpose))
	};

	public static long DefaultMaxBytes(FilePurpose purpose) => purpose switch
	{
		FilePurpose.CoachingAttachment or FilePurpose.PolicyDocument or FilePurpose.FileManager => DocumentMaxBytes,
		FilePurpose.Sfr3Import => ImportMaxBytes,
		FilePurpose.AnnouncementAsset => ImageMaxBytes,
		_ => throw new ArgumentOutOfRangeException(nameof(purpose))
	};

	/// <summary>The disk folder, from this fixed map and never from input.</summary>
	public static string Folder(FilePurpose purpose) => purpose switch
	{
		FilePurpose.CoachingAttachment => "coaching-attachments",
		FilePurpose.PolicyDocument => "policy-documents",
		FilePurpose.FileManager => "file-manager",
		FilePurpose.Sfr3Import => "sfr3-imports",
		FilePurpose.AnnouncementAsset => "announcement-assets",
		_ => throw new ArgumentOutOfRangeException(nameof(purpose))
	};
}
