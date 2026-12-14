using System.Diagnostics;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Infrastructure.Documents;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using WText = DocumentFormat.OpenXml.Wordprocessing.Text;
using static CAS.CoreTrack.Application.Tests.Documents.PolicyPackages;

namespace CAS.CoreTrack.Application.Tests.Documents;

/// <summary>
/// Plan 06 final fix wave, security audit H1 / H2 / M1 / L1 (final review I2, 3b corrupt-input and M2 rulings): the
/// package inspector refuses hostile and broken packages and accepts real Word documents. The hostile packages are only
/// INSPECTED here, never stamped (the nested one would overflow the test host's stack inside the SDK).
/// </summary>
public sealed class PolicyPackageInspectorTests
{
	private static readonly PolicyPackageInspector Inspector = new();

	private static Task<PolicyPackageVerdict> Inspect(byte[] package) => Inspector.InspectAsync(new MemoryStream(package));

	private static async Task Refused(byte[] package)
	{
		var verdict = await Inspect(package);
		Assert.False(verdict.Usable);
		Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
	}

	/// <summary>Refused for this reason, not by some other check the fixture happens to trip.</summary>
	private static async Task Refused(byte[] package, string reason)
	{
		var verdict = await Inspect(package);
		Assert.False(verdict.Usable);
		Assert.Equal(reason, verdict.Reason);
	}

	private const string Dangling = "a relationship to a part that is not in the package";
	private const string Duplicate = "two entries with the same part name";

	// ---- accepted ----

	[Fact]
	public async Task SEC_H1_a_minimal_word_document_is_accepted()
	{
		Assert.Equal(PolicyPackageVerdict.Accepted, await Inspect(Minimal()));
	}

