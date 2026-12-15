using System.Globalization;
using System.IO.Compression;
using System.Xml;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Sfr3;
using ClosedXML.Excel;

namespace CAS.CoreTrack.Infrastructure.Sfr3;

/// <summary>
/// Plan 08 ruling R5: reads an SFR3 export with ClosedXML (0.105.0, the old portal's package), the way the old controllers
/// did (<c>Sfr3Controller.cs:47-80</c>, <c>Sfr3ScorecardAggregateController.cs:37-67</c>): first worksheet, the first used
/// row is the header row, headers trimmed and matched case-insensitively, data rows below it. It only reads cells; every
/// per-row rule is <see cref="Sfr3Importer"/>'s. Two differences from the old code: a header's column is its real column
/// number (the old code used its position among the non-empty header cells, so a gap shifted every later column), and a
/// row is skipped as blank only when EVERY known column is blank (the old code skipped a row whose required columns were
/// blank even when it had a score or notes; BR-SFR3-006: a row with data is never dropped without a word).
/// <para>
/// Resource bounds (final security pass, ruling R26): at most <see cref="MaxEntries"/> parts and
/// <see cref="MaxUncompressedBytes"/> declared bytes unpacked; at most <see cref="MaxDataRows"/> data rows (checked from
/// the first worksheet's <c>dimension</c> before ClosedXML loads anything, and from its used range after); a formula
/// cell is read from its STORED result and never calculated; the request's cancellation is honoured per row.
/// </para>
/// </summary>
public sealed class Sfr3FileParser : ISfr3FileParser
{
	/// <summary>Zip-bomb guard: the declared uncompressed size of the whole package (an .xlsx is a ZIP). Ruling R26.</summary>
	public const long MaxUncompressedBytes = 50L * 1024 * 1024;

	/// <summary>Zip-bomb guard: the number of entries in the package.</summary>
	public const int MaxEntries = 10_000;

	/// <summary>The most data rows (below the header) one file may span on its first worksheet. Ruling R26.</summary>
	public const int MaxDataRows = 100_000;

	public const string UnreadableMessage = "The file could not be read as an Excel workbook (.xlsx).";
	public const string EmptyMessage = "The worksheet is empty.";
	public const string TooLargeMessage = "The workbook is too large to import once unpacked.";
	public const string TooManyRowsMessage =
		"The worksheet has more than 100,000 data rows. Split the file and import each part.";

	/// <summary>
	/// The error text of a formula cell with no stored result (the importer rejects the row, BR-SFR3-006; opening and saving
	/// the file in Excel stores the results). Short, as the importer echoes at most 50 characters.
	/// </summary>
	public const string FormulaWithoutResultText = "(formula with no saved result)";

	private const string Field = "File";

	public Sfr3Sheet Read(Stream content, Sfr3FileLayout layout, CancellationToken ct = default)
	{
		var bytes = ReadAll(content);
		EnsureSafePackage(bytes);
		ct.ThrowIfCancellationRequested();

		XLWorkbook workbook;
		try
		{
			workbook = new XLWorkbook(new MemoryStream(bytes, writable: false));
		}
		catch (Exception)
		{
			// Any failure to open the package is the same 400; the exception text (paths, internals) never reaches the caller.
			throw Refused(UnreadableMessage);
		}

		using (workbook)
		{
			try
			{
				return ReadFirstSheet(workbook, layout, ct);
			}
			catch (ValidationException)
			{
				throw;
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception)
			{
				throw Refused(UnreadableMessage);
			}
		}
	}

