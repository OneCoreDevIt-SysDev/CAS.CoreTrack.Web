using System.Diagnostics;
using System.Text;
using DocumentFormat.OpenXml;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Infrastructure.Documents;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using WText = DocumentFormat.OpenXml.Wordprocessing.Text;

namespace CAS.CoreTrack.Application.Tests.Documents;

/// <summary>
/// ISS-012 review (Request Changes on fd717d6), BR-POL-003: the sanitizer is an allowlist and fails closed. Each finding's
/// failing input is pinned here as raw WordprocessingML (so the shapes the SDK reads as unknown elements stay unknown),
/// stamped by the real <see cref="OpenXmlPolicyDocumentStamper"/> and searched as raw XML.
/// </summary>
public sealed class PolicyFieldSanitizerReviewTests
{
	private static readonly OpenXmlPolicyDocumentStamper Stamper = new();
	private static readonly PolicyStampModel NoFills = new([], []);

	private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
	private const string W14 = "http://schemas.microsoft.com/office/word/2010/wordml";
	private const string MathNs = "http://schemas.openxmlformats.org/officeDocument/2006/math";
	private const string Dde = " DDEAUTO c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\" ";
	private const string Change = " w:id=\"9\" w:author=\"QA\" w:date=\"2026-12-15T00:00:00Z\"";

	private static string B(string extra = "") => $"<w:r><w:fldChar w:fldCharType=\"begin\"{extra}/></w:r>";
	private static string S => "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>";
	private static string E => "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
	private static string I(string code) => $"<w:r><w:instrText xml:space=\"preserve\">{code}</w:instrText></w:r>";
	private static string T(string text) => $"<w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r>";
	private static string Field(string code, string result = "Shown") => B() + I(code) + S + T(result) + E;
	private static string P(string content) => $"<w:p>{content}</w:p>";

	private static string AcOpen => $"<mc:AlternateContent xmlns:mc=\"{Mc}\" xmlns:w14=\"{W14}\">";

	private static async Task<string> StampXml(string body, string? settings = null) =>
		PolicyPackages.TextOf(await Stamper.StampAsync(new MemoryStream(Package(body, settings)), NoFills));

	/// <summary>A raw package with <paramref name="body"/> and, when given, a settings part.</summary>
	internal static byte[] Package(string body, string? settings = null) =>
		settings is null
			? PolicyPackages.Minimal(body: body)
			: PolicyPackages.Minimal(body: body,
				documentRelationships: "<Relationship Id=\"rSet\" Type=\"" + PolicyPackages.RelationshipNs + "settings\" Target=\"settings.xml\"/>",
				extra: new Dictionary<string, byte[]> { ["word/settings.xml"] = PolicyPackages.Utf8(settings) },
				extraContentTypes: "<Override PartName=\"/word/settings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml\"/>");

