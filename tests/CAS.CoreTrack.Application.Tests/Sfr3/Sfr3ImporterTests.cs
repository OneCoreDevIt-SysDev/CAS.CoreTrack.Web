using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Infrastructure.Sfr3;
using static CAS.CoreTrack.Application.Tests.Sfr3.Sfr3Xlsx;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>The per-row rules (<see cref="Sfr3Importer"/>, pure) and the reader (<see cref="Sfr3FileParser"/>, ClosedXML). BR-SFR3-006.</summary>
public sealed class Sfr3ImporterTests
{
	private static Sfr3SheetRow Row(int number, params (string Column, Sfr3Cell Cell)[] cells) =>
		new(number, cells.ToDictionary(c => c.Column, c => c.Cell, StringComparer.OrdinalIgnoreCase));

	private static Sfr3SheetRow GoodAggregate(int number, string name = "Jane Doe", Sfr3Cell? score = null) => Row(number,
		("NAME", Sfr3Cell.OfText(name)), ("MONTH", Sfr3Cell.OfDate(new DateOnly(2026, 6, 1))), ("TEAM", Sfr3Cell.OfText("Alpha")),
		("SCORECARD_CADENCE", Sfr3Cell.OfText("Monthly")), ("PERFORMANCE_SCORE", score ?? Sfr3Cell.OfNumber(80m)));

	private static Sfr3CheckedFile Check(params Sfr3SheetRow[] rows) =>
		Sfr3Importer.Check(new Sfr3Sheet(rows), Sfr3FileLayout.Aggregates);

	[Theory]
	[InlineData("06/01/2026")]
	[InlineData("2026-06-01")]
	[InlineData("June 1, 2026")]
	public void BR_SFR3_006_a_text_period_is_read_in_en_US(string text)
	{
		var row = Row(2, ("NAME", Sfr3Cell.OfText("Jane Doe")), ("MONTH", Sfr3Cell.OfText(text)), ("TEAM", Sfr3Cell.OfText("Alpha")),
			("SCORECARD_CADENCE", Sfr3Cell.OfText("Monthly")));

		Assert.Equal(new DateOnly(2026, 6, 1), Check(row).Rows.Single().Period);
	}

	[Fact]
	public void BR_SFR3_006_an_unformatted_number_in_the_period_is_not_a_date()
	{
		var row = Row(2, ("NAME", Sfr3Cell.OfText("Jane Doe")), ("MONTH", Sfr3Cell.OfNumber(46174m)), ("TEAM", Sfr3Cell.OfText("Alpha")),
			("SCORECARD_CADENCE", Sfr3Cell.OfText("Monthly")));

		var issue = Check(row).Issues.Single();
		Assert.Equal(("MONTH", Sfr3IssueKinds.Rejected), (issue.Field, issue.Kind));
	}

	[Theory]
	[InlineData("79.999", 79.999)]
	[InlineData("80", 80)]
	[InlineData("79.9995", 80.000)] // rounded to DECIMAL(6,3) as SQL Server would
	[InlineData("0", 0)]
	[InlineData("999.999", 999.999)]
	public void BR_SFR3_006_a_score_is_kept_to_three_decimals(string text, double expected)
	{
		var file = Check(GoodAggregate(2, score: Sfr3Cell.OfText(text)));

		Assert.Equal((decimal)expected, file.Rows.Single().Score);
	}

	[Theory]
	[InlineData("abc")]
	[InlineData("1000")]
	[InlineData("-0.5")]
	public void BR_SFR3_006_a_score_that_is_not_a_number_or_out_of_range_is_rejected(string text)
	{
		var file = Check(GoodAggregate(2, score: Sfr3Cell.OfText(text)));

		Assert.Empty(file.Rows);
		Assert.Equal(("PERFORMANCE_SCORE", 2), (file.Issues.Single().Field, file.Issues.Single().Row));
	}

