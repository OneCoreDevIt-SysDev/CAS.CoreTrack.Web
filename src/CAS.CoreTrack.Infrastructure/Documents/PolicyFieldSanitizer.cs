using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CAS.CoreTrack.Infrastructure.Documents;

/// <summary>
/// ISS-012 / open question (as), answered by Ralph 2026-12-15: strip at stamping. Removes from a policy copy the Word
/// fields that fetch, include or run something when Word updates them, keeping the text they display.
/// <para>A field is risky when the first word of its instruction, case-insensitive, is one of
/// <see cref="RiskyWords"/>. A complex field (<c>w:fldChar</c> begin, <c>w:instrText</c>..., optional separate, result,
/// end; nested fields allowed, across runs and paragraphs) loses everything from its begin to its separate (its
/// instruction, nested fields in it and <c>w:fldData</c>) and its end; the result stays. With no separate it disappears.
/// A risky <c>w:fldSimple</c> is replaced by its child content (without <c>w:fldData</c>). Runs left empty are dropped.
/// Other fields (PAGE, DATE, TOC, HYPERLINK, MERGEFIELD, EMBED...) are untouched, also when a risky field inside them
/// is stripped. A field whose name is built by a nested field (<c>{ { QUOTE "DDEAUTO" } ... }</c>) cannot be judged
/// before Word updates it and is treated as risky.</para>
/// <para>Malformed sequences never throw: an end or separate with no open field, and instruction text outside a field,
/// are left as they are; a field never closed in its story loses only its own begin, instruction and separate when
/// risky.</para>
/// <para><c>w:updateFields</c> is removed from the settings part. Embedded objects and their parts are untouched.</para>
/// </summary>
internal static class PolicyFieldSanitizer
{
	/// <summary>ISS-012: the field names that fetch, include or run something.</summary>
	internal static readonly IReadOnlySet<string> RiskyWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"INCLUDEPICTURE", "INCLUDETEXT", "INCLUDE", "LINK", "DDE", "DDEAUTO", "IMPORT",
	};

	/// <summary>Strips every part with text and the settings; true when anything changed. Each changed part is saved.</summary>
	public static bool Sanitize(WordprocessingDocument document)
	{
		if (document.MainDocumentPart is not { } main) return false;

		var changed = false;
		foreach (var part in PartsWithText(main))
		{
			if (part.RootElement is not { } root || !Sanitize(root)) continue;
			root.Save();
			changed = true;
		}

		// ISS-012: updateFields makes Word update every field on open.
		if (main.DocumentSettingsPart?.Settings is { } settings)
		{
			var update = settings.Elements<UpdateFieldsOnOpen>().ToList();
			if (update.Count > 0)
			{
				foreach (var element in update) element.Remove();
				settings.Save();
				changed = true;
			}
		}

		return changed;
	}

	/// <summary>The body, headers, footers, footnotes, endnotes and comments.</summary>
	private static IEnumerable<OpenXmlPart> PartsWithText(MainDocumentPart main)
	{
		yield return main;
		foreach (var header in main.HeaderParts) yield return header;
		foreach (var footer in main.FooterParts) yield return footer;
		if (main.FootnotesPart is { } footnotes) yield return footnotes;
		if (main.EndnotesPart is { } endnotes) yield return endnotes;
		if (main.WordprocessingCommentsPart is { } comments) yield return comments;
	}

	/// <summary>Strips the fields under <paramref name="root"/>; true when anything changed.</summary>
	internal static bool Sanitize(OpenXmlElement root)
	{
		var changed = false;
		if (root.Descendants<FieldChar>().Any()) changed |= StripComplexFields(root);
		if (root.Descendants<SimpleField>().Any()) changed |= StripSimpleFields(root);
		return changed;
	}

	/// <summary>
	/// The first word of an instruction: leading white space skipped, then the letters (field names are letters only, and
	/// Word reads <c>INCLUDETEXT"x"</c> as INCLUDETEXT).
	/// </summary>
	internal static bool IsRisky(string? instruction)
	{
		if (string.IsNullOrEmpty(instruction)) return false;

		var span = instruction.AsSpan().TrimStart();
		var length = 0;
		while (length < span.Length && char.IsLetter(span[length])) length++;
		if (length == 0) return false;

		return RiskyWords.Contains(span[..length].ToString());
	}

	// ---- simple fields ----

	private static bool StripSimpleFields(OpenXmlElement root)
	{
		var changed = false;
		// Document order; an inner w:fldSimple moved out of a stripped outer one is still attached when its turn comes.
		foreach (var field in root.Descendants<SimpleField>().ToList())
		{
			if (field.Parent is null || !IsRisky(field.Instruction?.Value)) continue;

			foreach (var child in field.ChildElements.ToList())
			{
				child.Remove();
				if (child is not FieldData) field.InsertBeforeSelf(child);
			}

			field.Remove();
			changed = true;
		}

		return changed;
	}

	// ---- complex fields ----

	private sealed class Frame(int begin)
	{
		public int Begin { get; } = begin;
		public int? Separate { get; set; }
		public List<int> Instructions { get; } = [];
		public System.Text.StringBuilder Instruction { get; } = new();

		/// <summary>A nested field started before the instruction had a word: the name is built at update time.</summary>
		public bool NameFromField { get; set; }

		public bool InInstruction => Separate is null;

		public bool Risky => NameFromField || IsRisky(Instruction.ToString());
	}

	private static bool StripComplexFields(OpenXmlElement root)
	{
		var remove = new List<OpenXmlElement>();
		foreach (var items in Stories(root))
			Mark(items, remove);

		if (remove.Count == 0) return false;

		var runs = new HashSet<Run>(ReferenceEqualityComparer.Instance);
		foreach (var item in remove)
		{
			if (item.Parent is Run run) runs.Add(run);
			item.Remove();
		}

		// Runs the stripping emptied (nothing left but their properties) go; runs that were already empty stay.
		foreach (var run in runs)
			if (run.Parent is not null && run.ChildElements.All(c => c is RunProperties))
				run.Remove();

		return true;
	}

	/// <summary>Marks what a story's risky fields lose: begin to separate (or end) inclusive, and the end.</summary>
	private static void Mark(List<OpenXmlElement> items, List<OpenXmlElement> remove)
	{
		var drop = new bool[items.Count];
		var open = new Stack<Frame>();

		for (var i = 0; i < items.Count; i++)
		{
			switch (items[i])
			{
				case FieldChar fieldChar when fieldChar.FieldCharType?.Value == FieldCharValues.Begin:
					if (open.TryPeek(out var outer) && outer.InInstruction && string.IsNullOrWhiteSpace(outer.Instruction.ToString()))
						outer.NameFromField = true;
					open.Push(new Frame(i));
					break;

				case FieldChar fieldChar when fieldChar.FieldCharType?.Value == FieldCharValues.Separate:
					// A separate with no open field, or a second one, is left as it is.
					if (open.TryPeek(out var current) && current.InInstruction) current.Separate = i;
					break;

				case FieldChar fieldChar when fieldChar.FieldCharType?.Value == FieldCharValues.End:
					// An end with no open field is left as it is.
					if (!open.TryPop(out var closed)) break;
					if (closed.Risky)
					{
						var last = closed.Separate ?? i;
						for (var j = closed.Begin; j <= last; j++) drop[j] = true;
						drop[i] = true;
					}

					break;

				case FieldCode or DeletedFieldCode:
					// Instruction text outside any field's instruction is left as it is.
					if (open.TryPeek(out var owner) && owner.InInstruction)
					{
						owner.Instruction.Append(items[i].InnerText);
						owner.Instructions.Add(i);
					}

					break;
			}
		}

		// Never closed in this story: a risky one loses only its own begin, instruction and separate.
		foreach (var unclosed in open)
		{
			if (!unclosed.Risky) continue;
			drop[unclosed.Begin] = true;
			foreach (var j in unclosed.Instructions) drop[j] = true;
			if (unclosed.Separate is { } separate) drop[separate] = true;
		}

		for (var i = 0; i < items.Count; i++)
			if (drop[i]) remove.Add(items[i]);
	}

	/// <summary>
	/// The run content (every child of a <c>w:r</c> but its properties) in document order, per story: the part itself,
	/// and each text box, footnote, endnote and comment, since a field never crosses a story.
	/// </summary>
	private static IEnumerable<List<OpenXmlElement>> Stories(OpenXmlElement root)
	{
		var stories = new Dictionary<OpenXmlElement, List<OpenXmlElement>>(ReferenceEqualityComparer.Instance);
		var order = new List<List<OpenXmlElement>>();

		// Iterative pre-order walk (the inspector bounds depth; no recursion either way).
		var pending = new Stack<(OpenXmlElement Element, OpenXmlElement Story)>();
		pending.Push((root, root));
		while (pending.Count > 0)
		{
			var (element, story) = pending.Pop();
			if (element is TextBoxContent or Footnote or Endnote or Comment) story = element;

			if (element.Parent is Run && element is not RunProperties)
			{
				if (!stories.TryGetValue(story, out var items))
				{
					items = [];
					stories[story] = items;
					order.Add(items);
				}

				items.Add(element);
			}

			var children = element.ChildElements;
			for (var c = children.Count - 1; c >= 0; c--)
				pending.Push((children[c], story));
		}

		return order;
	}
}