	private static void Stripped(string xml, string kept = "Shown")
	{
		Assert.DoesNotContain("DDEAUTO", xml, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("cmd.exe", xml, StringComparison.OrdinalIgnoreCase);
		Assert.Contains(kept, xml);
	}

	// ---- C1: mc:AlternateContent ----

	public static readonly TheoryData<string> AlternateContent = new(
	[
		// (a) in-run: Choice w14 DDEAUTO, Fallback PAGE.
		P(B() + $"<w:r>{AcOpen}<mc:Choice Requires=\"w14\"><w:instrText>{Dde}</w:instrText></mc:Choice>"
			+ "<mc:Fallback><w:instrText> PAGE </w:instrText></mc:Fallback></mc:AlternateContent></w:r>" + S + T("Shown") + E),
		// (b) a Fallback PAGE before the DDEAUTO instruction.
		P(B() + AcOpen + "<mc:Choice Requires=\"w14\">" + I(" ") + "</mc:Choice><mc:Fallback>" + I(" PAGE ")
			+ "</mc:Fallback></mc:AlternateContent>" + I(Dde) + S + T("Shown") + E),
		// (b2) the begin itself inside the alternate content.
		P(AcOpen + "<mc:Choice Requires=\"w14\">" + B() + "</mc:Choice><mc:Fallback>" + B() + I(" PAGE ")
			+ "</mc:Fallback></mc:AlternateContent>" + I(Dde) + S + T("Shown") + E),
		// (c) as (b) with a separate in the Fallback.
		P(B() + AcOpen + "<mc:Choice Requires=\"w14\">" + I(" ") + "</mc:Choice><mc:Fallback>" + I(" PAGE ") + S + T("Fallback")
			+ "</mc:Fallback></mc:AlternateContent>" + I(Dde) + S + T("Shown") + E),
	]);

	[Theory]
	[MemberData(nameof(AlternateContent))]
	public async Task BR_POL_003_C1_fields_through_alternate_content_are_stripped(string body) =>
		Stripped(await StampXml(body));

	// ---- C2: smartTag (unknown to the SDK), sdt, customXml; M1: math runs ----

	private static string SmartTag(string content) => $"<w:smartTag w:uri=\"urn:schemas-microsoft-com:office:smarttags\" w:element=\"place\">{content}</w:smartTag>";

	public static readonly TheoryData<string> Wrapped = new(
	[
		P(SmartTag(Field(Dde))),
		P("<w:sdt><w:sdtContent>" + SmartTag(Field(Dde)) + "</w:sdtContent></w:sdt>"),
		P("<w:customXml w:element=\"x\">" + SmartTag(Field(Dde)) + "</w:customXml>"),
		P(B() + SmartTag(I(Dde)) + S + T("Shown") + E),
		P(SmartTag(B() + SmartTag(I(Dde)) + S) + T("Shown") + E),
		P("<w:sdt><w:sdtContent>" + Field(Dde) + "</w:sdtContent></w:sdt>"),
		P($"<w:ins{Change}>" + Field(Dde) + "</w:ins>"),
		P($"<w:del{Change}><w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:delInstrText>{Dde}</w:delInstrText></w:r>"
			+ "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:delText>Shown</w:delText></w:r>"
			+ "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r></w:del>"),
		P($"<w:moveFrom{Change}>" + Field(Dde) + "</w:moveFrom>"),
		P($"<w:moveTo{Change}>" + Field(Dde) + "</w:moveTo>"),
		P($"<m:oMath xmlns:m=\"{MathNs}\"><m:r><w:fldChar w:fldCharType=\"begin\"/></m:r><m:r><w:instrText>{Dde}</w:instrText></m:r>"
			+ "<m:r><w:fldChar w:fldCharType=\"separate\"/></m:r><m:r><m:t>Shown</m:t></m:r><m:r><w:fldChar w:fldCharType=\"end\"/></m:r></m:oMath>"),
		P($"<m:oMath xmlns:m=\"{MathNs}\"><m:r><w:fldChar w:fldCharType=\"begin\"/><w:instrText>{Dde}</w:instrText>"
			+ "<w:fldChar w:fldCharType=\"separate\"/><m:t>Shown</m:t><w:fldChar w:fldCharType=\"end\"/></m:r></m:oMath>"),
		P($"<w:fldSimple w:instr=\"{Dde.Replace("\"", "&quot;")}\">" + T("Shown") + "</w:fldSimple>"),
		P(SmartTag($"<w:fldSimple w:instr=\"{Dde.Replace("\"", "&quot;")}\">" + T("Shown") + "</w:fldSimple>")),
	]);

	[Theory]
	[MemberData(nameof(Wrapped))]
	public async Task BR_POL_003_C2_M1_fields_inside_smartTag_sdt_customXml_tracked_changes_and_math_are_stripped(string body) =>
		Stripped(await StampXml(body));

	[Fact]
	public async Task BR_POL_003_C2_a_whole_PAGE_field_inside_a_wrapper_is_kept_and_one_split_by_a_wrapper_is_not()
	{
		var kept = await StampXml(P(SmartTag(Field(" PAGE ", "1"))) + P("<w:sdt><w:sdtContent>" + Field(" PAGE ", "2") + "</w:sdtContent></w:sdt>")
			+ P($"<w:ins{Change}>" + Field(" PAGE ", "3") + "</w:ins>"));
		Assert.Equal(3, Count(kept, " PAGE "));

		var split = await StampXml(P(B() + SmartTag(I(" PAGE ")) + S + T("Shown") + E));
		Assert.DoesNotContain(" PAGE ", split);
		Assert.DoesNotContain("fldChar", split);
		Assert.Contains("Shown", split);
	}

	// ---- I1: text before the name that is not instrText ----

	public static readonly TheoryData<string> HiddenName = new(
	[
		P(B() + T("DDEAUTO") + I(" c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\" ") + S + T("Shown") + E),
		P(B() + "<w:fldSimple w:instr=\" QUOTE DDEAUTO \">" + T("DDEAUTO") + "</w:fldSimple>"
			+ I(" c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\" ") + S + T("Shown") + E),
		P(B() + I(" DD") + B() + I(" QUOTE \"EAUTO\" ") + S + T("EAUTO") + E
			+ I(" c:\\\\windows\\\\system32\\\\cmd.exe \"/k calc\" ") + S + T("Shown") + E),
	]);

	[Theory]
	[MemberData(nameof(HiddenName))]
	public async Task BR_POL_003_I1_a_name_hidden_in_text_or_built_by_a_nested_field_is_stripped(string body) =>
		Stripped(await StampXml(body));

	[Fact]
	public async Task BR_POL_003_I1_a_name_split_by_a_nested_QUOTE_is_stripped()
	{
		var xml = await StampXml(P(B() + I(" L") + B() + I(" QUOTE \"INK\" ") + S + T("INK") + E
			+ I(" Excel.Sheet.12 \"c:\\\\x.xlsx\" ") + S + T("Shown") + E));

		Assert.DoesNotContain("instrText", xml);
		Assert.DoesNotContain("fldChar", xml);
		Assert.DoesNotContain("x.xlsx", xml);
		Assert.Contains("Shown", xml);
	}

	// ---- I2: tracked changes (both readings) ----

	public static readonly TheoryData<string> Tracked = new(
	[
		P(B() + $"<w:del{Change}><w:r><w:delInstrText> PAGE </w:delInstrText></w:r></w:del>" + I(Dde) + S + T("Shown") + E),
		P(B() + I(" PAGE ") + $"<w:del{Change}>" + S + "</w:del>" + I(Dde) + S + T("Shown") + E),
		P(B() + $"<w:ins{Change}>" + I(" PAGE ") + "</w:ins>" + I(Dde) + S + T("Shown") + E),
	]);

	[Theory]
	[MemberData(nameof(Tracked))]
	public async Task BR_POL_003_I2_a_tracked_change_that_hides_the_real_name_is_stripped(string body) =>
		Stripped(await StampXml(body));

	// ---- I3, I5: settings and dirty ----

	[Fact]
	public async Task BR_POL_003_I3_I5_updateFields_anywhere_and_mailMerge_leave_the_settings()
	{
		var settings = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:settings xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:mc=\"{Mc}\" xmlns:w14=\"{W14}\">"
			+ "<w:zoom w:percent=\"100\"/>"
			+ "<mc:AlternateContent><mc:Choice Requires=\"w14\"><w:updateFields w:val=\"true\"/></mc:Choice><mc:Fallback><w:updateFields w:val=\"true\"/></mc:Fallback></mc:AlternateContent>"
			+ "<w:updateFields w:val=\"true\"/>"
			+ "<w:mailMerge><w:mainDocumentType w:val=\"formLetters\"/><w:connectString w:val=\"Provider=Microsoft.ACE.OLEDB.12.0\"/><w:query w:val=\"SELECT * FROM x\"/></w:mailMerge>"
			+ "</w:settings>";

		var xml = await StampXml(P(T("Text")), settings);

		Assert.DoesNotContain("updateFields", xml);
		Assert.DoesNotContain("mailMerge", xml);
		Assert.DoesNotContain("SELECT", xml);
		Assert.Contains("w:zoom", xml);
	}

	[Fact]
	public async Task BR_POL_003_I5_dirty_is_removed_from_the_fields_that_stay()
	{
		var xml = await StampXml(P(B(" w:dirty=\"true\"") + I(" PAGE ") + S + T("1") + E)
			+ P("<w:fldSimple w:instr=\" NUMPAGES \" w:dirty=\"true\">" + T("3") + "</w:fldSimple>"));

		Assert.DoesNotContain("dirty", xml);
		Assert.Contains(" PAGE ", xml);
		Assert.Contains("NUMPAGES", xml);
	}

	[Fact]
	public async Task BR_POL_003_N2_form_field_entry_and_exit_macros_are_removed_from_fields_that_stay()
	{
		var xml = await StampXml(P("<w:r><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:name w:val=\"Text1\"/><w:enabled/>"
			+ "<w:calcOnExit w:val=\"0\"/><w:entryMacro w:val=\"AutoOpen\"/><w:exitMacro w:val=\"EvilExit\"/><w:textInput/>"
			+ "</w:ffData></w:fldChar></w:r>" + I(" FORMTEXT ") + S + T("Shown") + E));

		Assert.DoesNotContain("entryMacro", xml);
		Assert.DoesNotContain("exitMacro", xml);
		Assert.DoesNotContain("AutoOpen", xml);
		Assert.DoesNotContain("EvilExit", xml);
		Assert.Contains(" FORMTEXT ", xml);
		Assert.Contains("w:val=\"Text1\"", xml);
		Assert.Contains("w:textInput", xml);
	}

	[Fact]
	public async Task BR_POL_003_N3_alternate_content_that_lost_every_Choice_becomes_its_Fallback_content()
	{
		var xml = await StampXml(P(B() + AcOpen + "<mc:Choice Requires=\"w14\">" + I(" PAGE ") + "</mc:Choice><mc:Fallback>"
			+ I(" x ") + S + T("fb") + "</mc:Fallback></mc:AlternateContent>" + T("Shown") + E));

		Assert.DoesNotContain("AlternateContent", xml);
		Assert.DoesNotContain("Fallback", xml);
		Assert.DoesNotContain("instrText", xml);
		Assert.DoesNotContain("fldChar", xml);
		Assert.Contains(">fb</w:t>", xml);
		Assert.Contains("Shown", xml);
	}

	// ---- I4: an unknown fldCharType ----

	public static readonly TheoryData<string, bool> Bogus = new()
	{
		{ P(T("a") + "<w:r><w:fldChar w:fldCharType=\"bogus\"/></w:r>" + T("Shown")), true },
		{ P(B() + I(Dde) + "<w:r><w:fldChar w:fldCharType=\"bogus\"/></w:r>" + S + T("Shown") + E), false },
		{ P(B() + I(" PAGE ") + S + T("Shown") + "<w:r><w:fldChar w:fldCharType=\"bogus\"/></w:r>" + E), false },
		{ P(B() + I(" PAGE ") + S + T("Shown") + "<w:r><w:fldChar/></w:r>" + E), false },
	};

	[Theory]
	[MemberData(nameof(Bogus))]
	public async Task BR_POL_003_I4_an_unknown_fldCharType_never_fails_the_copy(string body, bool left)
	{
		var xml = await StampXml(body);

		Stripped(xml);
		if (left) Assert.Contains("bogus", xml);
		else Assert.DoesNotContain("fldChar", xml);
	}

	// ---- M3: the glossary ----

	[Fact]
	public async Task BR_POL_003_M3_fields_in_the_glossary_are_stripped()
	{
		var stream = new MemoryStream();
		using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
		{
			var main = document.AddMainDocumentPart();
			main.Document = new Document(new Body(new Paragraph(new Run(new WText("Body")))));
			var glossary = main.AddNewPart<GlossaryDocumentPart>();
			glossary.GlossaryDocument = new GlossaryDocument(new DocParts(new DocPart(
				new DocPartProperties(new DocPartName { Val = "Block" }),
				new DocPartBody(new Paragraph(
					new Run(new FieldChar { FieldCharType = FieldCharValues.Begin }),
					new Run(new FieldCode(Dde)),
					new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }),
					new Run(new WText("Shown")),
					new Run(new FieldChar { FieldCharType = FieldCharValues.End }))))));
			main.Document.Save();
		}

		Stripped(PolicyPackages.TextOf(await Stamper.StampAsync(new MemoryStream(stream.ToArray()), NoFills)));
	}

	internal static int Count(string text, string part)
	{
		var count = 0;
		for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
			count++;
		return count;
	}
}