	[Fact]
	public void BR_SFR3_006_an_error_cell_or_an_over_long_name_is_rejected_and_a_row_lists_every_reason()
	{
		var errorScore = GoodAggregate(2, score: Sfr3Cell.OfError("#N/A"));
		var longName = GoodAggregate(3, name: new string('x', Sfr3Importer.MaxNameLength + 1));
		var allBad = Row(4, ("NAME", Sfr3Cell.Blank), ("MONTH", Sfr3Cell.OfText("abc")), ("TEAM", Sfr3Cell.Blank),
			("SCORECARD_CADENCE", Sfr3Cell.Blank), ("COLOR", Sfr3Cell.OfText("green")));

		var file = Check(errorScore, longName, allBad);

		Assert.Equal(3, file.RowsRead);
		Assert.Empty(file.Rows);
		Assert.Equal(
			[(2, "PERFORMANCE_SCORE"), (3, "NAME"), (4, "NAME"), (4, "MONTH"), (4, "SCORECARD_CADENCE"), (4, "TEAM")],
			file.Issues.Select(i => (i.Row, i.Field)));
		Assert.Contains("#N/A", file.Issues[0].Message);
	}

	[Fact]
	public void BR_SFR3_005_three_copies_in_one_file_keep_the_last_and_name_it_on_each_earlier_one()
	{
		var file = Check(GoodAggregate(2), GoodAggregate(3, " JANE doe"), GoodAggregate(4, "jane doe"));

		Assert.Equal(4, file.Rows.Single().RowNumber);
		Assert.Equal([2, 3], file.Issues.Select(i => i.Row));
		Assert.All(file.Issues, i =>
		{
			Assert.Equal(Sfr3IssueKinds.Duplicate, i.Kind);
			Assert.Contains("row 4", i.Message);
		});
	}

	// ---- the reader ----------------------------------------------------------------------------

	[Fact]
	public void BR_SFR3_006_the_reader_uses_the_real_column_of_each_header_and_skips_blank_rows()
	{
		// A blank header cell between COLOR and NAME, and the columns out of order.
		var bytes = Bytes(["COLOR", "", "Name", "month", " TEAM ", "SCORECARD_CADENCE", "Unrelated"],
			["green", "ignored", "Jane Doe", Date("2026-06-01"), "Alpha", "Monthly", "x"],
			[null, null, null, null, null, null, "only an unknown column"],
			["red", null, "Other Person", "06/01/2026", "Bravo", "Monthly", null]);

		var sheet = new Sfr3FileParser().Read(new MemoryStream(bytes), Sfr3FileLayout.Aggregates);

		Assert.Equal([2, 4], sheet.Rows.Select(r => r.RowNumber));
		var first = sheet.Rows[0];
		Assert.Equal(("Jane Doe", new DateOnly(2026, 6, 1), "Alpha", "green"),
			(first.Cell("NAME")!.Text, first.Cell("MONTH")!.Date!.Value, first.Cell("TEAM")!.Text, first.Cell("COLOR")!.Text));
		Assert.Null(first.Cell("PERFORMANCE_SCORE")); // optional and absent
		Assert.Equal(Sfr3CellKind.Text, sheet.Rows[1].Cell("MONTH")!.Kind);
	}

	[Fact]
	public void BR_SFR3_006_the_reader_refuses_a_repeated_header_and_an_empty_sheet()
	{
		var repeated = Bytes(["NAME", "MONTH", "TEAM", "SCORECARD_CADENCE", "name"], ["a", "b", "c", "d", "e"]);
		var empty = Bytes([]);

		var twice = Assert.Throws<ValidationException>(() => new Sfr3FileParser().Read(new MemoryStream(repeated), Sfr3FileLayout.Aggregates));
		Assert.Contains("NAME", twice.Errors["File"].Single());
		var none = Assert.Throws<ValidationException>(() => new Sfr3FileParser().Read(new MemoryStream(empty), Sfr3FileLayout.Aggregates));
		Assert.Equal(Sfr3FileParser.EmptyMessage, none.Errors["File"].Single());
	}

