using System.Globalization;
using System.IO.Compression;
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
/// </summary>
public sealed class Sfr3FileParser : ISfr3FileParser
{
	/// <summary>Zip-bomb guard: the declared uncompressed size of the whole package (an .xlsx is a ZIP).</summary>
	public const long MaxUncompressedBytes = 200L * 1024 * 1024;

	/// <summary>Zip-bomb guard: the number of entries in the package.</summary>
	public const int MaxEntries = 10_000;

	public const string UnreadableMessage = "The file could not be read as an Excel workbook (.xlsx).";
	public const string EmptyMessage = "The worksheet is empty.";
	public const string TooLargeMessage = "The workbook is too large to import once unpacked.";

	private const string Field = "File";

	public Sfr3Sheet Read(Stream content, Sfr3FileLayout layout)
	{
		var bytes = ReadAll(content);
		EnsureSafePackage(bytes);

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
				return ReadFirstSheet(workbook, layout);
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
	}

	private static Sfr3Sheet ReadFirstSheet(XLWorkbook workbook, Sfr3FileLayout layout)
	{
		if (workbook.Worksheets.Count == 0) throw Refused(EmptyMessage);

		var sheet = workbook.Worksheet(1);
		var used = sheet.RangeUsed();
		if (used is null) throw Refused(EmptyMessage);

		// ---- header map: layout column -> sheet column number ----
		var headerRow = used.RangeAddress.FirstAddress.RowNumber;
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

		// ---- data rows ----
		var rows = new List<Sfr3SheetRow>();
		var lastRow = used.RangeAddress.LastAddress.RowNumber;
		var present = layout.Columns.Where(columns.ContainsKey).ToList();
		for (var rowNumber = headerRow + 1; rowNumber <= lastRow; rowNumber++)
		{
			var cells = new Dictionary<string, Sfr3Cell>(StringComparer.OrdinalIgnoreCase);
			foreach (var column in present)
				cells[column] = ReadCell(sheet.Cell(rowNumber, columns[column]));

			// BR-SFR3-006: fully blank rows are skipped (and not counted).
			if (cells.Values.All(c => c.IsBlank)) continue;
			rows.Add(new Sfr3SheetRow(rowNumber, cells));
		}

		return new Sfr3Sheet(rows);
	}

	/// <summary>One cell by its native type. A cell whose value cannot be read (a formula ClosedXML cannot evaluate) is an Error cell.</summary>
	private static Sfr3Cell ReadCell(IXLCell cell)
	{
		XLCellValue value;
		try
		{
			value = cell.Value;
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
	/// A zip-bomb guard before ClosedXML unpacks anything: at most <see cref="MaxEntries"/> entries and
	/// <see cref="MaxUncompressedBytes"/> declared bytes in total. An unreadable ZIP is the unreadable-file 400.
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

	private static ValidationException Refused(string message) =>
		new(new Dictionary<string, string[]> { [Field] = [message] });
}
