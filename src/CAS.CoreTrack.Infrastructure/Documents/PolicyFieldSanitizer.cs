using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

namespace CAS.CoreTrack.Infrastructure.Documents;

/// <summary>
/// ISS-012 / open question (as), answered by Ralph 2026-12-15: strip at stamping. An ALLOWLIST that fails closed: a Word
/// field (complex or <c>w:fldSimple</c>) stays only when its instruction can be judged and its first word is one of
/// <see cref="AllowedFields"/>; every other field (INCLUDEPICTURE, INCLUDETEXT, INCLUDE, LINK, DDE, DDEAUTO, IMPORT, RD,
/// DATABASE, AUTOTEXT, ADDIN, PRIVATE, MACROBUTTON, EMBED, a formula, an unknown name...) is removed keeping the text it
/// displays.
/// <para>Parts: the main document, headers, footers, footnotes, endnotes and comments, and the same under the glossary
/// document. Field markup is found by namespace and local name over every element, unknown ones included (the SDK reads
/// <c>w:smartTag</c> and everything inside it as unknown elements; math runs can carry <c>w:fldChar</c> too). A field
/// never crosses a story: the part, each text box, footnote, endnote, comment and glossary entry.</para>
/// <para><b>The first word.</b> Leading white space and Unicode format characters (U+200B, U+00AD...) are skipped; the
/// word is the letters up to white space, a backslash, a quote or the end; any other character makes it no name. The
/// instruction is the field's own <c>w:instrText</c>/<c>w:delInstrText</c> plus any <c>w:t</c>/<c>w:delText</c> between
/// its begin and separate (tabs and breaks read as spaces); nested fields' instructions and results are not part of it.
/// Tracked changes give up to three readings: everything, without <c>w:del</c>/<c>w:moveFrom</c> content, and (unless
/// the field's begin is itself inserted) without <c>w:ins</c>/<c>w:moveTo</c> content. Every reading must give an
/// allowed word.</para>
/// <para><b>Cannot be judged = stripped.</b> Between begin and separate, anything other than runs, run properties,
/// <c>w:fldChar</c>, instruction text, plain text, tabs and breaks, tracked-change wrappers and content-free markers
/// (bookmarks, proofing marks, comment and permission ranges, rendered page breaks): for example
/// <c>mc:AlternateContent</c>, a smart tag, content control, custom XML, hyperlink, paragraph, drawing or math run. Also
/// a nested field (complex or simple) that starts before the first word is complete; a begin, separate or end inside
/// <c>mc:AlternateContent</c>, <c>w:del</c> or <c>w:moveFrom</c>; an unknown or missing <c>w:fldCharType</c>, a second
/// separate or instruction text inside the field's result. A field never closed in its story loses its begin,
/// instruction and separate only.</para>
/// <para><b>Removal.</b> A stripped complex field loses everything from its begin to its separate (or end), its end and
/// the stray markup it owns; its result stays. A stripped <c>w:fldSimple</c> is replaced by its children without
/// <c>w:fldData</c>. Runs left empty are dropped. Instruction text outside any field is removed; an end or separate with
/// no open field is left. An <c>mc:AlternateContent</c> left without any Choice becomes its Fallback's content (or goes
/// when it has none). The fields that stay lose <c>w:dirty</c> and their form-field <c>w:entryMacro</c> and
/// <c>w:exitMacro</c>. The settings lose <c>w:updateFields</c> and <c>w:mailMerge</c> wherever they are. Embedded objects
/// and their parts are untouched.</para>
/// <para><b>Linear time.</b> One iterative walk (first child / next sibling, no list indexers); removals are marked as
/// ranges of the walk order and applied once per parent (remove all children, append the survivors). The settings and
/// form-field cleanups rebuild each parent once too.</para>
/// </summary>
internal static class PolicyFieldSanitizer
{
	private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
	private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