	[Fact]
	public void BR_SFR3_006_the_reader_names_every_missing_required_column()
	{
		var bytes = Bytes(["NAME", "TEAM"], ["Jane Doe", "Alpha"]);

		var refused = Assert.Throws<ValidationException>(() => new Sfr3FileParser().Read(new MemoryStream(bytes), Sfr3FileLayout.Metrics));

		Assert.Equal("Missing required columns: START_OF_PERIOD, CADENCE", refused.Errors["File"].Single());
	}

	[Fact]
	public void BR_SFR3_006_a_number_cell_keeps_its_decimal_value()
	{
		var bytes = Bytes(AggregatesHeaders, Aggregate("Jane Doe", "2026-06-01", 79.99m));

		var cell = new Sfr3FileParser().Read(new MemoryStream(bytes), Sfr3FileLayout.Aggregates).Rows.Single().Cell("PERFORMANCE_SCORE")!;

		Assert.Equal((Sfr3CellKind.Number, 79.99m), (cell.Kind, cell.Number!.Value));
	}

	// ---- notes length (ruling R26) -------------------------------------------------------------

	[Fact]
	public void BR_SFR3_006_notes_longer_than_2000_characters_reject_the_row()
	{
		Sfr3SheetRow MetricRow(int number, string notes) => Row(number,
			("NAME", Sfr3Cell.OfText($"Person {number}")), ("START_OF_PERIOD", Sfr3Cell.OfDate(new DateOnly(2026, 6, 1))),
			("CADENCE", Sfr3Cell.OfText("Weekly")), ("TEAM", Sfr3Cell.OfText("Alpha")), ("NOTES", Sfr3Cell.OfText(notes)));

		var file = Sfr3Importer.Check(new Sfr3Sheet([
			MetricRow(2, new string('x', Sfr3Importer.MaxNotesLength)),
			MetricRow(3, new string('x', Sfr3Importer.MaxNotesLength + 1))]), Sfr3FileLayout.Metrics);

		Assert.Equal(2_000, Sfr3Importer.MaxNotesLength);
		Assert.Equal(2, file.Rows.Single().RowNumber);
		var issue = file.Issues.Single();
		Assert.Equal((3, "NOTES", Sfr3IssueKinds.Rejected), (issue.Row, issue.Field, issue.Kind));
		Assert.Equal("NOTES is longer than 2000 characters.", issue.Message);
	}

	// ---- crafted workbooks (final security pass, ruling R26) -------------------------------------

	private static Sfr3Sheet Read(byte[] bytes, CancellationToken ct = default) =>
		new Sfr3FileParser().Read(new MemoryStream(bytes), Sfr3FileLayout.Aggregates, ct);

	/// <summary>Replaces cell E2 (PERFORMANCE_SCORE of the first data row) with <paramref name="inner"/> ("{p}" = the namespace prefix).</summary>
	private static byte[] WithScoreCell(string inner) =>
		RewritePart(Bytes(AggregatesHeaders, Aggregate("Jane Doe", "2026-06-01", 80m)), SheetPart, xml =>
		{
			var replaced = System.Text.RegularExpressions.Regex.Replace(xml, @"<(\w+:)?c r=""E2""[^>]*?(/>|>.*?</\1c>)",
				m => $"<{m.Groups[1].Value}c r=\"E2\">{inner.Replace("{p}", m.Groups[1].Value)}</{m.Groups[1].Value}c>");
			return replaced != xml ? replaced : throw new InvalidOperationException("Cell E2 not found.");
		});

	[Fact]
	public void BR_SFR3_006_a_formula_with_no_saved_result_is_rejected_and_never_calculated()
	{
		// ClosedXML calculates a formula with no stored result when its Value is read: quadratic, uncancellable CPU from a
		// small crafted file. The reader takes the stored result only; none = an error cell, so the row is rejected.
		var sheet = Read(WithScoreCell("<{p}f>1+2</{p}f>"));

		var cell = sheet.Rows.Single().Cell("PERFORMANCE_SCORE")!;
		Assert.Equal(Sfr3CellKind.Error, cell.Kind);
		var issue = Sfr3Importer.Check(sheet, Sfr3FileLayout.Aggregates).Issues.Single();
		Assert.Equal(("PERFORMANCE_SCORE", Sfr3IssueKinds.Rejected), (issue.Field, issue.Kind));
		Assert.Contains("formula", issue.Message);
	}

