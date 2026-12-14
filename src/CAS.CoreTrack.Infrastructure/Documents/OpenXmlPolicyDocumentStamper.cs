using System.Xml;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Images;
using CAS.CoreTrack.Application.Features.Policies;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using Pic = DocumentFormat.OpenXml.Drawing.Pictures;
using SignatureRules = CAS.CoreTrack.Application.Common.Records.SignatureImage;
using Wp = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using WText = DocumentFormat.OpenXml.Wordprocessing.Text;

namespace CAS.CoreTrack.Infrastructure.Documents;

/// <summary>
/// <see cref="IPolicyDocumentStamper"/> with DocumentFormat.OpenXml (Plan 06 ruling R7, BR-POL-003).
/// <para>Works on an in-memory copy of the stored .docx; nothing is written to disk. Body, tables, text boxes,
/// headers, footers, footnotes and endnotes are walked paragraph by paragraph. Word splits typed text into runs
/// (spell check, formatting, edits), so a placeholder is searched in the paragraph's joined text and, when found,
/// the runs are rebuilt around it: the text before and after it stays in its own runs, and the replacement takes
/// the formatting of the run the token started in. The replacement is an inline picture in a 150 x 50 px box (aspect
/// kept), a line break and the caption.</para>
/// <para>Only parts of the kind the input already had are touched; the only thing added is one image part per
/// signature and part. Macros and external relationships are neither created nor executed. Before stamping,
/// <see cref="PolicyFieldSanitizer"/> removes every Word field not on its allowlist or not judgeable (ISS-012), keeping
/// the displayed text.</para>
/// <para>A signature that is not a PNG/JPEG data URL, is over the sibling modules' cap
/// (<see cref="SignatureRules.MaxLength"/> characters, <see cref="SignatureRules.MaxWidth"/> x
/// <see cref="SignatureRules.MaxHeight"/> px) or cannot be read leaves its slot blank, never an error.</para>
/// </summary>
public sealed class OpenXmlPolicyDocumentStamper : IPolicyDocumentStamper
{
	/// <summary>R7 / old CreatePicture(50, 150): the picture box in pixels.</summary>
	internal const int BoxWidthPx = 150;
	internal const int BoxHeightPx = 50;
	private const long EmuPerPx = 9525;

	/// <summary>A character that never occurs in a token: stands for a run that is not plain text (tab, break, picture).</summary>
	private const char Separator = '\u0001';

	public async Task<byte[]> StampAsync(Stream template, PolicyStampModel model, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(model);

		var buffer = new MemoryStream();
		await template.CopyToAsync(buffer, ct);

		try
		{
			// Final fix wave (security audit H2): a part is never read past this many characters. The caller has run
			// IPolicyDocumentInspector first; this is the SDK's own bound on top of it.
			using var document = WordprocessingDocument.Open(buffer, isEditable: true, Settings);
			var main = document.MainDocumentPart;

			// ISS-012 / open question (as): only allowlisted, judgeable fields stay (their displayed result always
			// stays); w:updateFields and w:mailMerge leave the settings. Before stamping.
			PolicyFieldSanitizer.Sanitize(document);

			if (main is not null)
			{
				var context = new StampContext(model, NextDrawingId(main));
				foreach (var part in PartsWithText(main))
				{
					ct.ThrowIfCancellationRequested();
					StampPart(part, context);
				}
			}
		}
		catch (Exception ex) when (ex is OpenXmlPackageException or InvalidDataException or FileFormatException or XmlException)
		{
			// Security audit L1 / 3b corrupt-input ruling: a package the SDK cannot read is the document's problem (409),
			// not a server error. Cancellation and everything else propagate.
			throw new ConflictException(PolicyMessages.CannotDisplay, ex);
		}

		return buffer.ToArray();
	}

	/// <summary>Opening options: <see cref="MaxCharactersInPart"/> characters per part at most.</summary>
	private static readonly OpenSettings Settings = new() { MaxCharactersInPart = MaxCharactersInPart };