	private static Sfr3Sheet ReadFirstSheet(XLWorkbook workbook, Sfr3FileLayout layout, CancellationToken ct)
	{
		if (workbook.Worksheets.Count == 0) throw Refused(EmptyMessage);

		// Only the first worksheet is read for data (BR-SFR3-006).
		var sheet = workbook.Worksheet(1);
		var used = sheet.RangeUsed();
		if (used is null) throw Refused(EmptyMessage);

		// ---- header map: layout column -> sheet column number ----
		var headerRow = used.RangeAddress.FirstAddress.RowNumber;
		var lastRow = used.RangeAddress.LastAddress.RowNumber;
		if (lastRow - headerRow > MaxDataRows) throw Refused(TooManyRowsMessage); // ruling R26

		var known = new HashSet<string>(layout.Columns, StringComparer.OrdinalIgnoreCase);
		var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (var cell in used.FirstRow().CellsUsed())
		{
			var header = ReadCell(cell).Text;
			if (!known.Contains(header)) continue;
			if (!columns.TryAdd(header, cell.Address.ColumnNumber))
				throw Refused($"The column {header.ToUpperInvariant()} appears more than once.");
		}

		// BR-SFR3-006: a missing required column refuses the whole file, naming every missing column.
		var missing = layout.Required.Where(h => !columns.ContainsKey(h)).ToList();
		if (missing.Count > 0)
			throw Refused($"Missing required columns: {string.Join(", ", missing)}");

		// ---- data rows: only the rows that hold something (a fully blank row is skipped either way) ----
		var rows = new List<Sfr3SheetRow>();
		var present = layout.Columns.Where(columns.ContainsKey).ToList();
		foreach (var usedRow in sheet.RowsUsed())
		{
			ct.ThrowIfCancellationRequested();
			var rowNumber = usedRow.RowNumber();
			if (rowNumber <= headerRow) continue;

			var cells = new Dictionary<string, Sfr3Cell>(StringComparer.OrdinalIgnoreCase);
			foreach (var column in present)
				cells[column] = ReadCell(sheet.Cell(rowNumber, columns[column]));

			// BR-SFR3-006: fully blank rows are skipped (and not counted).
			if (cells.Values.All(c => c.IsBlank)) continue;
			rows.Add(new Sfr3SheetRow(rowNumber, cells));
		}

		return new Sfr3Sheet(rows);
	}

	/// <summary>
	/// One cell by its native type. A formula cell is read from its STORED result (<c>CachedValue</c>): reading
	/// <c>Value</c> would make ClosedXML calculate it, and a crafted file can make that cost unbounded CPU. A formula with
	/// no stored result, or a cell that cannot be read, is an Error cell (the importer rejects its row).
	/// </summary>
	private static Sfr3Cell ReadCell(IXLCell cell)
	{
		XLCellValue value;
		try
		{
			if (cell.HasFormula && cell.NeedsRecalculation) return Sfr3Cell.OfError(FormulaWithoutResultText);
			value = cell.CachedValue;
		}
		catch (Exception)
		{
			return Sfr3Cell.OfError("(unreadable cell)");
		}

		return value.Type switch
		{
			XLDataType.Blank => Sfr3Cell.Blank,
			XLDataType.Text => Sfr3Cell.OfText(value.GetText()),
			XLDataType.Number => Number(value.GetNumber()),
			XLDataType.DateTime => Sfr3Cell.OfDate(DateOnly.FromDateTime(value.GetDateTime())),
			XLDataType.Boolean => Sfr3Cell.OfText(value.GetBoolean() ? "TRUE" : "FALSE"),
			XLDataType.TimeSpan => Sfr3Cell.OfText(value.GetTimeSpan().ToString("c", CultureInfo.InvariantCulture)),
			_ => Sfr3Cell.OfError(value.ToString(CultureInfo.InvariantCulture))
		};
	}

	/// <summary>
	/// A numeric cell. <see cref="Convert.ToDecimal(double)"/> keeps 15 significant digits, so a stored 79.99 reads 79.99 and
	/// not 79.989999999999995. A number beyond decimal's range keeps its text and no value (the importer rejects it).
	/// </summary>
	private static Sfr3Cell Number(double number)
	{
		var text = number.ToString("R", CultureInfo.InvariantCulture);
		try
		{
			return double.IsFinite(number) ? Sfr3Cell.OfNumber(Convert.ToDecimal(number)) : new Sfr3Cell(Sfr3CellKind.Number, text);
		}
		catch (OverflowException)
		{
			return new Sfr3Cell(Sfr3CellKind.Number, text);
		}
	}

	private static byte[] ReadAll(Stream content)
	{
		using var copy = new MemoryStream();
		content.CopyTo(copy);
		return copy.ToArray();
	}

	/// <summary>
	/// Before ClosedXML unpacks anything: at most <see cref="MaxEntries"/> entries and <see cref="MaxUncompressedBytes"/>
	/// declared bytes in total (a part that understates its size is cut off or refused by the runtime when it is read,
	/// which a test pins), and at most <see cref="MaxDataRows"/> rows by the first worksheet's <c>dimension</c>. An
	/// unreadable ZIP is the unreadable-file 400.
	/// </summary>
	private static void EnsureSafePackage(byte[] bytes)
	{
		try
		{
			using var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
			if (zip.Entries.Count > MaxEntries) throw Refused(TooLargeMessage);
			long total = 0;
			foreach (var entry in zip.Entries)
			{
				total += entry.Length;
				if (entry.Length < 0 || total > MaxUncompressedBytes) throw Refused(TooLargeMessage);
			}

			if (DeclaredRows(zip) is { } declared && declared > MaxDataRows + 1L) throw Refused(TooManyRowsMessage);
		}
		catch (ValidationException)
		{
			throw;
		}
		catch (Exception)
		{
			throw Refused(UnreadableMessage);
		}
	}