	/// <summary>ISS-012 controller ruling: the field names a policy copy may keep (MACROBUTTON is deliberately absent).</summary>
	internal static readonly IReadOnlySet<string> AllowedFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"PAGE", "NUMPAGES", "SECTIONPAGES", "SECTION", "DATE", "TIME", "CREATEDATE", "SAVEDATE", "PRINTDATE",
		"TOC", "TOA", "TC", "TA", "XE", "INDEX", "HYPERLINK", "REF", "PAGEREF", "NOTEREF", "SEQ", "STYLEREF",
		"SYMBOL", "EQ", "FORMTEXT", "FORMCHECKBOX", "FORMDROPDOWN", "MERGEFIELD", "AUTHOR", "TITLE", "SUBJECT",
		"KEYWORDS", "COMMENTS", "LASTSAVEDBY", "NUMWORDS", "NUMCHARS", "FILENAME", "DOCPROPERTY", "IF", "COMPARE",
		"QUOTE", "LISTNUM", "ADVANCE", "BARCODE", "DISPLAYBARCODE", "GOTOBUTTON",
	};

	/// <summary>No field name is longer; a longer run of letters is no name.</summary>
	private const int MaxNameLength = 32;

	/// <summary>Strips every part with text and the settings; true when anything changed. Each changed part is saved.</summary>
	public static bool Sanitize(WordprocessingDocument document)
	{
		if (document.MainDocumentPart is not { } main) return false;

		// M3: the glossary (building blocks) is sanitised like the document.
		var containers = new List<OpenXmlPart> { main };
		if (main.GlossaryDocumentPart is { } glossary) containers.Add(glossary);

		var changed = false;
		foreach (var part in TextParts(containers))
		{
			if (part.RootElement is not { } root || !Sanitize(root)) continue;
			root.Save();
			changed = true;
		}

		foreach (var settings in containers.SelectMany(c => c.GetPartsOfType<DocumentSettingsPart>()).ToList())
			changed |= CleanSettings(settings);

		return changed;
	}

	private static IEnumerable<OpenXmlPart> TextParts(List<OpenXmlPart> containers)
	{
		var seen = new HashSet<OpenXmlPart>(ReferenceEqualityComparer.Instance);
		foreach (var container in containers)
		{
			List<OpenXmlPart> parts =
			[
				container,
				.. container.GetPartsOfType<HeaderPart>(),
				.. container.GetPartsOfType<FooterPart>(),
				.. container.GetPartsOfType<FootnotesPart>(),
				.. container.GetPartsOfType<EndnotesPart>(),
				.. container.GetPartsOfType<WordprocessingCommentsPart>(),
			];
			foreach (var part in parts)
				if (seen.Add(part)) yield return part;
		}
	}

	/// <summary>I3/I5: <c>w:updateFields</c> (update every field on open) and <c>w:mailMerge</c> (a data query on open).</summary>
	private static bool CleanSettings(DocumentSettingsPart part)
	{
		if (part.RootElement is not { } root) return false;

		var doomed = root.Descendants().Where(e => e.NamespaceUri == W && e.LocalName is "updateFields" or "mailMerge")
			.ToHashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
		if (doomed.Count == 0) return false;

		// N1: one rebuild per parent (removing them one by one is quadratic on a hostile settings part).
		var parents = new HashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
		foreach (var element in doomed)
			if (element.Parent is { } parent && parents.Add(parent))
				Rebuild(parent, doomed, NoReplacements);

		root.Save();
		return true;
	}

	private static readonly IReadOnlySet<OpenXmlElement> NoElements = new HashSet<OpenXmlElement>();
	private static readonly IReadOnlyDictionary<OpenXmlElement, OpenXmlElement?> NoReplacements =
		new Dictionary<OpenXmlElement, OpenXmlElement?>();

	/// <summary>Strips the fields under <paramref name="root"/>; true when anything changed.</summary>
	internal static bool Sanitize(OpenXmlElement root) => new Pass().Run(root);

	/// <summary>
	/// The first word of an instruction (see the class summary): the word, "" when the instruction has no name, or null
	/// when a nested field starts before the word is complete.
	/// </summary>
	private static string? FirstWord(IEnumerable<Piece> pieces)
	{
		var word = new StringBuilder();
		foreach (var piece in pieces)
		{
			if (piece.Text is null) return null; // a nested field before the name was complete

			foreach (var c in piece.Text)
			{
				if (word.Length == 0)
				{
					// M2: white space and format characters (zero-width space, soft hyphen...) before the name.
					if (char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;
					if (!char.IsLetter(c)) return string.Empty;
					word.Append(c);
				}
				else if (char.IsLetter(c))
				{
					if (word.Length == MaxNameLength) return string.Empty;
					word.Append(c);
				}
				else
				{
					return char.IsWhiteSpace(c) || c is '\\' or '"' ? word.ToString() : string.Empty;
				}
			}
		}

		return word.ToString();
	}

	private static bool Allowed(string? word) => word is not null && AllowedFields.Contains(word);

	/// <summary>A w: attribute's text, null when absent (never the typed value: an unknown enum text must not throw, I4).</summary>
	private static string? Attribute(OpenXmlElement element, string localName)
	{
		// Known elements: the raw text of the typed attribute (InnerText never parses the enum).
		switch (element, localName)
		{
			case (DocumentFormat.OpenXml.Wordprocessing.FieldChar f, "fldCharType"): return f.FieldCharType?.InnerText;
			case (DocumentFormat.OpenXml.Wordprocessing.FieldChar f, "dirty"): return f.Dirty?.InnerText;
			case (DocumentFormat.OpenXml.Wordprocessing.SimpleField f, "instr"): return f.Instruction?.InnerText;
			case (DocumentFormat.OpenXml.Wordprocessing.SimpleField f, "dirty"): return f.Dirty?.InnerText;
		}

		foreach (var attribute in element.GetAttributes())
			if (attribute.LocalName == localName && attribute.NamespaceUri == W)
				return attribute.Value;
		return null;
	}

	/// <summary>A piece of an instruction; <see cref="Text"/> null marks a nested field.</summary>
	private readonly record struct Piece(string? Text, bool Deleted, bool Inserted)
	{
		public static readonly Piece Nested = new(null, false, false);
	}

	private abstract class Frame;

	private sealed class SimpleFrame : Frame;

	private sealed class ComplexFrame(int begin, bool inserted) : Frame
	{
		public int Begin { get; } = begin;
		public bool Inserted { get; } = inserted;
		public int? Separate { get; set; }
		public bool CannotJudge { get; set; }
		public List<Piece> Pieces { get; } = [];

		/// <summary>Instruction pieces and stray markup in the result: removed with the field.</summary>
		public List<int> Owned { get; } = [];

		public bool InInstruction => Separate is null;

		/// <summary>I2: every reading (all, accepted, and rejected unless the field itself was inserted) is allowed.</summary>
		public bool Keep =>
			!CannotJudge
			&& Allowed(FirstWord(Pieces))
			&& Allowed(FirstWord(Pieces.Where(p => !p.Deleted)))
			&& (Inserted || Allowed(FirstWord(Pieces.Where(p => !p.Inserted))));
	}

	/// <summary>One walk over a part's tree, then the marks applied.</summary>
	private sealed class Pass
	{
		private readonly List<OpenXmlElement> _elements = [];
		private readonly List<int> _parent = [];
		private readonly List<int> _last = [];
		private readonly List<(int From, int To)> _ranges = [];
		private readonly List<int> _unwrap = [];
		private readonly List<int> _markers = [];
		private readonly Stack<List<Frame>> _stories = new();

		private struct Node
		{
			public int Index;
			public bool Deleted, Inserted, InAlternate, Skip, Story;
			public SimpleFrame? Simple;
		}

		public bool Run(OpenXmlElement root)
		{
			Walk(root);
			return (_ranges.Count > 0 || _unwrap.Count > 0 || _markers.Count > 0) && Apply();
		}

		private List<Frame> Current => _stories.Peek();

		// ---- the walk ----

		/// <summary>Pre-order, iterative (first child / next sibling): no recursion, no list indexers.</summary>
		private void Walk(OpenXmlElement root)
		{
			_stories.Push([]);
			var path = new List<Node>();
			OpenXmlElement? element = root;
			while (element is not null)
			{
				path.Add(Enter(element, path.Count > 0 ? path[^1] : default));
				if (element.FirstChild is { } child)
				{
					element = child;
					continue;
				}

				element = null;
				while (path.Count > 0)
				{
					var done = path[^1];
					path.RemoveAt(path.Count - 1);
					Exit(done);
					if (path.Count == 0) break;
					if (_elements[done.Index].NextSibling() is { } next)
					{
						element = next;
						break;
					}
				}
			}

			foreach (var frame in _stories.Pop()) Unclosed(frame);
		}

		private Node Enter(OpenXmlElement element, Node parent)
		{
			var index = _elements.Count;
			_elements.Add(element);
			_parent.Add(index == 0 ? -1 : parent.Index);
			_last.Add(index);

			var node = new Node
			{
				Index = index,
				Deleted = parent.Deleted,
				Inserted = parent.Inserted,
				InAlternate = parent.InAlternate,
				Skip = parent.Skip,
			};
			if (node.Skip) return node;

			var top = Current.Count > 0 ? Current[^1] as ComplexFrame : null;
			var instruction = top is { InInstruction: true };
			var name = element.LocalName;

			if (element.NamespaceUri != W)
			{
				// C1/M1: mc:AlternateContent, math runs, w14/wps content, unknown namespaces cannot carry a judged instruction.
				if (instruction) top!.CannotJudge = true;
				if (element.NamespaceUri == Mc && name == "AlternateContent") node.InAlternate = true;
				return node;
			}

			switch (name)
			{
				case "fldChar":
					node.Skip = true;
					_markers.Add(index);
					FieldChar(index, node, Attribute(element, "fldCharType"), top);
					break;

				case "instrText" or "delInstrText":
					node.Skip = true;
					if (instruction)
					{
						top!.Pieces.Add(new Piece(element.InnerText, node.Deleted || name == "delInstrText", node.Inserted));
						top.Owned.Add(index);
					}
					else if (top is not null)
					{
						// Instruction text inside the result: the field cannot be judged.
						top.CannotJudge = true;
						top.Owned.Add(index);
					}
					else
					{
						// Instruction text with no field: never shown, removed.
						_ranges.Add((index, index));
					}

					break;

				case "t" or "delText":
					// I1: text between begin and separate is read as part of the instruction.
					if (instruction)
					{
						top!.Pieces.Add(new Piece(element.InnerText, node.Deleted || name == "delText", node.Inserted));
						top.Owned.Add(index);
					}

					break;

				case "tab" or "br" or "cr":
					if (instruction) top!.Pieces.Add(new Piece(" ", node.Deleted, node.Inserted));
					break;

				case "fldSimple":
					_markers.Add(index);
					if (instruction) top!.Pieces.Add(Piece.Nested);
					node.Simple = new SimpleFrame();
					Current.Add(node.Simple);
					if (!Allowed(FirstWord([new Piece(Attribute(element, "instr") ?? string.Empty, false, false)])))
						_unwrap.Add(index);
					break;

				case "rPr":
					node.Skip = true;
					break;

				case "del" or "moveFrom":
					node.Deleted = true;
					break;

				case "ins" or "moveTo":
					node.Inserted = true;
					break;

				case "r" or "proofErr" or "bookmarkStart" or "bookmarkEnd" or "commentRangeStart" or "commentRangeEnd"
					or "permStart" or "permEnd" or "lastRenderedPageBreak":
					break;

				default:
					// C2: smart tags, content controls, custom XML, hyperlinks, paragraphs, drawings...
					if (instruction) top!.CannotJudge = true;
					break;
			}

			// A new story starts after its own element was judged in the enclosing one.
			if (name is "txbxContent" or "footnote" or "endnote" or "comment" or "docPart")
			{
				node.Story = true;
				_stories.Push([]);
			}

			return node;
		}

		private void FieldChar(int index, Node node, string? type, ComplexFrame? top)
		{
			// C1/I2: a begin, separate or end in alternate content or deleted content cannot be judged.
			var misplaced = node.InAlternate || node.Deleted;
			switch (type)
			{
				case "begin":
					if (top is { InInstruction: true }) top.Pieces.Add(Piece.Nested);
					Current.Add(new ComplexFrame(index, node.Inserted) { CannotJudge = misplaced });
					break;

				case "separate" when top is not null:
					if (top.InInstruction)
					{
						top.Separate = index;
						top.CannotJudge |= misplaced;
					}
					else
					{
						top.CannotJudge = true;
						top.Owned.Add(index);
					}

					break;

				case "end" when top is not null:
					Current.RemoveAt(Current.Count - 1);
					top.CannotJudge |= misplaced;
					if (!top.Keep)
					{
						_ranges.Add((top.Begin, top.Separate ?? index));
						_ranges.Add((index, index));
						foreach (var owned in top.Owned) _ranges.Add((owned, owned));
					}

					break;

				case "separate" or "end":
					// No open complex field: left as it is.
					break;

				default:
					// I4: an unknown or missing type. Inside a field it cannot be judged; alone it is left.
					if (top is not null)
					{
						top.CannotJudge = true;
						top.Owned.Add(index);
					}

					break;
			}
		}

		private void Exit(Node node)
		{
			_last[node.Index] = _elements.Count - 1;

			if (node.Simple is { } simple)
			{
				// Complex fields opened inside the simple field's content and never closed there.
				var frames = Current;
				while (frames.Count > 0)
				{
					var frame = frames[^1];
					frames.RemoveAt(frames.Count - 1);
					if (ReferenceEquals(frame, simple)) break;
					Unclosed(frame);
				}
			}

			if (node.Story)
				foreach (var frame in _stories.Pop())
					Unclosed(frame);
		}

		/// <summary>Never closed: it loses its begin, instruction and separate (fail-closed, whatever its name).</summary>
		private void Unclosed(Frame frame)
		{
			if (frame is not ComplexFrame complex) return;
			_ranges.Add((complex.Begin, complex.Begin));
			if (complex.Separate is { } separate) _ranges.Add((separate, separate));
			foreach (var owned in complex.Owned) _ranges.Add((owned, owned));
		}

		// ---- applying the marks ----

		private bool Apply()
		{
			var count = _elements.Count;

			// Covered = inside some range; removable = the element's whole subtree is covered. A range ends with its last
			// element's subtree (a begin's w:fldData, a separate's children).
			var diff = new int[count + 1];
			foreach (var (from, to) in _ranges)
			{
				diff[from]++;
				diff[_last[to] + 1]--;
			}

			var covered = new int[count + 1];
			var open = 0;
			for (var i = 0; i < count; i++)
			{
				open += diff[i];
				covered[i + 1] = covered[i] + (open > 0 ? 1 : 0);
			}

			bool Removable(int i) => i >= 0 && covered[_last[i] + 1] - covered[i] == _last[i] - i + 1;

			var removed = new HashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
			var replaced = new Dictionary<OpenXmlElement, OpenXmlElement?>(ReferenceEqualityComparer.Instance);
			var parents = new List<OpenXmlElement>();
			var touched = new HashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);

			for (var i = 0; i < count; i++)
			{
				if (!Removable(i) || Removable(_parent[i])) continue;
				removed.Add(_elements[i]);
				if (touched.Add(_elements[_parent[i]])) parents.Add(_elements[_parent[i]]);
			}

			// A stripped w:fldSimple is replaced by its own children.
			foreach (var i in _unwrap)
				if (!Removable(i))
					replaced[_elements[i]] = _elements[i];

			foreach (var element in replaced.Keys)
				if (element.Parent is { } parent && touched.Add(parent))
					parents.Add(parent);

			var changed = removed.Count > 0 || replaced.Count > 0;

			// A parent inside a replaced field is rebuilt as part of that field's own parent.
			var rebuilt = new List<OpenXmlElement>();
			foreach (var parent in parents)
			{
				if (replaced.ContainsKey(parent)) continue;
				Rebuild(parent, removed, replaced);
				rebuilt.Add(parent);
			}

			// N3: an mc:AlternateContent that lost every Choice becomes its Fallback's content (or goes).
			var alternates = new Dictionary<OpenXmlElement, OpenXmlElement?>(ReferenceEqualityComparer.Instance);
			foreach (var parent in rebuilt)
				if (IsAlternateContent(parent) && parent.Parent is not null && !HasChild(parent, Mc, "Choice"))
					alternates[parent] = FirstChild(parent, Mc, "Fallback");
			if (alternates.Count > 0)
			{
				var holders = new HashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
				foreach (var alternate in alternates.Keys)
					if (alternate.Parent is { } holder && holders.Add(holder))
					{
						Rebuild(holder, NoElements, alternates);
						rebuilt.Add(holder);
					}
			}

			// Runs the stripping emptied go, once per parent again.
			var emptied = rebuilt.Where(p => p.LocalName == "r" && p.Parent is not null && OnlyProperties(p))
				.ToHashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
			if (emptied.Count > 0)
			{
				var holders = new HashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
				foreach (var run in emptied)
					if (run.Parent is { } holder && holders.Add(holder))
						Rebuild(holder, emptied, NoReplacements);
			}

			foreach (var i in _markers)
			{
				var element = _elements[i];
				if (Removable(i) || replaced.ContainsKey(element)) continue;

				// I5: the fields that stay are not marked for update.
				if (Attribute(element, "dirty") is not null)
				{
					element.RemoveAttribute("dirty", W);
					changed = true;
				}

				// N2: nor do their form-field data name a macro to run on entry or exit.
				if (FirstChild(element, W, "ffData") is { } formData)
					changed |= RemoveChildren(formData, c => c.NamespaceUri == W && c.LocalName is "entryMacro" or "exitMacro");
			}

			return changed;
		}

		private static bool IsAlternateContent(OpenXmlElement element) =>
			element.NamespaceUri == Mc && element.LocalName == "AlternateContent";

		private static bool OnlyProperties(OpenXmlElement run)
		{
			for (var child = run.FirstChild; child is not null; child = child.NextSibling())
				if (child.LocalName != "rPr") return false;
			return true;
		}
	}

	// ---- linear tree edits ----

	private static bool HasChild(OpenXmlElement parent, string ns, string localName) => FirstChild(parent, ns, localName) is not null;

	private static OpenXmlElement? FirstChild(OpenXmlElement parent, string ns, string localName)
	{
		for (var child = parent.FirstChild; child is not null; child = child.NextSibling())
			if (child.NamespaceUri == ns && child.LocalName == localName)
				return child;
		return null;
	}

	/// <summary>Removes the matching children with one rebuild of <paramref name="parent"/>; true when any matched.</summary>
	private static bool RemoveChildren(OpenXmlElement parent, Func<OpenXmlElement, bool> match)
	{
		var doomed = new HashSet<OpenXmlElement>(ReferenceEqualityComparer.Instance);
		for (var child = parent.FirstChild; child is not null; child = child.NextSibling())
			if (match(child)) doomed.Add(child);
		if (doomed.Count == 0) return false;
		Rebuild(parent, doomed, NoReplacements);
		return true;
	}

	/// <summary>
	/// Rebuilds <paramref name="parent"/>'s children once (C3/N1: never one removal at a time on a long sibling list):
	/// removed children go; a replaced child is swapped for the children of its replacement source (a stripped
	/// <c>w:fldSimple</c> for its own children without <c>w:fldData</c>, an <c>mc:AlternateContent</c> for its Fallback's),
	/// or dropped when the source is null.
	/// </summary>
	private static void Rebuild(OpenXmlElement parent, IReadOnlySet<OpenXmlElement> removed,
		IReadOnlyDictionary<OpenXmlElement, OpenXmlElement?> replaced)
	{
		var survivors = new List<OpenXmlElement>();
		for (var child = parent.FirstChild; child is not null; child = child.NextSibling())
			Emit(child, survivors, removed, replaced);

		parent.RemoveAllChildren();
		foreach (var survivor in survivors)
		{
			// A child taken from a replacement source is still attached to it: detach that source's children first (once).
			survivor.Parent?.RemoveAllChildren();
			parent.AppendChild(survivor);
		}
	}

	private static void Emit(OpenXmlElement element, List<OpenXmlElement> survivors, IReadOnlySet<OpenXmlElement> removed,
		IReadOnlyDictionary<OpenXmlElement, OpenXmlElement?> replaced)
	{
		if (removed.Contains(element)) return;
		if (!replaced.TryGetValue(element, out var source))
		{
			survivors.Add(element);
			return;
		}

		if (source is null) return;
		for (var child = source.FirstChild; child is not null; child = child.NextSibling())
			if (!(child.NamespaceUri == W && child.LocalName == "fldData"))
				Emit(child, survivors, removed, replaced);
	}
}