	[Fact]
	public void BR_SFR3_006_a_formula_with_a_saved_result_reads_that_result()
	{
		// The stored 75 is read as it is; 1+2 is not calculated.
		var cell = Read(WithScoreCell("<{p}f>1+2</{p}f><{p}v>75</{p}v>")).Rows.Single().Cell("PERFORMANCE_SCORE")!;

		Assert.Equal((Sfr3CellKind.Number, 75m), (cell.Kind, cell.Number!.Value));
	}

	[Fact]
	public void BR_SFR3_006_the_reader_stops_when_the_request_is_cancelled()
	{
		using var cancelled = new CancellationTokenSource();
		cancelled.Cancel();

		Assert.ThrowsAny<OperationCanceledException>(() =>
			Read(Bytes(AggregatesHeaders, Aggregate("Jane Doe", "2026-06-01", 80m)), cancelled.Token));
	}

	[Fact]
	public void BR_SFR3_006_a_package_that_understates_a_part_size_is_refused()
	{
		// The zip-bomb budget adds the DECLARED sizes; this pins that the runtime never inflates a part past its declared
		// size (it stops or throws), so a part that lies about its size cannot get past the budget.
		var honest = Bytes(AggregatesHeaders, Aggregate("Jane Doe", "2026-06-01", 80m));
		Assert.Single(Read(honest).Rows);

		var refused = Assert.Throws<ValidationException>(() => Read(UnderstatePart(honest, SheetPart, 64)));

		Assert.Equal(Sfr3FileParser.UnreadableMessage, refused.Errors["File"].Single());
	}

	[Fact]
	public void BR_SFR3_006_a_package_that_unpacks_beyond_50_MB_is_refused()
	{
		var bytes = Bytes(AggregatesHeaders, Aggregate("Jane Doe", "2026-06-01", 80m));
		using var stream = new MemoryStream();
		stream.Write(bytes);
		using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
		using (var padding = zip.CreateEntry("xl/media/padding.bin", System.IO.Compression.CompressionLevel.Fastest).Open())
			padding.Write(new byte[51 * 1024 * 1024]);

		var refused = Assert.Throws<ValidationException>(() => Read(stream.ToArray()));

		Assert.Equal(50L * 1024 * 1024, Sfr3FileParser.MaxUncompressedBytes);
		Assert.Equal(Sfr3FileParser.TooLargeMessage, refused.Errors["File"].Single());
	}

	[Fact]
	public void BR_SFR3_006_more_than_100000_data_rows_are_refused_naming_the_cap()
	{
		var first = (2, Aggregate("Jane Doe", "2026-06-01", 80m));
		var atCap = BytesAt(AggregatesHeaders, first, (Sfr3FileParser.MaxDataRows + 1, Aggregate("Last Row", "2026-06-01", 70m)));
		var overCap = BytesAt(AggregatesHeaders, first, (Sfr3FileParser.MaxDataRows + 2, Aggregate("Last Row", "2026-06-01", 70m)));
		// Without the <dimension> element the cheap pre-check cannot see the size; the check after loading still does.
		var overCapNoDimension = RewritePart(overCap, SheetPart,
			xml => System.Text.RegularExpressions.Regex.Replace(xml, @"<(\w+:)?dimension [^>]*/>", ""));

		Assert.Equal(100_000, Sfr3FileParser.MaxDataRows);
		Assert.Equal([2, Sfr3FileParser.MaxDataRows + 1], Read(atCap).Rows.Select(r => r.RowNumber));
		foreach (var bytes in new[] { overCap, overCapNoDimension })
		{
			var refused = Assert.Throws<ValidationException>(() => Read(bytes));
			Assert.Equal(Sfr3FileParser.TooManyRowsMessage, refused.Errors["File"].Single());
			Assert.Contains("100,000", Sfr3FileParser.TooManyRowsMessage);
		}
	}
}
