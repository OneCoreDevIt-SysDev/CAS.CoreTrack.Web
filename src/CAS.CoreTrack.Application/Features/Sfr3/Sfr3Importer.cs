using System.Globalization;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>A row that passed every check, ready to be matched and stored.</summary>
public sealed record Sfr3ImportRow(
	int RowNumber,
	string SystemName,
	string Team,
	string? SubTeam,
	DateOnly Period,
	string Cadence,
	decimal? Score,
	string? Notes,
	string? Color)
{
	/// <summary>BR-SFR3-005: the row's identity (person + period + cadence), trimmed and case-insensitive.</summary>
	public Sfr3RowKey Key => Sfr3RowKey.Of(SystemName, Period, Cadence);
}

/// <summary>
/// BR-SFR3-005 (ruling R12): one current copy per (SystemName, period, cadence). Compared trimmed and case-insensitively,
/// as the SQL Server collation compares the filtered unique index's columns, so "Jane Doe" and " JANE DOE" are one person.
/// </summary>
public readonly record struct Sfr3RowKey(string Name, DateOnly Period, string Cadence)
{
	public static Sfr3RowKey Of(string name, DateOnly period, string cadence) =>
		new(Sfr3Importer.Normalize(name), period, Sfr3Importer.Normalize(cadence));
}

/// <summary>The checked file: how many rows were read, the rows to import (one per key), and every issue, in row order.</summary>
public sealed record Sfr3CheckedFile(int RowsRead, IReadOnlyList<Sfr3ImportRow> Rows, IReadOnlyList<Sfr3ImportIssueDto> Issues);

/// <summary>
/// The per-row rules of an SFR3 import, pure so they are tested without a workbook or a database.
/// <list type="bullet">
/// <item>BR-SFR3-006 / ruling R13: a row with a blank NAME, TEAM or cadence, a blank or unreadable period date, or a
/// PERFORMANCE_SCORE that is not a number or is outside 0 to 999.999 (what DECIMAL(6,3) holds) is rejected and listed
/// with its spreadsheet row, field and reason; never skipped silently. A row is checked in full, so it can list more than
/// one reason. An EMPTY score is allowed and stored as no score (the old import allowed it: <c>Sfr3Controller.cs:117-133</c>).
/// A text longer than its column (NAME 300, TEAM and SUB_TEAM 500, cadence 100, COLOR 50; NOTES 2,000 by ruling R26, the
/// column is NVARCHAR(MAX) but the dashboard parses every note on every request) is rejected too, so one long
/// cell cannot fail the whole file's insert.</item>
/// <item>Within-file duplicates (same trimmed, case-insensitive NAME + period + cadence twice in one file): the LATER row
/// wins; each earlier one is rejected with a "Duplicate" issue naming the row kept, so one file never produces two current
/// copies of a row (BR-SFR3-005) and nothing is dropped without a word (BR-SFR3-006).</item>
/// </list>
/// </summary>
public static class Sfr3Importer
{
	public const decimal MinScore = 0m;
	public const decimal MaxScore = 999.999m;
	public const int ScoreDecimals = 3;
	public const int MaxNameLength = 300;
	public const int MaxTeamLength = 500;
	public const int MaxCadenceLength = 100;
	public const int MaxColorLength = 50;

	/// <summary>Ruling R26: Notes are free text the dashboard parses on every request, so a cell is capped (a row issue beyond).</summary>
	public const int MaxNotesLength = 2_000;

	/// <summary>The longest piece of a cell echoed back in a message.</summary>
	private const int MaxEcho = 50;

	/// <summary>The old controllers parse text dates and numbers in en-US (<c>Sfr3Controller.cs:70</c>).</summary>
	private static readonly CultureInfo FileCulture = CultureInfo.GetCultureInfo("en-US");

	/// <summary>Trimmed and upper-cased (invariant): the comparison form of a name or cadence.</summary>
	public static string Normalize(string text) => text.Trim().ToUpperInvariant();

	public static Sfr3CheckedFile Check(Sfr3Sheet sheet, Sfr3FileLayout layout)
	{
		var issues = new List<Sfr3ImportIssueDto>();
		var valid = new List<Sfr3ImportRow>();

		foreach (var row in sheet.Rows)
		{
			var rowIssues = new List<Sfr3ImportIssueDto>();
			var parsed = CheckRow(row, layout, rowIssues);
			if (parsed is null) issues.AddRange(rowIssues);
			else valid.Add(parsed);
		}

		// Within-file duplicates: the later row wins (see the class summary).
		var keptRowOf = valid.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.Last().RowNumber);
		var kept = new List<Sfr3ImportRow>();
		foreach (var row in valid)
		{
			var keptRow = keptRowOf[row.Key];
			if (keptRow == row.RowNumber)
			{
				kept.Add(row);
				continue;
			}
			issues.Add(new Sfr3ImportIssueDto
			{
				Row = row.RowNumber,
				Field = Sfr3FileLayout.Name,
				Kind = Sfr3IssueKinds.Duplicate,
				Message = $"Duplicate in this file: row {keptRow} has the same {Sfr3FileLayout.Name}, {layout.PeriodColumn} " +
					$"and {layout.CadenceColumn}, so row {keptRow} was imported and this row was not."
			});
		}