/// <summary>ISS-012 C3: the timing tests run alone (no other test class in parallel), so the bound does not flake.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PolicyTimingCollection
{
	public const string Name = "ISS-012 timing";
}

/// <summary>
/// ISS-012 review C3, BR-POL-003: the sanitizer is linear. Through the real stamper (the SDK's own parse is most of the
/// time); the quadratic version took minutes on these inputs.
/// </summary>
[Collection(PolicyTimingCollection.Name)]
public sealed class PolicyFieldSanitizerTimingTests
{
	private static readonly OpenXmlPolicyDocumentStamper Stamper = new();
	private static readonly PolicyStampModel NoFills = new([], []);
	private const long BoundMs = 10_000; // N5: the quadratic versions took minutes; 10 s never flakes

	private static string Field(string code, string result) =>
		"<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
		+ $"<w:r><w:instrText xml:space=\"preserve\">{code}</w:instrText></w:r>"
		+ "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
		+ $"<w:r><w:t xml:space=\"preserve\">{result}</w:t></w:r>"
		+ "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

	[Fact]
	public async Task BR_POL_003_C3_100k_empty_paragraphs_and_one_PAGE_field_stamp_in_linear_time()
	{
		var body = new StringBuilder();
		for (var i = 0; i < 100_000; i++) body.Append("<w:p/>");
		body.Append("<w:p>" + Field(" PAGE ", "1") + "</w:p>");
		var docx = PolicyPackages.Minimal(body: body.ToString());

		var elapsed = await Time(docx, check: xml => Assert.Contains(" PAGE ", xml));

		Assert.True(elapsed < BoundMs, $"took {elapsed} ms");
	}