	// ---- the cheap row pre-check: the first worksheet's <dimension ref="A1:G100001"/> ----------------------------------

	private const string RelationshipsNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

	/// <summary>
	/// The rows the first worksheet's <c>dimension</c> spans (header included), or null when the package does not say
	/// (no workbook part, no sheet, no dimension): then only the check after loading applies. Reads three small XML parts
	/// with no DTD; the worksheet is read only up to its dimension.
	/// </summary>
	private static long? DeclaredRows(ZipArchive zip)
	{
		var workbookPart = Target(zip, "_rels/.rels", "", rel => rel.EndsWith("/officeDocument", StringComparison.Ordinal), null);
		if (workbookPart is null) return null;

		var firstSheetId = FirstElementAttribute(zip, workbookPart, "sheet", RelationshipsNs, "id", stopAt: null);
		if (firstSheetId is null) return null;

		var folder = workbookPart.Contains('/') ? workbookPart[..(workbookPart.LastIndexOf('/') + 1)] : "";
		var relsPart = $"{folder}_rels/{workbookPart[folder.Length..]}.rels";
		var sheetPart = Target(zip, relsPart, folder, _ => true, firstSheetId);
		if (sheetPart is null) return null;

		var reference = FirstElementAttribute(zip, sheetPart, "dimension", "", "ref", stopAt: "sheetData");
		if (reference is null) return null;
		var corners = reference.Split(':');
		return corners.Length == 2 && RowOf(corners[0]) is { } first && RowOf(corners[1]) is { } last && last >= first
			? last - first + 1
			: null;
	}

	/// <summary>The package path of the first relationship in <paramref name="relsPart"/> matching the type or id.</summary>
	private static string? Target(ZipArchive zip, string relsPart, string folder, Func<string, bool> typeMatches, string? id)
	{
		var entry = zip.GetEntry(relsPart);
		if (entry is null) return null;
		using var stream = entry.Open();
		using var reader = XmlReader.Create(stream, SafeXml);
		while (reader.Read())
		{
			if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Relationship") continue;
			if (id is not null ? reader.GetAttribute("Id") != id : !typeMatches(reader.GetAttribute("Type") ?? "")) continue;
			var target = reader.GetAttribute("Target");
			if (string.IsNullOrEmpty(target)) return null;
			return target.StartsWith('/') ? target[1..] : folder + target;
		}
		return null;
	}

	/// <summary>An attribute of the first <paramref name="element"/> in a part, reading no further than <paramref name="stopAt"/>.</summary>
	private static string? FirstElementAttribute(ZipArchive zip, string part, string element, string attributeNs,
		string attribute, string? stopAt)
	{
		var entry = zip.GetEntry(part);
		if (entry is null) return null;
		using var stream = entry.Open();
		using var reader = XmlReader.Create(stream, SafeXml);
		while (reader.Read())
		{
			if (reader.NodeType != XmlNodeType.Element) continue;
			if (reader.LocalName == element) return reader.GetAttribute(attribute, attributeNs) ?? reader.GetAttribute(attribute);
			if (reader.LocalName == stopAt) return null;
		}
		return null;
	}

	/// <summary>The row number of a cell reference ("G100001" → 100001), or null.</summary>
	private static long? RowOf(string cellReference)
	{
		var digits = cellReference.TrimStart('$').SkipWhile(char.IsAsciiLetter).Where(c => c != '$').ToArray();
		return digits.Length is > 0 and <= 9 && digits.All(char.IsAsciiDigit) ? long.Parse(new string(digits), CultureInfo.InvariantCulture) : null;
	}

	private static readonly XmlReaderSettings SafeXml = new()
	{
		DtdProcessing = DtdProcessing.Prohibit,
		XmlResolver = null,
		IgnoreComments = true,
		IgnoreWhitespace = true
	};

	private static ValidationException Refused(string message) =>
		new(new Dictionary<string, string[]> { [Field] = [message] });
}
