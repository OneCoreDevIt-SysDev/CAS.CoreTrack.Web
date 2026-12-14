using System.IO.Compression;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Infrastructure.Documents;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using WText = DocumentFormat.OpenXml.Wordprocessing.Text;

namespace CAS.CoreTrack.Application.Tests.Documents;

/// <summary>
/// ISS-012 / open question (as), BR-POL-003: every stamped copy and preview keeps only the allowlisted, judgeable Word
/// fields and removes the rest (INCLUDEPICTURE, INCLUDETEXT, INCLUDE, LINK, DDE, DDEAUTO, IMPORT, unknown names...)
/// keeping the text they display, in the body, headers, footers, footnotes, endnotes and comments;
/// <c>w:updateFields</c> leaves the settings. Every test goes through the real <see cref="OpenXmlPolicyDocumentStamper"/>
/// and re-reads the output with the SDK. The review findings are in <see cref="PolicyFieldSanitizerReviewTests"/>.
/// </summary>
public sealed class PolicyFieldSanitizerTests
{
	private const string Employee = "{EmployeeSignature}";
	private static readonly OpenXmlPolicyDocumentStamper Stamper = new();
	private static readonly PolicyStampModel NoFills = new([], []);

	public static readonly TheoryData<string> RiskyWords =
		new(["INCLUDEPICTURE", "INCLUDETEXT", "INCLUDE", "LINK", "DDE", "DDEAUTO", "IMPORT"]);

	private static async Task<byte[]> Stamp(byte[] docx, PolicyStampModel? model = null) =>
		await Stamper.StampAsync(new MemoryStream(docx), model ?? NoFills);

	// ---- fixture pieces ----

	private static Run R(string text) => new(new WText(text) { Space = SpaceProcessingModeValues.Preserve });

	private static Run Begin(bool withData = false)
	{
		var fieldChar = new FieldChar { FieldCharType = FieldCharValues.Begin };
		if (withData) fieldChar.Append(new FieldData("AAEC"));
		return new Run(fieldChar);
	}

	private static Run Instr(string code) => new(new FieldCode(code) { Space = SpaceProcessingModeValues.Preserve });

	private static Run Separate() => new(new FieldChar { FieldCharType = FieldCharValues.Separate });

	private static Run End() => new(new FieldChar { FieldCharType = FieldCharValues.End });

	/// <summary>A complex field: begin, instruction, [separate, result runs], end.</summary>
	private static IEnumerable<OpenXmlElement> Field(string code, params OpenXmlElement[] result)
	{
		yield return Begin(withData: true);
		yield return Instr(code);
		if (result.Length > 0)
		{
			yield return Separate();
			foreach (var run in result) yield return run;
		}

		yield return End();
	}

	private static Paragraph P(params object[] parts)
	{
		var paragraph = new Paragraph();
		foreach (var part in parts)
		{
			switch (part)
			{
				case string text: paragraph.Append(R(text)); break;
				case OpenXmlElement element: paragraph.Append(element); break;
				case IEnumerable<OpenXmlElement> elements: paragraph.Append(elements); break;
			}
		}

		return paragraph;
	}

	private static SimpleField Simple(string instruction, params OpenXmlElement[] children)
	{
		var field = new SimpleField { Instruction = instruction };
		field.Append(new FieldData("AAEC"));
		field.Append(children);
		return field;
	}

	private sealed record Parts(
		IEnumerable<OpenXmlElement> Body,
		IEnumerable<OpenXmlElement>? Header = null,
		IEnumerable<OpenXmlElement>? Footer = null,
		IEnumerable<OpenXmlElement>? Footnote = null,
		IEnumerable<OpenXmlElement>? Endnote = null,
		IEnumerable<OpenXmlElement>? Comment = null,
		bool UpdateFields = false,
		byte[]? EmbeddedXlsx = null);

	private static byte[] Docx(params OpenXmlElement[] body) => Docx(new Parts(body));

