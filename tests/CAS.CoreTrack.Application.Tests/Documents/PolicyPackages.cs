using System.IO.Compression;
using System.Text;

namespace CAS.CoreTrack.Application.Tests.Documents;

/// <summary>
/// Hand-built .docx packages (raw ZIP entries, no SDK) for the package inspector and the Policies harness: a minimal valid
/// Word document and the hostile shapes of the security audit (H1 nesting, H2 zip bomb, M1 external / embedded parts,
/// L1 broken or non-Word ZIPs). Bytes only: nothing here is ever stamped.
/// </summary>
public static class PolicyPackages
{
	public const string MainType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
	public const string MacroMainType = "application/vnd.ms-word.document.macroEnabled.main+xml";
	public const string RelationshipNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

	private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
		+ "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" "
		+ "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><w:body>";
	private const string Tail = "</w:body></w:document>";

	/// <summary>One paragraph holding <c>{EmployeeSignature}</c>.</summary>
	public static readonly string Body = "<w:p><w:r><w:t>{EmployeeSignature}</w:t></w:r></w:p>";

	/// <summary>A minimal Word document (content types, package relationship, main part, its relationships).</summary>
	public static byte[] Minimal(string? mainType = null, string? documentRelationships = null, string? body = null,
		IReadOnlyDictionary<string, byte[]>? extra = null, string? extraContentTypes = null, string? packageRelationships = null) =>
		Zip(new Dictionary<string, byte[]>
		{
			["[Content_Types].xml"] = Utf8(
				"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
				+ "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
				+ "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
				+ $"<Override PartName=\"/word/document.xml\" ContentType=\"{mainType ?? MainType}\"/>"
				+ (extraContentTypes ?? string.Empty) + "</Types>"),
			["_rels/.rels"] = Utf8(
				"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
				+ $"<Relationship Id=\"rId1\" Type=\"{RelationshipNs}officeDocument\" Target=\"word/document.xml\"/>"
				+ (packageRelationships ?? string.Empty) + "</Relationships>"),
			["word/document.xml"] = Utf8(Head + (body ?? Body) + Tail),
			["word/_rels/document.xml.rels"] = Utf8(
				"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
				+ (documentRelationships ?? string.Empty) + "</Relationships>"),
		}.Concat(extra ?? new Dictionary<string, byte[]>()).ToDictionary());

	/// <summary>Security audit H1: <paramref name="depth"/> nested content controls (about 1 KB at 1,000 levels).</summary>
	public static byte[] Nested(int depth)
	{
		var body = new StringBuilder(Body);
		for (var i = 0; i < depth; i++) body.Append("<w:sdt><w:sdtContent>");
		body.Append("<w:p><w:r><w:t>x</w:t></w:r></w:p>");
		for (var i = 0; i < depth; i++) body.Append("</w:sdtContent></w:sdt>");
		return Minimal(body: body.ToString());
	}

	/// <summary>Security audit H2: a main part of <paramref name="megabytes"/> MB of text that compresses to almost nothing.</summary>
	public static byte[] Bomb(int megabytes)
	{
		var stream = new MemoryStream();
		using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach (var (name, bytes) in ReadEntries(Minimal()).Where(e => e.Key != "word/document.xml"))
				Write(zip, name, bytes);
			using var part = zip.CreateEntry("word/document.xml", CompressionLevel.SmallestSize).Open();
			part.Write(Utf8(Head + "<w:p><w:r><w:t>"));
			var chunk = Encoding.ASCII.GetBytes(new string('A', 1024 * 1024));
			for (var i = 0; i < megabytes; i++) part.Write(chunk);
			part.Write(Utf8("</w:t></w:r></w:p>" + Tail));
		}