		return new Sfr3CheckedFile(sheet.Rows.Count, kept,
			issues.OrderBy(i => i.Row).ToList()); // stable: a row's own issues keep their column order
	}

	/// <summary>The row's values, or null with its issues added when any check fails.</summary>
	private static Sfr3ImportRow? CheckRow(Sfr3SheetRow row, Sfr3FileLayout layout, List<Sfr3ImportIssueDto> issues)
	{
		void Reject(string field, string message) => issues.Add(new Sfr3ImportIssueDto
		{
			Row = row.RowNumber, Field = field, Message = message, Kind = Sfr3IssueKinds.Rejected
		});

		var name = RequiredText(row, Sfr3FileLayout.Name, MaxNameLength, Reject);
		var period = Period(row, layout.PeriodColumn, Reject);
		var cadence = RequiredText(row, layout.CadenceColumn, MaxCadenceLength, Reject);
		var team = RequiredText(row, Sfr3FileLayout.Team, MaxTeamLength, Reject);
		var score = Score(row, Reject);
		var subTeam = OptionalText(row, Sfr3FileLayout.SubTeam, MaxTeamLength, Reject);
		var notes = OptionalText(row, Sfr3FileLayout.Notes, MaxNotesLength, Reject); // BR-SFR3-006, ruling R26
		var color = OptionalText(row, Sfr3FileLayout.Color, MaxColorLength, Reject);

		if (issues.Count > 0 || name is null || team is null || cadence is null || period is null) return null;
		return new Sfr3ImportRow(row.RowNumber, name, team, subTeam, period.Value, cadence, score, notes, color);
	}

	private static string? RequiredText(Sfr3SheetRow row, string column, int maxLength, Action<string, string> reject)
	{
		var cell = row.Cell(column) ?? Sfr3Cell.Blank;
		if (cell.IsBlank)
		{
			reject(column, $"{column} is required.");
			return null;
		}
		return Text(cell, column, maxLength, reject);
	}

	private static string? OptionalText(Sfr3SheetRow row, string column, int? maxLength, Action<string, string> reject)
	{
		var cell = row.Cell(column);
		return cell is null || cell.IsBlank ? null : Text(cell, column, maxLength, reject);
	}

	private static string? Text(Sfr3Cell cell, string column, int? maxLength, Action<string, string> reject)
	{
		if (cell.Kind == Sfr3CellKind.Error)
		{
			reject(column, $"{column} holds the error value {Echo(cell.Text)}.");
			return null;
		}
		if (maxLength is { } max && cell.Text.Length > max)
		{
			reject(column, $"{column} is longer than {max} characters.");
			return null;
		}
		return cell.Text;
	}

	/// <summary>A date cell, or a text date in en-US (as <c>Sfr3Controller.cs:92-101</c> and <c>Sfr3ScorecardAggregateController.cs:79-92</c>).</summary>
	private static DateOnly? Period(Sfr3SheetRow row, string column, Action<string, string> reject)
	{
		var cell = row.Cell(column) ?? Sfr3Cell.Blank;
		switch (cell.Kind)
		{
			case Sfr3CellKind.Date:
				return cell.Date;
			case Sfr3CellKind.Text when cell.Text.Length > 0:
				if (DateOnly.TryParse(cell.Text, FileCulture, DateTimeStyles.None, out var date)) return date;
				if (DateTime.TryParse(cell.Text, FileCulture, DateTimeStyles.AssumeLocal, out var dateTime))
					return DateOnly.FromDateTime(dateTime);
				reject(column, $"{column} '{Echo(cell.Text)}' is not a date.");
				return null;
			case Sfr3CellKind.Error:
				reject(column, $"{column} holds the error value {Echo(cell.Text)}.");
				return null;
			case Sfr3CellKind.Number:
				// An unformatted number is not read as a date serial, as in the old import.
				reject(column, $"{column} '{Echo(cell.Text)}' is not a date.");
				return null;
			default:
				reject(column, $"{column} is required.");
				return null;
		}
	}

	/// <summary>
	/// PERFORMANCE_SCORE: empty = no score (Grey); a number (or a text the old import would parse) is rounded to 3 decimals
	/// (away from zero, as SQL Server converts to DECIMAL(6,3)) and must be within 0 to 999.999.
	/// </summary>
	private static decimal? Score(Sfr3SheetRow row, Action<string, string> reject)
	{
		const string column = Sfr3FileLayout.Score;
		var cell = row.Cell(column);
		if (cell is null || cell.IsBlank) return null;

		decimal? number = cell.Kind switch
		{
			Sfr3CellKind.Number => cell.Number,
			Sfr3CellKind.Text when decimal.TryParse(cell.Text, NumberStyles.Any, FileCulture, out var parsed) => parsed,
			_ => null
		};

		if (cell.Kind == Sfr3CellKind.Error)
		{
			reject(column, $"{column} holds the error value {Echo(cell.Text)}.");
			return null;
		}
		if (number is null && cell.Kind != Sfr3CellKind.Number)
		{
			reject(column, $"{column} '{Echo(cell.Text)}' is not a number.");
			return null;
		}

		var rounded = number is { } n ? Math.Round(n, ScoreDecimals, MidpointRounding.AwayFromZero) : (decimal?)null;
		if (rounded is not { } score || score < MinScore || score > MaxScore)
		{
			reject(column, $"{column} {Echo(cell.Text)} is outside {MinScore} to {MaxScore}.");
			return null;
		}
		return score;
	}

	private static string Echo(string text) => text.Length <= MaxEcho ? text : text[..MaxEcho] + "...";
}
