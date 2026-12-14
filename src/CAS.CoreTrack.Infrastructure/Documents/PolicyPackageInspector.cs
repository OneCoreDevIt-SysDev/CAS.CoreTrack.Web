using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml;
using CAS.CoreTrack.Application.Features.Policies;

namespace CAS.CoreTrack.Infrastructure.Documents;

/// <summary>
/// <see cref="IPolicyDocumentInspector"/> (Plan 06 final fix wave; security audit H1, H2, M1, L1; final review I2; CT-06
/// final re-review R1, R2, R3). The package is read with <see cref="ZipArchive"/> and every XML part with a streaming
/// <see cref="XmlReader"/>, never with the OpenXML SDK (whose element tree is built recursively: a ~1 KB file of deeply
/// nested content controls overflows the stack and kills the process, which no catch can stop). It refuses:
/// <list type="bullet">
/// <item>a package over <see cref="MaxTotalBytes"/> as stored, or one that is not a readable ZIP (including one with no
/// End Of Central Directory record in its last 65,557 bytes);</item>
/// <item>more than <see cref="MaxEntries"/> entries: read from the End Of Central Directory record (zip64 too) and by
/// walking the central directory's headers in the raw bytes BEFORE <see cref="ZipArchive"/> builds an entry per header
/// (R3), then checked again on the opened archive;</item>
/// <item>two entries with the same part name, compared ignoring case with <c>\</c> read as <c>/</c> (invalid per OPC; a
/// second <c>[Content_Types].xml</c> made the stamper return an unstamped copy) (R2);</item>
/// <item>more than <see cref="MaxEntryBytes"/> REAL decompressed bytes in one entry or <see cref="MaxTotalBytes"/> in
/// all (counted while reading; the sizes the ZIP declares are never trusted);</item>
/// <item>XML that is not well formed, has a DTD, or nests deeper than <see cref="MaxDepth"/>;</item>
/// <item>no <c>[Content_Types].xml</c>, or no main document part whose content type is exactly
/// <see cref="MainDocumentContentType"/> (a macro-enabled document or a template under a .docx name is refused);</item>
/// <item>an external relationship other than a hyperlink (remote template, linked picture or frame: an NTLM leak when
/// Word opens the copy), and any relationship of the refused types (altChunk, VBA project, OLE object, ActiveX control,
/// attached template), or a part whose content type is one of those;</item>
/// <item>an internal relationship whose target is not an entry of the package, resolved per OPC (against the folder of
/// the part the <c>.rels</c> belongs to, a leading <c>/</c> from the package root, <c>.</c> and <c>..</c> removed,
/// percent-decoded, fragment dropped, compared ignoring case): the SDK throws InvalidOperationException on one, which
/// was a 500 at preview instead of the 409 (R1).</item>
/// </list>
/// Field codes are text inside the document and are not inspected here: every stamped copy and preview passes them
/// through <see cref="PolicyFieldSanitizer"/> (ISS-012, an allowlist that fails closed).
/// </summary>
public sealed class PolicyPackageInspector : IPolicyDocumentInspector
{
	public const int MaxEntries = 1_000;
	public const long MaxTotalBytes = 50L * 1024 * 1024;
	public const long MaxEntryBytes = 25L * 1024 * 1024;
	public const int MaxDepth = 128;

	public const string MainDocumentContentType =
		"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";

	private const string ContentTypesEntry = "[Content_Types].xml";
	private const string PackageRelationshipsEntry = "_rels/.rels";
	private const string RelationshipsFolder = "_rels";

	private const string NotAZip = "not a readable ZIP package";
	private const string TooManyEntries = "too many entries";

