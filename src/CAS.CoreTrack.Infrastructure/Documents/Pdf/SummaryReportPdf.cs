using System.Globalization;
using System.Text.RegularExpressions;
using CAS.CoreTrack.Application.Features.Scorecards;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CAS.CoreTrack.Infrastructure.Documents.Pdf;

/// <summary>
/// The Summary Report blocks the Scorecard and the Performance Evaluation documents share: the Absences/Lates
/// tiles, the attendance list and the SFR3 cards. They draw the STORED report only; the frozen card flags decide
/// which cards appear (BR-SCR-003, BR-PEV-010), and nothing here recomputes anything.
/// </summary>
internal static partial class SummaryReportPdf
{
	private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
	private static readonly string Header = "#F0F0F0";

	/// <summary>FR Minor 4: the SFR3 section exists only when a frozen card flag says so.</summary>
	internal static bool HasSfr3Section(ScorecardSummaryReportDto summary) => summary.ShowSfr3Metrics || summary.ShowSfr3Aggregates;

	// ---- Evaluation Summary Report ----

	internal static void Summary(IContainer container, ScorecardSummaryReportDto summary, string period) =>
		container.Column(column =>
		{
			column.Spacing(6);
			column.Item().Text("EVALUATION SUMMARY REPORT").Bold().FontSize(12);
			column.Item().Row(row =>
			{
				row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten1).Padding(6).Column(c =>
				{
					c.Item().AlignCenter().Text("Absences").Bold();
					c.Item().AlignCenter().Text(summary.AbsenceCount.ToString(Culture));
				});
				row.ConstantItem(10);
				row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten1).Padding(6).Column(c =>
				{
					c.Item().AlignCenter().Text("Lates").Bold();
					c.Item().AlignCenter().Text(summary.LateCount.ToString(Culture));
				});
			});