	[Fact]
	public async Task SEC_H1_an_sdk_written_document_with_a_header_and_an_external_hyperlink_is_accepted()
	{
		var stream = new MemoryStream();
		using (var document = WordprocessingDocument.Create(stream, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
		{
			var main = document.AddMainDocumentPart();
			var link = main.AddHyperlinkRelationship(new Uri("https://example.test/policy"), isExternal: true);
			main.Document = new Document(new Body(
				new Paragraph(new Run(new WText("{EmployeeSignature}"))),
				new Paragraph(new Hyperlink(new Run(new WText("Policy site"))) { Id = link.Id })));
			var header = main.AddNewPart<HeaderPart>();
			header.Header = new Header(new Paragraph(new Run(new WText("{ManagementSignature}"))));
			main.Document.Body!.Append(new SectionProperties(
				new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(header) }));
			main.Document.Save();
		}

		Assert.Equal(PolicyPackageVerdict.Accepted, await Inspect(stream.ToArray()));
	}

	[Fact]
	public async Task SEC_H1_nesting_at_the_limit_is_accepted()
	{
		// w:document (0) > w:body (1) > 60 sdt/sdtContent pairs (120 levels) > p > r > t: the deepest element is at 124.
		Assert.True((await Inspect(Nested(60))).Usable);
		// Two more pairs put w:t at 128 (still allowed); three more at 130 (refused).
		Assert.True((await Inspect(Nested(62))).Usable);
		Assert.False((await Inspect(Nested(63))).Usable);
	}

	// ---- refused ----

	[Fact]
	public async Task SEC_H1_a_1KB_file_of_1000_nested_content_controls_is_refused_without_a_crash()
	{
		var package = Nested(1_000);
		Assert.True(package.Length < 4_096, $"{package.Length} bytes");

		await Refused(package);
	}

	[Fact]
	public async Task SEC_H2_a_zip_bomb_is_refused_by_the_real_decompressed_size_quickly()
	{
		var package = Bomb(150);
		Assert.True(package.Length < 1_000_000, $"{package.Length} bytes");

		var clock = Stopwatch.StartNew();
		await Refused(package);
		// Stops at the 25 MB entry limit; never inflates the 150 MB.
		Assert.True(clock.ElapsedMilliseconds < 5_000, $"{clock.ElapsedMilliseconds} ms");
	}

	[Fact]
	public async Task SEC_H2_more_than_1000_entries_is_refused()
	{
		var extra = Enumerable.Range(0, PolicyPackageInspector.MaxEntries).ToDictionary(i => $"word/media/x{i}.bin", _ => new byte[] { 1 });
		await Refused(Minimal(extra: extra));
	}

	[Fact]
	public async Task SEC_M1_a_remote_attached_template_is_refused()
	{
		var settings = Relationship("attachedTemplate", "https://attacker.test/t.dotm", external: true);
		await Refused(Minimal(documentRelationships: settings));
	}

	[Fact]
	public async Task SEC_M1_an_external_linked_picture_is_refused_but_an_external_hyperlink_is_not()
	{
		await Refused(Minimal(documentRelationships: Relationship("image", "file://attacker/share/x.png", external: true)));
		Assert.True((await Inspect(Minimal(documentRelationships: Relationship("hyperlink", "https://example.test", external: true)))).Usable);
	}

	[Fact]
	public async Task SEC_M1_an_alt_chunk_is_refused()
	{
		var extra = new Dictionary<string, byte[]> { ["word/chunk.html"] = Utf8("<html><body>x</body></html>") };
		await Refused(Minimal(documentRelationships: Relationship("aFChunk", "chunk.html"), extra: extra));
	}

	[Fact]
	public async Task SEC_M1_an_ole_object_is_refused()
	{
		var extra = new Dictionary<string, byte[]> { ["word/embeddings/oleObject1.bin"] = [0xD0, 0xCF, 0x11, 0xE0] };
		await Refused(Minimal(documentRelationships: Relationship("oleObject", "embeddings/oleObject1.bin"), extra: extra));
	}

	[Fact]
	public async Task SEC_M1_an_activex_control_and_a_vba_project_are_refused()
	{
		await Refused(Minimal(documentRelationships: Relationship("control", "activeX/activeX1.xml"),
			extra: new Dictionary<string, byte[]> { ["word/activeX/activeX1.xml"] = Utf8("<ax/>") }));
		await Refused(Minimal(
			documentRelationships: "<Relationship Id=\"rV\" Type=\"http://schemas.microsoft.com/office/2006/relationships/vbaProject\" Target=\"vbaProject.bin\"/>",
			extra: new Dictionary<string, byte[]> { ["word/vbaProject.bin"] = [1, 2, 3] }));
	}

	[Fact]
	public async Task SEC_M1_a_macro_enabled_main_part_under_a_docx_name_is_refused()
	{
		await Refused(Minimal(mainType: MacroMainType));
		await Refused(Minimal(mainType: "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml"));
	}

	[Fact]
	public async Task SEC_M1_a_vba_part_without_a_relationship_is_refused()
	{
		await Refused(Minimal(
			extra: new Dictionary<string, byte[]> { ["word/vbaProject.bin"] = [1, 2, 3] },
			extraContentTypes: "<Override PartName=\"/word/vbaProject.bin\" ContentType=\"application/vnd.ms-office.vbaProject\"/>"));
	}

	[Fact]
	public async Task SEC_L1_broken_xml_is_refused()
	{
		await Refused(Minimal(body: "<w:p><w:r><w:t>unclosed</w:r></w:p>"));
	}

	[Fact]
	public async Task SEC_L1_a_dtd_is_refused()
	{
		var package = Minimal(extra: new Dictionary<string, byte[]>
		{
			["word/settings.xml"] = Utf8("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a \"aaaa\">]><x>&a;</x>")
		});
		await Refused(package);
	}

	[Fact]
	public async Task SEC_L1_a_zip_with_no_word_part_is_refused()
	{
		await Refused(Zip(new Dictionary<string, byte[]> { ["a.txt"] = Utf8("hello") }));
		await Refused(Zip(new Dictionary<string, byte[]> { ["[Content_Types].xml"] = Utf8("<Types/>") }));
	}

	[Fact]
	public async Task SEC_L1_bytes_that_only_start_like_a_zip_are_refused()
	{
		await Refused([0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00, 1, 2, 3]);
		await Refused([]);
	}

	// ---- CT-06 final re-review residuals ----

	private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	[Fact]
	public async Task CT06_R1_a_dangling_internal_relationship_from_the_main_part_is_refused()
	{
		// The SDK throws InvalidOperationException on such a package (a 500 at preview), so the inspector refuses it.
		await Refused(Minimal(documentRelationships: Relationship("image", "media/missing.png")), Dangling);
		// Resolved from word/, not the package root: a target that exists only at the root does not count.
		await Refused(Minimal(documentRelationships: Relationship("image", "x.png"),
			extra: new Dictionary<string, byte[]> { ["x.png"] = Png }), Dangling);
	}

	[Fact]
	public async Task CT06_R1_a_dangling_internal_relationship_from_the_package_rels_is_refused()
	{
		await Refused(Minimal(packageRelationships: Relationship("extended-properties", "docProps/app.xml")), Dangling);
	}

	[Fact]
	public async Task CT06_R1_a_relative_parent_target_that_exists_is_accepted()
	{
		var extra = new Dictionary<string, byte[]> { ["customXml/item1.xml"] = Utf8("<b:Sources xmlns:b=\"urn:x\"/>") };
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("customXml", "../customXml/item1.xml"), extra: extra)));
		// Part names are case-insensitive, and a fragment is not part of the part name.
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("customXml", "../CustomXML/Item1.xml#x"), extra: extra)));
	}

	[Fact]
	public async Task CT06_R1_a_package_absolute_target_that_exists_is_accepted()
	{
		var extra = new Dictionary<string, byte[]> { ["word/styles.xml"] = Utf8("<w:styles xmlns:w=\"urn:x\"/>") };
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("styles", "/word/styles.xml"), extra: extra)));
		// The same absolute target, resolved against the package root, from the package relationships.
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(packageRelationships: Relationship("styles", "/word/styles.xml"), extra: extra)));
	}

	[Fact]
	public async Task CT06_R1_a_percent_encoded_target_that_exists_is_accepted()
	{
		var extra = new Dictionary<string, byte[]> { ["word/media/my image.png"] = Png };
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("image", "media/my%20image.png"), extra: extra)));
	}

	[Fact]
	public async Task CT06_R1_external_relationships_are_not_resolved_as_parts()
	{
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("hyperlink", "https://example.test/a%20b#top", external: true))));
	}

	[Fact]
	public async Task CT06_R1_an_internal_hyperlink_to_something_that_is_not_a_part_is_accepted()
	{
		// The SDK treats a hyperlink as a reference, never loads it as a part, and stamps such a file fine; some
		// generators write internal hyperlinks without TargetMode="External". Only parts must exist.
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("hyperlink", "#bookmark"))));
		Assert.Equal(PolicyPackageVerdict.Accepted,
			await Inspect(Minimal(documentRelationships: Relationship("hyperlink", "other.docx"))));
	}

	[Fact]
	public async Task CT06_R2_a_case_variant_duplicate_content_types_entry_is_refused()
	{
		var second = Utf8("<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
			+ "<Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
		await Refused(Append(Minimal(), "[content_types].xml", second), Duplicate);
	}

	[Fact]
	public async Task CT06_R2_a_duplicate_ordinary_part_is_refused()
	{
		var styles = Utf8("<w:styles xmlns:w=\"urn:x\"/>");
		var package = Minimal(extra: new Dictionary<string, byte[]> { ["word/styles.xml"] = styles });

		await Refused(Append(package, "word/styles.xml", styles), Duplicate);
		await Refused(Append(package, "Word/Styles.XML", styles), Duplicate);
		await Refused(Append(package, "word\\styles.xml", styles), Duplicate);
	}

	[Fact]
	public async Task CT06_R3_an_eocd_declaring_1001_entries_is_refused_before_the_archive_is_enumerated()
	{
		var verdict = await Inspect(WithEntryCount(Minimal(), PolicyPackageInspector.MaxEntries + 1));

		// Not "not a readable ZIP package" (what ZipArchive says after enumerating the four real entries).
		Assert.Equal("too many entries", verdict.Reason);
	}

	[Fact]
	public async Task CT06_R3_a_central_directory_longer_than_its_eocd_says_is_refused_before_enumeration()
	{
		// 1,004 central directory headers under an EOCD that claims four: ZipArchive would build every entry first.
		var extra = Enumerable.Range(0, PolicyPackageInspector.MaxEntries).ToDictionary(i => $"word/media/x{i}.bin", _ => new byte[] { 1 });
		var verdict = await Inspect(WithEntryCount(Minimal(extra: extra), 4));

		Assert.Equal("too many entries", verdict.Reason);
	}

	[Fact]
	public async Task CT06_R3_a_zip64_eocd_declaring_1001_entries_is_refused_before_the_archive_is_enumerated()
	{
		var verdict = await Inspect(WithZip64EntryCount(Minimal(), PolicyPackageInspector.MaxEntries + 1));

		Assert.Equal("too many entries", verdict.Reason);
	}

	[Fact]
	public async Task CT06_R3_a_zip64_eocd_with_the_true_count_is_accepted()
	{
		Assert.Equal(PolicyPackageVerdict.Accepted, await Inspect(WithZip64EntryCount(Minimal(), 4)));
	}

	[Fact]
	public async Task CT06_R3_bytes_without_an_eocd_are_refused_as_not_a_zip()
	{
		var package = Minimal();
		var verdict = await Inspect(package[..^22]);

		Assert.Equal("not a readable ZIP package", verdict.Reason);
	}

	[Fact]
	public async Task SEC_H1_xml_hidden_under_a_non_xml_name_is_still_depth_checked()
	{
		// The main part named .bin but declared Word XML: the SDK would parse it, so the inspector reads it as XML too.
		var body = new System.Text.StringBuilder();
		for (var i = 0; i < 500; i++) body.Append("<w:sdt><w:sdtContent>");
		for (var i = 0; i < 500; i++) body.Append("</w:sdtContent></w:sdt>");
		var package = Zip(new Dictionary<string, byte[]>
		{
			["[Content_Types].xml"] = Utf8("<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
				+ "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
				+ $"<Override PartName=\"/word/document.bin\" ContentType=\"{MainType}\"/></Types>"),
			["_rels/.rels"] = Utf8("<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
				+ $"<Relationship Id=\"rId1\" Type=\"{RelationshipNs}officeDocument\" Target=\"word/document.bin\"/></Relationships>"),
			["word/document.bin"] = Utf8("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
				+ body + "</w:body></w:document>")
		});

		await Refused(package);
	}
}