	/// <summary>Final fix wave (H2): 50,000,000 characters per part.</summary>
	public const long MaxCharactersInPart = 50_000_000;

	private static IEnumerable<OpenXmlPart> PartsWithText(MainDocumentPart main)
	{
		yield return main;
		foreach (var header in main.HeaderParts) yield return header;
		foreach (var footer in main.FooterParts) yield return footer;
		if (main.FootnotesPart is { } footnotes) yield return footnotes;
		if (main.EndnotesPart is { } endnotes) yield return endnotes;
	}

	private static uint NextDrawingId(MainDocumentPart main)
	{
		uint max = 0;
		foreach (var part in PartsWithText(main))
			if (part.RootElement is { } root)
				foreach (var properties in root.Descendants<Wp.DocProperties>())
					if (properties.Id?.Value is { } id && id > max) max = id;
		return max + 1;
	}

	private static void StampPart(OpenXmlPart part, StampContext context)
	{
		if (part.RootElement is not { } root) return;

		// Materialised first: stamping adds and removes runs under the paragraphs being walked.
		var changed = false;
		foreach (var paragraph in root.Descendants<Paragraph>().ToList())
			changed |= StampParagraph(paragraph, part, context);

		if (changed) root.Save();
	}

	private static bool StampParagraph(Paragraph paragraph, OpenXmlPart part, StampContext context)
	{
		// Cheap pre-check on the joined text before touching the structure.
		var inner = paragraph.InnerText;
		if (inner.Length == 0 || !context.Tokens.Any(t => inner.Contains(t.Placeholder, StringComparison.Ordinal)))
			return false;

		SplitMixedRuns(paragraph);
		var segments = Segments(paragraph);
		var joined = string.Concat(segments.Select(s => s.Value));

		var matches = FindMatches(joined, context.Tokens);
		if (matches.Count == 0) return false;

		// Right to left: a replacement never moves the offsets of the matches still to do.
		for (var i = matches.Count - 1; i >= 0; i--)
			Replace(segments, matches[i], part, context);
		return true;
	}

	/// <summary>
	/// A run holding text plus a tab, break or picture becomes one run per child (same formatting), so that every
	/// segment of the paragraph is either one text element or one non-text element.
	/// </summary>
	private static void SplitMixedRuns(Paragraph paragraph)
	{
		foreach (var run in OwnRuns(paragraph))
		{
			var content = run.ChildElements.Where(c => c is not RunProperties).ToList();
			if (content.Count < 2 || !content.Any(c => c is WText)) continue;

			var last = run;
			foreach (var child in content.Skip(1))
			{
				var next = new Run();
				if (run.RunProperties is { } properties) next.Append(properties.CloneNode(true));
				child.Remove();
				next.Append(child);
				last.InsertAfterSelf(next);
				last = next;
			}
		}
	}

	/// <summary>Runs whose nearest paragraph is this one (a text box inside a run has paragraphs of its own).</summary>
	private static List<Run> OwnRuns(Paragraph paragraph) =>
		paragraph.Descendants<Run>().Where(r => ReferenceEquals(r.Ancestors<Paragraph>().FirstOrDefault(), paragraph)).ToList();

	private static List<Segment> Segments(Paragraph paragraph)
	{
		var segments = new List<Segment>();
		var start = 0;
		foreach (var run in OwnRuns(paragraph))
		{
			var content = run.ChildElements.Where(c => c is not RunProperties).ToList();
			if (content.Count == 0) continue;

			var text = content.Count == 1 ? content[0] as WText : null;
			var value = text?.Text ?? Separator.ToString();
			segments.Add(new Segment(run, text, start, value));
			start += value.Length;
		}

		return segments;
	}