	private static byte[] Docx(Parts parts)
	{
		var stream = new MemoryStream();
		using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
		{
			var main = document.AddMainDocumentPart();
			main.Document = new Document(new Body(parts.Body));
			var section = new SectionProperties();

			if (parts.Header is not null)
			{
				var header = main.AddNewPart<HeaderPart>();
				header.Header = new Header(parts.Header);
				section.Append(new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(header) });
			}

			if (parts.Footer is not null)
			{
				var footer = main.AddNewPart<FooterPart>();
				footer.Footer = new Footer(parts.Footer);
				section.Append(new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) });
			}

			if (parts.Footnote is not null)
				main.AddNewPart<FootnotesPart>().Footnotes = new Footnotes(new Footnote(parts.Footnote) { Id = 1 });

			if (parts.Endnote is not null)
				main.AddNewPart<EndnotesPart>().Endnotes = new Endnotes(new Endnote(parts.Endnote) { Id = 1 });

			if (parts.Comment is not null)
				main.AddNewPart<WordprocessingCommentsPart>().Comments =
					new Comments(new Comment(parts.Comment) { Id = "0", Author = "QA" });

			var settings = main.AddNewPart<DocumentSettingsPart>();
			settings.Settings = new Settings(new Zoom { Percent = "100" });
			if (parts.UpdateFields) settings.Settings.Append(new UpdateFieldsOnOpen { Val = true });

			if (parts.EmbeddedXlsx is not null)
			{
				var embedded = main.AddEmbeddedPackagePart(EmbeddedPackagePartType.Xlsx);
				using (var data = new MemoryStream(parts.EmbeddedXlsx)) embedded.FeedData(data);
				main.Document.Body!.Append(new Paragraph(new Run(new EmbeddedObject { DxaOriginal = "1000", DyaOriginal = "500" })));
			}

			main.Document.Body!.Append(section);
			main.Document.Save();
		}

		return stream.ToArray();
	}

	// ---- readers ----

	private static WordprocessingDocument Open(byte[] docx) => WordprocessingDocument.Open(new MemoryStream(docx), false);

	private static string BodyText(byte[] docx)
	{
		using var document = Open(docx);
		return string.Join("|", document.MainDocumentPart!.Document!.Body!.Elements<Paragraph>().Select(Visible));
	}

	/// <summary>What Word shows of a paragraph: its w:t text (instruction text is not shown).</summary>
	private static string Visible(OpenXmlElement element) => string.Concat(element.Descendants<WText>().Select(t => t.Text));

	private static string BodyXml(byte[] docx)
	{
		using var document = Open(docx);
		return document.MainDocumentPart!.Document!.Body!.OuterXml;
	}

	/// <summary>Every XML part of the package as text (case-insensitive searches for leftover instructions).</summary>
	private static string AllXml(byte[] docx)
	{
		using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
		return string.Concat(zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).Select(e =>
		{
			using var reader = new StreamReader(e.Open());
			return reader.ReadToEnd();
		}));
	}

	private static void NoFieldMarkup(OpenXmlElement root)
	{
		Assert.Empty(root.Descendants<FieldChar>());
		Assert.Empty(root.Descendants<FieldCode>());
		Assert.Empty(root.Descendants<SimpleField>());
		Assert.Empty(root.Descendants<FieldData>());
	}

	private static string Kinds(OpenXmlElement root) =>
		string.Join(",", root.Descendants<FieldChar>().Select(f => f.FieldCharType!.InnerText));

	private static string Codes(OpenXmlElement root) => string.Join("|", root.Descendants<FieldCode>().Select(c => c.Text));

	/// <summary>No run is left with nothing but its properties.</summary>
	private static void NoEmptyRuns(OpenXmlElement root) =>
		Assert.DoesNotContain(root.Descendants<Run>(), r => r.ChildElements.All(c => c is RunProperties));

	private static int ErrorCount(byte[] docx)
	{
		using var document = Open(docx);
		return new OpenXmlValidator().Validate(document).Count();
	}

	// ---- risky fields ----

	[Theory]
	[MemberData(nameof(RiskyWords))]
	public async Task BR_POL_003_risky_complex_field_is_removed_and_its_result_text_kept(string word)
	{
		var input = Docx(P("Before ", Field($" {word} \"https://attacker.test/x\" \\d ", R("Shown"), R(" text")), " after"));

		var output = await Stamp(input);

		Assert.Equal("Before Shown text after", BodyText(output));
		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		NoFieldMarkup(body);
		NoEmptyRuns(body);
		Assert.DoesNotContain("attacker.test", AllXml(output));
	}

	[Theory]
	[MemberData(nameof(RiskyWords))]
	public async Task BR_POL_003_risky_simple_field_is_replaced_by_its_child_content(string word)
	{
		var input = Docx(P("Before ", Simple($" {word} \"https://attacker.test/x\" ", R("Shown")), " after"));

		var output = await Stamp(input);

		Assert.Equal("Before Shown after", BodyText(output));
		using var document = Open(output);
		NoFieldMarkup(document.MainDocumentPart!.Document!.Body!);
		Assert.DoesNotContain("attacker.test", AllXml(output));
	}

	[Fact]
	public async Task BR_POL_003_DDEAUTO_with_no_result_disappears_entirely()
	{
		var input = Docx(P("a ", Field("DDEAUTO c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\""), "b"),
			P("c ", Simple("DDEAUTO c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\""), "d"));

		var output = await Stamp(input);

		Assert.Equal("a b|c d", BodyText(output));
		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		NoFieldMarkup(body);
		NoEmptyRuns(body);
		Assert.Equal(4, body.Descendants<Run>().Count());
		Assert.DoesNotContain("cmd.exe", AllXml(output));
	}

	[Theory]
	[InlineData("includetext \"c:\\\\x.docx\"")]
	[InlineData("   IncludePicture \"https://attacker.test/p.png\"")]
	[InlineData("\tDdeAuto c:\\\\x \"y\"")]
	[InlineData("INCLUDETEXT\"c:\\\\x.docx\"")]
	[InlineData("\u00a0link Excel.Sheet.12 \"c:\\\\x.xlsx\"")]
	[InlineData("\u200B DDEAUTO c:\\\\x \"y\"")] // M2: format characters before the name
	[InlineData("\u00AD\u200BDDEAUTO c:\\\\x \"y\"")]
	public async Task BR_POL_003_instruction_word_is_matched_ignoring_case_and_leading_spaces(string code)
	{
		var input = Docx(P(Field(code, R("Shown"))), P(Simple(code, R("Simple"))));

		var output = await Stamp(input);

		Assert.Equal("Shown|Simple", BodyText(output));
		using var document = Open(output);
		NoFieldMarkup(document.MainDocumentPart!.Document!.Body!);
	}

	[Fact]
	public async Task BR_POL_003_instruction_split_over_several_instrText_runs_is_assembled()
	{
		var input = Docx(P(Begin(), Instr(" DD"), Instr("EAU"), Instr("TO c:\\\\x \"y\" "), Separate(), R("Shown"), End()));

		var output = await Stamp(input);

		Assert.Equal("Shown", BodyText(output));
		using var document = Open(output);
		NoFieldMarkup(document.MainDocumentPart!.Document!.Body!);
	}

	[Fact]
	public async Task BR_POL_003_fields_in_one_run_and_across_paragraphs_keep_their_result()
	{
		// Word may keep the whole field in one run, and a result may span paragraphs (a TOC does).
		var oneRun = new Run(
			new FieldChar { FieldCharType = FieldCharValues.Begin },
			new FieldCode(" INCLUDETEXT \"c:\\\\x.docx\" "),
			new FieldChar { FieldCharType = FieldCharValues.Separate },
			new WText("Inline"),
			new FieldChar { FieldCharType = FieldCharValues.End });
		var input = Docx(
			P("x ", oneRun, " y"),
			P("Start ", Begin(), Instr(" INCLUDETEXT \"c:\\\\x.docx\" "), Separate(), R("first")),
			P(R("second")),
			P(R("third"), End(), " end"));

		var output = await Stamp(input);

		Assert.Equal("x Inline y|Start first|second|third end", BodyText(output));
		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		NoFieldMarkup(body);
		NoEmptyRuns(body);
	}

	// ---- safe fields and nesting ----

	[Fact]
	public async Task BR_POL_003_safe_fields_are_untouched()
	{
		var input = Docx(
			P("Page ", Field(" PAGE ", R("1")), " of ", Simple(" NUMPAGES ", R("3"))),
			P(Field(" DATE \\@ \"MMMM d, yyyy\" ", R("December 15, 2026"))),
			P(Field(" TOC \\o \"1-3\" \\h ", R("Contents"))),
			P(Field(" HYPERLINK \"https://intranet.test/policy\" ", R("Policy site"))),
			P(Field(" MERGEFIELD FirstName ", R("«FirstName»"))),
			P(Field("\u200B REF _Ref1 \\h ", R("Section 2"))),
			P(Begin(), Instr(" IF "), Field(" MERGEFIELD X ", R("1")), Instr(" = 1 \"a\" \"b\" "), Separate(), R("a"), End()),
			P(Field(" QUOTE \"x\" ", R("x"))));
		var before = BodyXml(input);

		var output = await Stamp(input);

		Assert.Equal(before, BodyXml(output));
	}

	[Theory]
	[InlineData(" EMBED Excel.Sheet.12 ")]
	[InlineData(" LINKS ")]
	[InlineData(" ")]
	[InlineData(" = 1 + 2 ")]
	[InlineData(" RD \"c:\\\\x.docx\" ")]
	[InlineData(" DATABASE \\d \"c:\\\\x.mdb\" ")]
	[InlineData(" AUTOTEXT Signature ")]
	[InlineData(" AUTOTEXTLIST \"x\" ")]
	[InlineData(" ADDIN x ")]
	[InlineData(" PRIVATE x ")]
	[InlineData(" MACROBUTTON Run Click ")]
	[InlineData(" NOSUCHFIELD ")]
	[InlineData(" PAGE1 ")]
	[InlineData(" \"PAGE\" ")]
	[InlineData(" PA\u200BGE ")]
	public async Task BR_POL_003_a_field_not_on_the_allowlist_is_stripped_keeping_its_result(string code)
	{
		var input = Docx(P(Field(code, R("Shown"))), P(Simple(code, R("Simple"))));

		var output = await Stamp(input);

		Assert.Equal("Shown|Simple", BodyText(output));
		using var document = Open(output);
		NoFieldMarkup(document.MainDocumentPart!.Document!.Body!);
	}

	[Fact]
	public async Task BR_POL_003_every_allowlisted_name_is_kept()
	{
		foreach (var name in PolicyFieldSanitizer.AllowedFields)
		{
			var input = Docx(P(Field($" {name.ToLowerInvariant()} x ", R("Shown"))), P(Simple($" {name} ", R("Simple"))));
			var output = await Stamp(input);
			Assert.Equal(BodyXml(input), BodyXml(output));
		}

		Assert.DoesNotContain("MACROBUTTON", PolicyFieldSanitizer.AllowedFields);
		Assert.Equal(45, PolicyFieldSanitizer.AllowedFields.Count);
	}

	[Fact]
	public async Task BR_POL_003_risky_field_nested_in_a_QUOTE_instruction_is_stripped_and_the_QUOTE_kept()
	{
		// { QUOTE "{ INCLUDETEXT "c:\x.docx" }" }: the classic way of hiding an include inside a harmless field.
		var input = Docx(P(
			Begin(), Instr(" QUOTE \""),
			Field(" INCLUDETEXT \"c:\\\\x.docx\" ", R("inner")),
			Instr("\" "), Separate(), R("outer"), End()));

		var output = await Stamp(input);

		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		Assert.Equal("begin,separate,end", Kinds(body));
		Assert.Equal(" QUOTE \"|\" ", Codes(body));
		Assert.DoesNotContain("INCLUDETEXT", body.OuterXml);
		// The inner result becomes the QUOTE's literal argument; the QUOTE's own result stays.
		Assert.Equal("innerouter", Visible(body));
		NoEmptyRuns(body);
	}

	[Fact]
	public async Task BR_POL_003_risky_field_inside_a_safe_fields_result_is_stripped_and_the_outer_kept()
	{
		var input = Docx(P(Begin(), Instr(" QUOTE \"x\" "), Separate(),
			R("a "), Field(" INCLUDEPICTURE \"https://attacker.test/p.png\" \\d ", R("picture")), R(" b"),
			End()));

		var output = await Stamp(input);

		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		Assert.Equal("begin,separate,end", Kinds(body));
		Assert.Equal(" QUOTE \"x\" ", Codes(body));
		Assert.Equal("a picture b", Visible(body));
		Assert.DoesNotContain("attacker.test", AllXml(output));
	}

	[Fact]
	public async Task BR_POL_003_risky_outer_field_takes_the_fields_of_its_instruction_with_it()
	{
		// { INCLUDETEXT "{ FILENAME \p }" } with a result that holds a safe PAGE field.
		var input = Docx(P(
			Begin(), Instr(" INCLUDETEXT \""), Field(" FILENAME \\p ", R("c:\\x.docx")), Instr("\" "), Separate(),
			R("Included "), Field(" PAGE ", R("2")), End()));

		var output = await Stamp(input);

		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		Assert.Equal("Included 2", Visible(body));
		Assert.Equal(" PAGE ", Codes(body));
		Assert.Equal("begin,separate,end", Kinds(body));
	}

	[Fact]
	public async Task BR_POL_003_a_field_whose_name_comes_from_a_nested_field_is_stripped()
	{
		// { { QUOTE "DDEAUTO" } c:\x "y" }: the field name is built at update time, so it cannot be judged; it goes.
		var input = Docx(P(
			Begin(), Instr(" "), Field(" QUOTE \"DDEAUTO\" ", R("DDEAUTO")), Instr(" c:\\\\x \"y\" "), Separate(),
			R("Shown"), End()));

		var output = await Stamp(input);

		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		Assert.Equal("Shown", Visible(body));
		NoFieldMarkup(body);
	}

	// ---- every part with text, and the settings ----

	[Fact]
	public async Task BR_POL_003_fields_in_header_footer_footnotes_endnotes_and_comments_are_stripped()
	{
		static Paragraph Risky(string label) => P(label + " ", Field(" INCLUDETEXT \"c:\\\\x.docx\" ", R("kept")), Simple(" LINK x ", R("!")));
		var input = Docx(new Parts(
			Body: [Risky("Body")],
			Header: [Risky("Header")],
			Footer: [Risky("Footer"), P(Begin(), Instr(" PAGE "), Separate(), R("1"), End())],
			Footnote: [Risky("Footnote")],
			Endnote: [Risky("Endnote")],
			Comment: [Risky("Comment")]));

		var output = await Stamp(input);

		using var document = Open(output);
		var main = document.MainDocumentPart!;
		OpenXmlElement[] roots =
		[
			main.Document!, main.HeaderParts.Single().Header!, main.FooterParts.Single().Footer!,
			main.FootnotesPart!.Footnotes!, main.EndnotesPart!.Endnotes!, main.WordprocessingCommentsPart!.Comments!,
		];
		foreach (var root in roots)
		{
			Assert.DoesNotContain(root.Descendants<FieldCode>(), c => c.Text.Contains("INCLUDETEXT"));
			Assert.Empty(root.Descendants<SimpleField>());
			Assert.Empty(root.Descendants<FieldData>());
			Assert.Contains(" kept!", Visible(root));
		}

		// The footer's PAGE field stays.
		Assert.Equal(" PAGE ", Codes(main.FooterParts.Single().Footer!));
		Assert.DoesNotContain("INCLUDETEXT", AllXml(output));
	}

	[Fact]
	public async Task BR_POL_003_a_field_in_a_text_box_is_stripped_and_a_stray_end_there_never_closes_a_body_field()
	{
		// The text box sits in the result of a body INCLUDETEXT; its own stray end must not close the body field early.
		var box = new Paragraph(new Run(new Picture(new DocumentFormat.OpenXml.Vml.Shape(new DocumentFormat.OpenXml.Vml.TextBox(
			new TextBoxContent(P("Box ", Field(" INCLUDEPICTURE \"https://attacker.test/p.png\" ", R("pic")), End())))))));
		var input = Docx(P(Begin(), Instr(" INCLUDETEXT \"c:\\\\x.docx\" "), Separate(), R("Body ")), box, P(R("tail"), End()));

		var output = await Stamp(input);

		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		Assert.Equal("Box pic", Visible(body.Descendants<TextBoxContent>().Single()));
		Assert.Empty(body.Descendants<FieldCode>());
		// Only the text box's stray end is left; the body field's own end went with it.
		Assert.Equal("end", Kinds(body));
		Assert.Single(body.Descendants<TextBoxContent>().Single().Descendants<FieldChar>());
		Assert.Equal("Body |Box pic|tail", BodyText(output));
		Assert.DoesNotContain("attacker.test", AllXml(output));
	}

	[Fact]
	public async Task BR_POL_003_updateFields_is_removed_from_the_settings_and_the_rest_kept()
	{
		var input = Docx(new Parts([P("Text")], UpdateFields: true));

		var output = await Stamp(input);

		using var document = Open(output);
		var settings = document.MainDocumentPart!.DocumentSettingsPart!.Settings!;
		Assert.Empty(settings.Elements<UpdateFieldsOnOpen>());
		Assert.Equal("100", settings.GetFirstChild<Zoom>()!.Percent!.Value);
	}

	[Fact]
	public async Task BR_POL_003_embedded_xlsx_is_untouched()
	{
		byte[] xlsx = [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4];
		var input = Docx(new Parts([P("Sheet:")], EmbeddedXlsx: xlsx));

		var output = await Stamp(input);

		using var document = Open(output);
		var main = document.MainDocumentPart!;
		var part = Assert.Single(main.EmbeddedPackageParts);
		using var data = new MemoryStream();
		using (var stream = part.GetStream()) stream.CopyTo(data);
		Assert.Equal(xlsx, data.ToArray());
		Assert.Single(main.Document!.Body!.Descendants<EmbeddedObject>());
	}

	// ---- malformed sequences never throw ----

	public static readonly TheoryData<string> Malformed =
		new(["end-without-begin", "separate-without-begin", "unclosed-safe", "unclosed-risky", "double-separate",
			"risky-with-unclosed-nested", "instr-outside-field"]);

	[Theory]
	[MemberData(nameof(Malformed))]
	public async Task BR_POL_003_malformed_field_sequences_never_throw_and_risky_instructions_go(string kind)
	{
		OpenXmlElement[] runs = kind switch
		{
			"end-without-begin" => [R("a"), End(), R("b")],
			"separate-without-begin" => [R("a"), Separate(), R("b"), End()],
			"unclosed-safe" => [R("a"), Begin(), Instr(" PAGE "), Separate(), R("b")],
			"unclosed-risky" => [R("a"), Begin(withData: true), Instr(" DDEAUTO c:\\\\x \"y\" "), Separate(), R("b")],
			"double-separate" => [Begin(), Instr(" INCLUDETEXT \"c:\\\\x\" "), Separate(), R("a"), Separate(), R("b"), End()],
			"risky-with-unclosed-nested" => [R("a"), Begin(), Instr(" DDEAUTO c:\\\\x "), Begin(), Instr(" PAGE "), Separate(), R("b"), End()],
			_ => [R("a"), Instr(" INCLUDETEXT \"c:\\\\x\" "), R("b")],
		};
		var input = Docx(P(runs));

		var output = await Stamp(input);

		using var document = Open(output);
		var body = document.MainDocumentPart!.Document!.Body!;
		Assert.StartsWith("a", Visible(body));
		Assert.EndsWith("b", Visible(body));
		// Fail-closed: no risky instruction survives, an unclosed field loses its instruction (even PAGE), and stray
		// instruction text with no field goes too; a stray end or separate with no open field is left.
		Assert.DoesNotContain(body.Descendants<FieldCode>(), c => c.Text.Contains("DDEAUTO") || c.Text.Contains("INCLUDETEXT"));
		Assert.Empty(body.Descendants<FieldData>());
		if (kind is "unclosed-safe" or "instr-outside-field") Assert.Empty(body.Descendants<FieldCode>());
		if (kind is "end-without-begin" or "separate-without-begin") Assert.NotEmpty(body.Descendants<FieldChar>());
	}

	// ---- with stamping, and the normal fixtures ----

	[Fact]
	public async Task BR_POL_003_stamping_still_works_next_to_a_stripped_field_and_adds_no_validation_errors()
	{
		var input = Docx(new Parts(
			[P("Signed: ", Employee), P(Field(" DDEAUTO c:\\\\x \"y\" ", R("Shown"))), P(Field(" PAGE ", R("1")))],
			Header: [P(Employee)],
			UpdateFields: true));
		var before = ErrorCount(input);
		var png = "data:image/png;base64," + Convert.ToBase64String(PngHeader());

		var output = await Stamp(input, new PolicyStampModel([new PolicyStampFill(Employee, png, "Ana Cruz")], []));

		Assert.Equal("Signed: Ana Cruz|Shown|1", BodyText(output));
		Assert.True(ErrorCount(output) <= before);
		Assert.DoesNotContain("DDEAUTO", AllXml(output));
	}

	[Fact]
	public async Task BR_POL_003_the_minimal_package_fixture_is_unchanged_apart_from_stamping()
	{
		// The raw-ZIP fixture the Policies harness uploads, with a PAGE field: only the blanked placeholder changes.
		var input = PolicyPackages.Minimal(body: "<w:p><w:r><w:t>Plain</w:t></w:r></w:p>"
			+ "<w:p><w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText> PAGE </w:instrText></w:r>"
			+ "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>1</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>"
			+ PolicyPackages.Body);
		var output = await Stamp(input, new PolicyStampModel([], [Employee]));

		using var before = Open(input);
		using var after = Open(output);
		var was = before.MainDocumentPart!.Document!.Body!.Elements<Paragraph>().ToList();
		var now = after.MainDocumentPart!.Document!.Body!.Elements<Paragraph>().ToList();
		Assert.Equal(was[0].OuterXml, now[0].OuterXml);
		Assert.Equal(was[1].OuterXml, now[1].OuterXml);
		Assert.Empty(now[2].Elements<Run>());
	}

	/// <summary>A 1 x 1 PNG with a real IHDR (the stamper reads only the header).</summary>
	private static byte[] PngHeader()
	{
		byte[] bytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 30, 0, 0, 0, 10, 8, 6, 0, 0, 0, 0, 0, 0, 0];
		return bytes;
	}
}