			column.Item().Text("Attendance List").Bold();
			column.Item().Text($"{period} attendance and absence records.").Italic();
			column.Item().Table(table =>
			{
				table.ColumnsDefinition(c =>
				{
					c.RelativeColumn(2);
					c.RelativeColumn(3);
					c.RelativeColumn(3);
					c.RelativeColumn(2);
					c.RelativeColumn(2);
					c.RelativeColumn(2);
				});
				table.Header(h =>
				{
					foreach (var title in new[] { "Shift Date", "Shift Start", "Shift End", "Late", "Undertime", "Tag" })
						HeaderCell(h.Cell(), title);
				});
				foreach (var a in summary.Attendance)
				{
					BodyCell(table.Cell(), a.ShiftDate.ToString("MM/dd/yyyy", Culture));
					BodyCell(table.Cell(), a.ShiftStart?.ToString("MM/dd/yyyy hh:mm tt", Culture) ?? "");
					BodyCell(table.Cell(), a.ShiftEnd?.ToString("MM/dd/yyyy hh:mm tt", Culture) ?? "");
					BodyCell(table.Cell(), a.Late?.ToString() ?? "-");
					BodyCell(table.Cell(), a.Undertime?.ToString() ?? "-");
					BodyCell(table.Cell(), string.IsNullOrEmpty(a.AttendanceRemarks) ? "-" : a.AttendanceRemarks);
				}
			});
		});

	// ---- SFR3 Metrics Report ----

	internal static void Sfr3Report(IContainer container, ScorecardSummaryReportDto summary, string period) =>
		container.Column(column =>
		{
			column.Spacing(4);
			column.Item().Text("SFR3 METRICS REPORT").Bold().FontSize(12);

			if (summary.ShowSfr3Metrics)
			{
				column.Item().Text("SFR3 Performance Metrics").Bold();
				column.Item().Text($"Performance metrics over the evaluation period {period}").Italic();
				if (summary.Sfr3Metrics.Count == 0)
					column.Item().Text("No available report — SFR3 performance metrics have not been recorded for this evaluation period yet.")
						.Italic().FontColor(Colors.Grey.Medium);
				else
					column.Item().Element(c => MetricsTable(c, summary.Sfr3Metrics));
			}

			if (summary.ShowSfr3Aggregates)
			{
				column.Item().PaddingTop(6).Text("SFR3 Scorecard Aggregate").Bold();
				column.Item().Text($"Scorecard aggregate over the evaluation period {period}").Italic();
				if (summary.Sfr3Aggregates.Count == 0)
					column.Item().Text("No available report — the SFR3 scorecard aggregate has not been recorded for this evaluation period yet.")
						.Italic().FontColor(Colors.Grey.Medium);
				else
					column.Item().Element(c => AggregateTable(c, summary.Sfr3Aggregates));
			}
		});

	private static void MetricsTable(IContainer container, IReadOnlyList<ScorecardScoreDto> rows)
	{
		// Same column rules as the old helper: PPH/Points/Hours when the notes carry them, the three win
		// rates when they carry those, always Start of Period, Score and Notes.
		var sample = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.Notes))?.Notes ?? "";
		var pph = PphRegex().IsMatch(sample) || PointsRegex().IsMatch(sample);
		var winRate = TotalWinRegex().IsMatch(sample) || FairSignRegex().IsMatch(sample);

		var titles = new List<string> { "Start of Period", "Score" };
		if (pph) titles.AddRange(["PPH", "Points", "Hours"]);
		if (winRate) titles.AddRange(["Total Win Rate", "Fair Sign Rate", "Move In Success"]);
		titles.Add("Notes");

		container.Table(table =>
		{
			table.ColumnsDefinition(c =>
			{
				foreach (var title in titles)
					if (title == "Notes") c.RelativeColumn(3); else c.RelativeColumn();
			});
			table.Header(h =>
			{
				foreach (var title in titles) HeaderCell(h.Cell(), title);
			});
			foreach (var row in rows)
			{
				var notes = row.Notes ?? "";
				var fill = TierColor(notes);
				BodyCell(table.Cell(), row.PeriodStartDate.ToString("MM/dd/yyyy", Culture), fill);
				BodyCell(table.Cell(), row.PerformanceScore?.ToString("0.00", Culture) ?? "-", fill);
				if (pph)
				{
					BodyCell(table.Cell(), Capture(PphRegex(), notes), fill);
					BodyCell(table.Cell(), Capture(PointsRegex(), notes), fill);
					BodyCell(table.Cell(), Capture(HoursRegex(), notes), fill);
				}
				if (winRate)
				{
					BodyCell(table.Cell(), Capture(TotalWinValueRegex(), notes), fill);
					BodyCell(table.Cell(), Capture(FairSignValueRegex(), notes), fill);
					BodyCell(table.Cell(), Capture(MoveInRegex(), notes), fill);
				}
				table.Cell().Background(fill ?? Colors.White).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(3).Text(notes);
			}
		});
	}

	private static void AggregateTable(IContainer container, IReadOnlyList<ScorecardScoreDto> rows) =>
		container.Table(table =>
		{
			table.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
			table.Header(h =>
			{
				foreach (var title in new[] { "Month", "Performance Score", "Scorecard Cadence", "Color" })
					HeaderCell(h.Cell(), title);
			});
			foreach (var row in rows)
			{
				var fill = AggregateColor(row.Color);
				BodyCell(table.Cell(), row.PeriodStartDate.ToString("MMM yyyy", Culture), fill);
				BodyCell(table.Cell(), row.PerformanceScore?.ToString("0.00", Culture) ?? "-", fill);
				BodyCell(table.Cell(), string.IsNullOrWhiteSpace(row.Cadence) ? "-" : row.Cadence, fill);
				BodyCell(table.Cell(), string.IsNullOrWhiteSpace(row.Color) ? "-" : row.Color, fill);
			}
		});

	// ---- helpers ----

	internal static void HeaderCell(IContainer cell, string text) =>
		cell.Background(Header).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(3).AlignCenter().Text(text).Bold();

	internal static void BodyCell(IContainer cell, string text, string? fill = null) =>
		cell.Background(fill ?? Colors.White).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(3).AlignCenter().Text(text);

	private static string Capture(Regex regex, string notes)
	{
		var match = regex.Match(notes);
		return match.Success ? match.Groups[1].Value : "-";
	}

	// Row tint from "Tier: Green" style notes (old GetTierColorFromNotes); null = no tint. FR Minor 2: the
	// "tier" prefix is required, as in the client (sfr3.ts metricTone), so "entered" is not red. One separator loop only
	// (a second "\s*" after it overlapped and backtracked quadratically over a long run of spaces).
	internal static string? TierColor(string notes) =>
		TierRegex().Match(notes) is { Success: true } m ? Tint(m.Groups[1].Value) : null;

	private static string? AggregateColor(string? color) =>
		string.IsNullOrWhiteSpace(color) ? null : Tint(color.Trim());

	private static string? Tint(string name) => name.ToLowerInvariant() switch
	{
		"green" => "#F0FDF4",
		"yellow" => "#FFFBEB",
		"red" => "#FEF2F2",
		"grey" or "gray" => "#F3F4F6",
		_ => null,
	};

	[GeneratedRegex(@"PPH:\s*([0-9.]+)", RegexOptions.IgnoreCase)] private static partial Regex PphRegex();
	[GeneratedRegex(@"Points:\s*([0-9.]+)", RegexOptions.IgnoreCase)] private static partial Regex PointsRegex();
	[GeneratedRegex(@"Hours:\s*([0-9.]+)", RegexOptions.IgnoreCase)] private static partial Regex HoursRegex();
	[GeneratedRegex(@"Total Win Rate", RegexOptions.IgnoreCase)] private static partial Regex TotalWinRegex();
	[GeneratedRegex(@"Fair Sign Rate", RegexOptions.IgnoreCase)] private static partial Regex FairSignRegex();
	[GeneratedRegex(@"Total Win Rate\s*=\s*([0-9.]+%?)", RegexOptions.IgnoreCase)] private static partial Regex TotalWinValueRegex();
	[GeneratedRegex(@"Fair Sign Rate\s*=\s*([0-9.]+%?)", RegexOptions.IgnoreCase)] private static partial Regex FairSignValueRegex();
	[GeneratedRegex(@"Move In Success\s*=\s*([0-9.]+%?)", RegexOptions.IgnoreCase)] private static partial Regex MoveInRegex();
	[GeneratedRegex(@"tier[:\-\s]*(red|green|yellow)", RegexOptions.IgnoreCase)] private static partial Regex TierRegex();
}