	private static List<Match> FindMatches(string joined, IReadOnlyList<Token> tokens)
	{
		var found = new List<Match>();
		foreach (var token in tokens)
		{
			var from = 0;
			while (from <= joined.Length - token.Placeholder.Length)
			{
				var at = joined.IndexOf(token.Placeholder, from, StringComparison.Ordinal);
				if (at < 0) break;
				found.Add(new Match(at, token.Placeholder.Length, token));
				from = at + token.Placeholder.Length;
			}
		}

		// Longest first at the same place; overlapping leftovers are dropped.
		var ordered = found.OrderBy(m => m.Start).ThenByDescending(m => m.Length).ToList();
		var kept = new List<Match>();
		var end = 0;
		foreach (var match in ordered)
		{
			if (match.Start < end) continue;
			kept.Add(match);
			end = match.Start + match.Length;
		}

		return kept;
	}

	private static void Replace(List<Segment> segments, Match match, OpenXmlPart part, StampContext context)
	{
		var matchEnd = match.Start + match.Length;
		var first = segments.First(s => s.Start <= match.Start && match.Start < s.Start + s.Value.Length);
		var last = segments.First(s => s.Start <= matchEnd - 1 && matchEnd - 1 < s.Start + s.Value.Length);
		var firstIndex = segments.IndexOf(first);
		var lastIndex = segments.IndexOf(last);

		var prefix = first.Text!.Text[..(match.Start - first.Start)];
		var suffix = last.Text!.Text[(matchEnd - last.Start)..];

		// What goes in: picture, line break, caption (only when the slot has a usable signature).
		var replacement = context.Replacement(match.Token, part, first.Run);

		Run anchor = first.Run;
		foreach (var run in replacement)
		{
			anchor.InsertAfterSelf(run);
			anchor = run;
		}

		if (first == last)
		{
			if (suffix.Length > 0)
			{
				var tail = (Run)first.Run.CloneNode(true);
				SetText(tail.GetFirstChild<WText>()!, suffix);
				anchor.InsertAfterSelf(tail);
			}
		}
		else
		{
			SetText(last.Text!, suffix);
		}

		SetText(first.Text!, prefix);

		// Runs the token used up are removed; a run that still carries text stays.
		for (var i = firstIndex + 1; i < lastIndex; i++)
			SetText(segments[i].Text!, string.Empty);

		for (var i = firstIndex; i <= lastIndex; i++)
			if (segments[i].Text!.Text.Length == 0)
				segments[i].Run.Remove();
	}

	private static void SetText(WText text, string value)
	{
		text.Text = value;
		text.Space = SpaceProcessingModeValues.Preserve;
	}

	private sealed record Segment(Run Run, WText? Text, int Start, string Value);

	private sealed record Match(int Start, int Length, Token Token);

	private sealed record Token(string Placeholder, PolicyStampFill? Fill, DecodedImage? Image);

	private sealed record DecodedImage(byte[] Bytes, bool IsPng, int Width, int Height);

	/// <summary>One stamping run: the tokens to look for, each signature decoded once, one image part per part and signature.</summary>
	private sealed class StampContext
	{
		private readonly Dictionary<(OpenXmlPart, string), string> _relationships = [];
		private uint _drawingId;

		public StampContext(PolicyStampModel model, uint firstDrawingId)
		{
			_drawingId = firstDrawingId;

			var tokens = new List<Token>();
			foreach (var fill in model.Fills)
				if (!string.IsNullOrEmpty(fill.Placeholder))
					tokens.Add(new Token(fill.Placeholder, fill, Decode(fill.SignatureDataUrl)));

			foreach (var blank in model.Blanks)
				if (!string.IsNullOrEmpty(blank) && tokens.All(t => t.Placeholder != blank))
					tokens.Add(new Token(blank, null, null));

			Tokens = tokens;
		}

		public IReadOnlyList<Token> Tokens { get; }

		/// <summary>Empty for a blank, or a fill whose signature is not usable.</summary>
		public IReadOnlyList<Run> Replacement(Token token, OpenXmlPart part, Run formatting)
		{
			if (token.Fill is null || token.Image is null) return [];

			var relationshipId = ImageRelationship(part, token);
			var (cx, cy) = Fit(token.Image.Width, token.Image.Height);

			var runs = new List<Run>
			{
				Styled(formatting, new Drawing(Inline(relationshipId, cx, cy))),
				Styled(formatting, new Break()),
			};

			var caption = new WText();
			// Security audit L2: a caption is XML text; characters XML cannot carry are dropped, never a 500.
			SetText(caption, PolicyStampModelBuilder.XmlSafe(token.Fill.Caption ?? string.Empty));
			runs.Add(Styled(formatting, caption));
			return runs;
		}