	[Fact]
	public async Task BR_POL_003_C3_20k_risky_fields_in_one_paragraph_strip_in_linear_time()
	{
		var paragraph = new StringBuilder("<w:p>");
		for (var i = 0; i < 20_000; i++) paragraph.Append(Field(" INCLUDETEXT \"c:\\\\x.docx\" ", "r"));
		paragraph.Append("</w:p>");
		var docx = PolicyPackages.Minimal(body: paragraph.ToString());

		var elapsed = await Time(docx, check: xml =>
		{
			Assert.DoesNotContain("INCLUDETEXT", xml);
			Assert.DoesNotContain("fldChar", xml);
			Assert.Equal(20_000, PolicyFieldSanitizerReviewTests.Count(xml, ">r</w:t>"));
		});

		Assert.True(elapsed < BoundMs, $"took {elapsed} ms");
	}

	[Fact]
	public async Task BR_POL_003_N1_200k_settings_elements_and_200k_updateFields_clean_in_linear_time()
	{
		var settings = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
			+ "<w:settings xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">");
		for (var i = 0; i < 200_000; i++) settings.Append("<w:zoom w:percent=\"100\"/>");
		for (var i = 0; i < 200_000; i++) settings.Append("<w:updateFields w:val=\"true\"/>");
		settings.Append("</w:settings>");
		var docx = PolicyFieldSanitizerReviewTests.Package("<w:p><w:r><w:t>Text</w:t></w:r></w:p>", settings.ToString());

		var elapsed = await Time(docx, check: xml =>
		{
			Assert.DoesNotContain("updateFields", xml);
			Assert.Equal(200_000, PolicyFieldSanitizerReviewTests.Count(xml, "<w:zoom "));
		});

		Assert.True(elapsed < BoundMs, $"took {elapsed} ms");
	}

	private static async Task<long> Time(byte[] docx, Action<string> check)
	{
		await Stamper.StampAsync(new MemoryStream(PolicyPackages.Minimal(body: "<w:p>" + Field(" PAGE ", "1") + "</w:p>")), NoFills); // warm-up (JIT)

		// Best of two after a full collection: the bound is about the algorithm (the quadratic version took minutes),
		// not about a garbage collection left over from the tests before.
		var best = long.MaxValue;
		for (var round = 0; round < 2; round++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			var watch = Stopwatch.StartNew();
			var output = await Stamper.StampAsync(new MemoryStream(docx), NoFills);
			watch.Stop();
			check(PolicyPackages.TextOf(output));
			best = Math.Min(best, watch.ElapsedMilliseconds);
		}

		Console.WriteLine($"ISS-012 C3: {best} ms");
		return best;
	}
}