		return stream.ToArray();
	}

	public static byte[] Zip(IReadOnlyDictionary<string, byte[]> entries)
	{
		var stream = new MemoryStream();
		using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
			foreach (var (name, bytes) in entries)
				Write(zip, name, bytes);
		return stream.ToArray();
	}

	/// <summary>CT-06 R2: <paramref name="package"/> with one more entry, whatever names it already holds (ZIP allows it).</summary>
	public static byte[] Append(byte[] package, string name, byte[] bytes)
	{
		var stream = new MemoryStream();
		stream.Write(package);
		using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
			Write(zip, name, bytes);
		return stream.ToArray();
	}

	/// <summary>
	/// CT-06 R3: <paramref name="package"/> with the End Of Central Directory's two entry counts patched to
	/// <paramref name="entries"/> (the central directory itself is unchanged, so the counts lie).
	/// </summary>
	public static byte[] WithEntryCount(byte[] package, ushort entries)
	{
		var copy = (byte[])package.Clone();
		var eocd = EndOfCentralDirectory(copy);
		BitConverter.TryWriteBytes(copy.AsSpan(eocd + 8, 2), entries);
		BitConverter.TryWriteBytes(copy.AsSpan(eocd + 10, 2), entries);
		return copy;
	}

	/// <summary>
	/// CT-06 R3: <paramref name="package"/> rewritten as a zip64 archive declaring <paramref name="entries"/>: a zip64 End
	/// Of Central Directory record and locator go in front of the classic record, whose counts become 0xFFFF.
	/// </summary>
	public static byte[] WithZip64EntryCount(byte[] package, ulong entries)
	{
		var eocd = EndOfCentralDirectory(package);
		var classic = package.AsSpan(eocd).ToArray();
		var centralDirectorySize = BitConverter.ToUInt32(classic, 12);
		var centralDirectoryOffset = BitConverter.ToUInt32(classic, 16);

		var output = new MemoryStream();
		using (var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true))
		{
			writer.Write(package, 0, eocd);
			// Zip64 End Of Central Directory record (56 bytes).
			writer.Write(0x06064b50u);
			writer.Write(44UL); // size of the rest of the record
			writer.Write((ushort)45);
			writer.Write((ushort)45);
			writer.Write(0u);
			writer.Write(0u);
			writer.Write(entries); // entries on this disk
			writer.Write(entries); // total entries
			writer.Write((ulong)centralDirectorySize);
			writer.Write((ulong)centralDirectoryOffset);
			// Zip64 End Of Central Directory locator (20 bytes).
			writer.Write(0x07064b50u);
			writer.Write(0u);
			writer.Write((ulong)eocd);
			writer.Write(1u);
			// The classic record, its counts saying "see zip64".
			BitConverter.TryWriteBytes(classic.AsSpan(8, 2), (ushort)0xFFFF);
			BitConverter.TryWriteBytes(classic.AsSpan(10, 2), (ushort)0xFFFF);
			writer.Write(classic);
		}

		return output.ToArray();
	}

	private static int EndOfCentralDirectory(byte[] package)
	{
		for (var i = package.Length - 22; i >= 0; i--)
			if (BitConverter.ToUInt32(package, i) == 0x06054b50) return i;
		throw new InvalidOperationException("no End Of Central Directory record");
	}

	public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

	/// <summary>ISS-012: every XML entry of <paramref name="package"/> as one string (for "is this text anywhere" checks).</summary>
	public static string TextOf(byte[] package) =>
		string.Concat(ReadEntries(package).Where(e => e.Key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
			|| e.Key.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)).Select(e => Encoding.UTF8.GetString(e.Value)));

	public static string Relationship(string type, string target, bool external = false) =>
		$"<Relationship Id=\"rX{type}\" Type=\"{RelationshipNs}{type}\" Target=\"{target}\""
		+ (external ? " TargetMode=\"External\"" : string.Empty) + "/>";

	private static void Write(ZipArchive zip, string name, byte[] bytes)
	{
		using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
		entry.Write(bytes);
	}

	private static Dictionary<string, byte[]> ReadEntries(byte[] package)
	{
		using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
		return zip.Entries.ToDictionary(e => e.FullName, e =>
		{
			using var content = e.Open();
			using var copy = new MemoryStream();
			content.CopyTo(copy);
			return copy.ToArray();
		});
	}
}