	// ZIP record signatures and sizes (PKWARE APPNOTE 4.3.12, 4.3.14, 4.3.15, 4.3.16).
	private const uint CentralHeaderSignature = 0x02014b50;
	private const uint EndOfCentralDirectorySignature = 0x06054b50;
	private const uint Zip64EndOfCentralDirectorySignature = 0x06064b50;
	private const uint Zip64LocatorSignature = 0x07064b50;
	private const int CentralHeaderSize = 46;
	private const int EndOfCentralDirectorySize = 22;
	private const int Zip64EndOfCentralDirectorySize = 56;
	private const int Zip64LocatorSize = 20;

	/// <summary>The last segment of a relationship type URI (transitional and strict namespaces alike).</summary>
	private const string OfficeDocumentType = "officeDocument";
	private const string HyperlinkType = "hyperlink";

	private static readonly HashSet<string> RefusedRelationshipTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"aFChunk", "vbaProject", "oleObject", "control", "attachedTemplate",
		// The parts behind them: the ActiveX binary and the VBA project's data / signature.
		"activeXControlBinary", "wordVbaData", "vbaProjectSignature"
	};

	/// <summary>Content types of the parts behind the refused relationships (a part may be present without one).</summary>
	private static readonly string[] RefusedContentTypeMarks = ["macroEnabled", "vbaProject", "vbaData", "activeX", "oleObject"];

	public async Task<PolicyPackageVerdict> InspectAsync(Stream package, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(package);

		// Bounded copy: ZipArchive needs a seekable stream, and the stored size is the first limit.
		using var buffer = new MemoryStream();
		var chunk = new byte[81920];
		int read;
		while ((read = await package.ReadAsync(chunk, ct)) > 0)
		{
			if (buffer.Length + read > MaxTotalBytes) return PolicyPackageVerdict.Refused("package larger than the size limit");
			buffer.Write(chunk, 0, read);
		}

		buffer.Position = 0;
		try
		{
			// CT-06 R3: the entry count comes from the bytes, before ZipArchive allocates an entry per central header.
			CheckEntryCount(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
			return Inspect(buffer, ct);
		}
		catch (RefusedException refused)
		{
			return PolicyPackageVerdict.Refused(refused.Message);
		}
		catch (InvalidDataException)
		{
			return PolicyPackageVerdict.Refused(NotAZip);
		}
		catch (NotSupportedException)
		{
			return PolicyPackageVerdict.Refused("an unsupported ZIP feature");
		}
		catch (XmlException)
		{
			return PolicyPackageVerdict.Refused("a part is not well-formed XML or has a DTD");
		}
	}

	private static PolicyPackageVerdict Inspect(Stream stream, CancellationToken ct)
	{
		using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
		var entries = zip.Entries;
		// The second line behind CheckEntryCount.
		if (entries.Count > MaxEntries) return PolicyPackageVerdict.Refused(TooManyEntries);

		var budget = new Budget();
		var package = new PackageFacts();

		// CT-06 R2: part names are unique ignoring case (OPC). A second "[content_types].xml" or "Word/Document.xml" is
		// read by one consumer and ignored by another.
		foreach (var entry in entries)
			if (!package.Names.Add(PartName(entry.FullName)))
				return PolicyPackageVerdict.Refused("two entries with the same part name");

		// First the content types, so every other entry is known to be XML (or not) before it is read.
		var contentTypes = entries.FirstOrDefault(e =>
			string.Equals(PartName(e.FullName), ContentTypesEntry, StringComparison.OrdinalIgnoreCase));
		if (contentTypes is null) return PolicyPackageVerdict.Refused("no [Content_Types].xml");
		ReadEntry(contentTypes, ContentTypesEntry, budget, package, isXml: true, ct);

		foreach (var entry in entries)
		{
			if (ReferenceEquals(entry, contentTypes)) continue;
			ct.ThrowIfCancellationRequested();
			var name = PartName(entry.FullName);
			ReadEntry(entry, name, budget, package, IsXml(name, package), ct);
		}

		return Verdict(package);
	}

	private static PolicyPackageVerdict Verdict(PackageFacts package)
	{
		if (package.Overrides.Values.Concat(package.Defaults.Values)
			.Any(type => RefusedContentTypeMarks.Any(mark => type.Contains(mark, StringComparison.OrdinalIgnoreCase))))
			return PolicyPackageVerdict.Refused("a macro, ActiveX or OLE part");

		foreach (var relationship in package.Relationships)
		{
			var type = LastSegment(relationship.Type);
			if (RefusedRelationshipTypes.Contains(type))
				return PolicyPackageVerdict.Refused("a refused relationship type");
			if (IsExternal(relationship))
			{
				if (!string.Equals(type, HyperlinkType, StringComparison.OrdinalIgnoreCase))
					return PolicyPackageVerdict.Refused("an external relationship that is not a hyperlink");
			}
			// CT-06 R1: an internal target must be an entry (the SDK throws InvalidOperationException otherwise: a 500).
			// A hyperlink is a reference the SDK never loads as a part, so an internal one may point anywhere.
			else if (!string.Equals(type, HyperlinkType, StringComparison.OrdinalIgnoreCase)
				&& (ResolveTarget(relationship.Source, relationship.Target) is not { } part || !package.Names.Contains(part)))
			{
				return PolicyPackageVerdict.Refused("a relationship to a part that is not in the package");
			}
		}

		// The main document part: the package's officeDocument relationship, present, with the exact Word content type.
		var main = package.Relationships.FirstOrDefault(r =>
			string.Equals(r.Source, PackageRelationshipsEntry, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(LastSegment(r.Type), OfficeDocumentType, StringComparison.OrdinalIgnoreCase)
			&& !IsExternal(r));
		if (main is null || ResolveTarget(main.Source, main.Target) is not { } entryName || !package.Names.Contains(entryName))
			return PolicyPackageVerdict.Refused("no main document part");
		if (!string.Equals(ContentTypeOf(entryName, package), MainDocumentContentType, StringComparison.Ordinal))
			return PolicyPackageVerdict.Refused("the main part is not a Word document");

		return PolicyPackageVerdict.Accepted;
	}

	/// <summary>
	/// CT-06 R3: refuses more than <see cref="MaxEntries"/> entries from the raw bytes. The End Of Central Directory record
	/// is the last one in the final 65,557 bytes (its 22 bytes plus the longest comment); its total is at offset 10, or the
	/// zip64 record's at offset 32 when a zip64 locator sits right before it. The count can lie, and ZipArchive reads
	/// central headers until the signature stops matching (comparing with the count only afterwards), so the headers are
	/// walked here too, from each declared central directory start, without allocating.
	/// </summary>
	private static void CheckEntryCount(ReadOnlySpan<byte> zip)
	{
		var eocd = -1;
		var lowest = Math.Max(0, zip.Length - EndOfCentralDirectorySize - ushort.MaxValue);
		for (var i = zip.Length - EndOfCentralDirectorySize; i >= lowest; i--)
		{
			if (BinaryPrimitives.ReadUInt32LittleEndian(zip[i..]) != EndOfCentralDirectorySignature) continue;
			eocd = i;
			break;
		}
		if (eocd < 0) throw new RefusedException(NotAZip);

		var classicCount = BinaryPrimitives.ReadUInt16LittleEndian(zip[(eocd + 10)..]);
		var classicStart = BinaryPrimitives.ReadUInt32LittleEndian(zip[(eocd + 16)..]);
		ulong declared = classicCount;
		var starts = new List<ulong>(2);
		if (classicStart != uint.MaxValue) starts.Add(classicStart);

		var locator = eocd - Zip64LocatorSize;
		if (locator >= 0 && BinaryPrimitives.ReadUInt32LittleEndian(zip[locator..]) == Zip64LocatorSignature)
		{
			var record = BinaryPrimitives.ReadUInt64LittleEndian(zip[(locator + 8)..]);
			if (locator < Zip64EndOfCentralDirectorySize || record > (ulong)(locator - Zip64EndOfCentralDirectorySize)
				|| BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)record..]) != Zip64EndOfCentralDirectorySignature)
				throw new RefusedException(NotAZip);

			var zip64Count = BinaryPrimitives.ReadUInt64LittleEndian(zip[((int)record + 32)..]);
			// 0xFFFF in the classic record means "see zip64"; any other value is a count of its own.
			declared = classicCount == ushort.MaxValue ? zip64Count : Math.Max(classicCount, zip64Count);
			starts.Add(BinaryPrimitives.ReadUInt64LittleEndian(zip[((int)record + 48)..]));
		}

		if (declared > MaxEntries) throw new RefusedException(TooManyEntries);

		var last = (ulong)Math.Max(0, zip.Length - CentralHeaderSize);
		foreach (var start in starts.Distinct())
		{
			var headers = 0;
			for (var at = start; zip.Length >= CentralHeaderSize && at <= last;)
			{
				var header = zip[(int)at..];
				if (BinaryPrimitives.ReadUInt32LittleEndian(header) != CentralHeaderSignature) break;
				if (++headers > MaxEntries) throw new RefusedException(TooManyEntries);
				at += (ulong)CentralHeaderSize
					+ BinaryPrimitives.ReadUInt16LittleEndian(header[28..])  // file name length
					+ BinaryPrimitives.ReadUInt16LittleEndian(header[30..])  // extra field length
					+ BinaryPrimitives.ReadUInt16LittleEndian(header[32..]); // file comment length
			}
		}
	}

	/// <summary>An entry's part name: <c>\</c> read as <c>/</c>, no leading <c>/</c> (compared ignoring case).</summary>
	private static string PartName(string entryName) => entryName.Replace('\\', '/').TrimStart('/');

	private static bool IsExternal(Relationship relationship) =>
		string.Equals(relationship.TargetMode, "External", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// CT-06 R1: the part name an internal relationship points at, per OPC (relative references resolved as in RFC 3986):
	/// relative to the folder of the source part (<c>word/_rels/document.xml.rels</c> → <c>word/</c>,
	/// <c>_rels/.rels</c> → the root), a leading <c>/</c> from the package root, the fragment dropped, each segment
	/// percent-decoded, <c>.</c> removed and <c>..</c> taking one folder off (never above the root). Null with no target.
	/// </summary>
	private static string? ResolveTarget(string relationshipsPart, string? target)
	{
		if (string.IsNullOrEmpty(target)) return null;
		var hash = target.IndexOf('#');
		if (hash >= 0) target = target[..hash];
		if (target.Length == 0) return null;

		var segments = new List<string>();
		if (target.StartsWith('/'))
		{
			target = target[1..];
		}
		else
		{
			// The source part's folder: the one holding _rels (or the .rels part's own folder, for one outside _rels).
			var slash = relationshipsPart.LastIndexOf('/');
			var folder = slash < 0 ? string.Empty : relationshipsPart[..slash];
			if (folder.Equals(RelationshipsFolder, StringComparison.OrdinalIgnoreCase))
				folder = string.Empty;
			else if (folder.EndsWith("/" + RelationshipsFolder, StringComparison.OrdinalIgnoreCase))
				folder = folder[..^(RelationshipsFolder.Length + 1)];
			if (folder.Length > 0) segments.AddRange(folder.Split('/'));
		}

		foreach (var segment in target.Split('/').Select(Uri.UnescapeDataString))
		{
			if (segment == ".") continue;
			if (segment == "..")
			{
				if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);
				continue;
			}
			segments.Add(segment);
		}

		return string.Join('/', segments);
	}

	/// <summary>Reads the whole entry, counting its real bytes; XML entries go through the limited reader.</summary>
	private static void ReadEntry(ZipArchiveEntry entry, string name, Budget budget, PackageFacts package, bool isXml,
		CancellationToken ct)
	{
		using var raw = entry.Open();
		using var counted = new CountingStream(raw, budget);
		if (isXml) ReadXml(counted, name, package, ct);

		// Whatever the XML reader left (and every byte of a binary part) is still counted.
		var sink = new byte[81920];
		while (counted.Read(sink, 0, sink.Length) > 0) ct.ThrowIfCancellationRequested();
	}

	private static void ReadXml(Stream content, string name, PackageFacts package, CancellationToken ct)
	{
		var settings = new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			IgnoreComments = true,
			IgnoreProcessingInstructions = true,
			IgnoreWhitespace = true,
			CloseInput = false
		};

		var isContentTypes = string.Equals(name, ContentTypesEntry, StringComparison.OrdinalIgnoreCase);
		var isRelationships = name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
		using var reader = XmlReader.Create(content, settings);
		while (reader.Read())
		{
			if (reader.NodeType != XmlNodeType.Element) continue;
			if (reader.Depth > MaxDepth) throw new RefusedException("XML nested too deeply");
			ct.ThrowIfCancellationRequested();

			if (isContentTypes)
			{
				var type = reader.GetAttribute("ContentType") ?? string.Empty;
				if (reader.LocalName == "Override" && reader.GetAttribute("PartName") is { } part)
					package.Overrides[part.TrimStart('/')] = type;
				else if (reader.LocalName == "Default" && reader.GetAttribute("Extension") is { } extension)
					package.Defaults[extension.TrimStart('.')] = type;
			}
			else if (isRelationships && reader.LocalName == "Relationship")
			{
				package.Relationships.Add(new Relationship(name, reader.GetAttribute("Type") ?? string.Empty,
					reader.GetAttribute("Target"), reader.GetAttribute("TargetMode")));
			}
		}
	}

	/// <summary>An entry is read as XML when its name says so or its declared content type is XML (any name).</summary>
	private static bool IsXml(string name, PackageFacts package)
	{
		if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
			return true;
		var type = ContentTypeOf(name, package);
		return type is not null && (type.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
			|| type.EndsWith("/xml", StringComparison.OrdinalIgnoreCase));
	}

	private static string? ContentTypeOf(string entryName, PackageFacts package)
	{
		if (package.Overrides.TryGetValue(entryName, out var type)) return type;
		var dot = entryName.LastIndexOf('.');
		var slash = entryName.LastIndexOf('/');
		return dot > slash && package.Defaults.TryGetValue(entryName[(dot + 1)..], out type) ? type : null;
	}

	private static string LastSegment(string type) => type[(type.LastIndexOf('/') + 1)..];

	private sealed record Relationship(string Source, string Type, string? Target, string? TargetMode);

	private sealed class PackageFacts
	{
		/// <summary>Every entry's <see cref="PartName"/>, <c>[Content_Types].xml</c> included.</summary>
		public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, string> Overrides { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, string> Defaults { get; } = new(StringComparer.OrdinalIgnoreCase);
		public List<Relationship> Relationships { get; } = [];
	}

	/// <summary>The real decompressed bytes read so far, over every entry.</summary>
	private sealed class Budget
	{
		public long Total { get; set; }
	}

	private sealed class RefusedException(string reason) : Exception(reason);

	/// <summary>Counts what is actually decompressed and stops the read the moment a limit is passed.</summary>
	private sealed class CountingStream(Stream inner, Budget budget) : Stream
	{
		private long _entry;

		public override int Read(byte[] buffer, int offset, int count)
		{
			var n = inner.Read(buffer, offset, count);
			_entry += n;
			budget.Total += n;
			if (_entry > MaxEntryBytes) throw new RefusedException("an entry larger than the size limit");
			if (budget.Total > MaxTotalBytes) throw new RefusedException("content larger than the size limit");
			return n;
		}

		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => _entry; set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