		private static Run Styled(Run formatting, OpenXmlElement child)
		{
			var run = new Run();
			if (formatting.RunProperties is { } properties) run.Append(properties.CloneNode(true));
			run.Append(child);
			return run;
		}

		private string ImageRelationship(OpenXmlPart part, Token token)
		{
			if (_relationships.TryGetValue((part, token.Placeholder), out var existing)) return existing;

			var image = token.Image!;
			var imagePart = part switch
			{
				MainDocumentPart p => p.AddImagePart(image.IsPng ? ImagePartType.Png : ImagePartType.Jpeg),
				HeaderPart p => p.AddImagePart(image.IsPng ? ImagePartType.Png : ImagePartType.Jpeg),
				FooterPart p => p.AddImagePart(image.IsPng ? ImagePartType.Png : ImagePartType.Jpeg),
				FootnotesPart p => p.AddImagePart(image.IsPng ? ImagePartType.Png : ImagePartType.Jpeg),
				EndnotesPart p => p.AddImagePart(image.IsPng ? ImagePartType.Png : ImagePartType.Jpeg),
				_ => throw new InvalidOperationException("Unsupported document part."),
			};

			using (var stream = new MemoryStream(image.Bytes))
				imagePart.FeedData(stream);

			var id = part.GetIdOfPart(imagePart);
			_relationships[(part, token.Placeholder)] = id;
			return id;
		}

		private Wp.Inline Inline(string relationshipId, long cx, long cy)
		{
			var id = _drawingId++;
			return new Wp.Inline(
				new Wp.Extent { Cx = cx, Cy = cy },
				new Wp.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
				new Wp.DocProperties { Id = id, Name = "Signature " + id, Description = "Signature" },
				new Wp.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
				new A.Graphic(
					new A.GraphicData(
						new Pic.Picture(
							new Pic.NonVisualPictureProperties(
								new Pic.NonVisualDrawingProperties { Id = 0U, Name = "Signature" },
								new Pic.NonVisualPictureDrawingProperties()),
							new Pic.BlipFill(new A.Blip { Embed = relationshipId }, new A.Stretch(new A.FillRectangle())),
							new Pic.ShapeProperties(
								new A.Transform2D(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = cx, Cy = cy }),
								new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
					{ Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
			{ DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U };
		}

		/// <summary>The largest size that fits the 150 x 50 px box with the image's aspect, in EMU.</summary>
		private static (long Cx, long Cy) Fit(int width, int height)
		{
			var scale = Math.Min((double)BoxWidthPx / width, (double)BoxHeightPx / height);
			var cx = Math.Max(1L, (long)Math.Round(width * scale * EmuPerPx));
			var cy = Math.Max(1L, (long)Math.Round(height * scale * EmuPerPx));
			return (cx, cy);
		}

		/// <summary>PNG / JPEG data URL within the sibling modules' cap (SEC H1), else null: the slot is blanked.</summary>
		private static DecodedImage? Decode(string? dataUrl)
		{
			if (string.IsNullOrEmpty(dataUrl) || dataUrl.Length > SignatureRules.MaxLength) return null;
			if (!ImageHeaders.TryParseDataUrl(dataUrl, out var mime, out var bytes) || bytes.Length == 0) return null;

			var isPng = mime == ImageHeaders.PngMime;
			var read = isPng
				? ImageHeaders.TryReadPngSize(bytes, out var w, out var h)
				: ImageHeaders.TryReadJpegSize(bytes, out w, out h);
			if (!read || w > SignatureRules.MaxWidth || h > SignatureRules.MaxHeight) return null;

			return new DecodedImage(bytes, isPng, w, h);
		}
	}
}
