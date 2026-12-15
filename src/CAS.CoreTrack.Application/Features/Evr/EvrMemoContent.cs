using System.Globalization;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The memo's inputs: the EVR's stored snapshot (old EvrMemoContent.cs:5-15, the CWD fields dropped by ruling R2).
/// <see cref="TriggerCounters"/> is the stored flag-name text; <see cref="SkippedLevels"/> / <see cref="SupersededLevels"/>
/// the stored "1,2" text.
/// </summary>
public sealed record EvrMemoModel(
	string ReferenceCode, string Status, DateOnly? DateIssued,
	string TraineeName, string? Position, string? Department, string? Team,
	DateOnly? WindowStart, DateOnly? WindowEnd,
	int Level, string SanctionName, string? SanctionOverride, string PolicyBasis, string? PolicyBasisOverride,
	string? OverrideReason, string? ManualJustification,
	string? SkippedLevels, string? SupersededLevels, string TriggerCounters,
	int AbsenceCount, int LateCount, int LateMinutesTotal, decimal? ScorePercent, decimal? ScorePoints,
	IReadOnlyList<DateOnly> OccurrenceDates, string? TraineeExplanation = null);

/// <summary>The memo's text by placeholder key, and a file-system-safe base name for the download.</summary>
public sealed record EvrMemoValues(IReadOnlyDictionary<string, string> Text, string FileBaseName);

/// <summary>
/// The memo's placeholder names (old EvrMemoContent.cs:19-33). The builder fills every <see cref="Text"/> key; the
/// renderer's template places them. SIG_HR is the "Prepared by" slot, signed by the approver.
/// </summary>
public static class EvrMemoTemplateKeys
{
	public static readonly string[] Text =
	[
		"NAME", "DATE", "POSITION", "DEPARTMENT", "REF",
		"VIOLATION", "PROVISION", "OFFENSE", "PENALTY", "DATECOMMITTED", "REMARKS", "JUSTIFICATION", "EXPLANATION",
	];

	public static readonly string[] Signatures = ["SIG_HR", "SIG_HEAD", "SIG_EMP"];

	/// <summary>%%KEY%% (EvrMemoContent.cs:32).</summary>
	public static string Token(string key) => $"%%{key}%%";
}

/// <summary>
/// Ruling R6: the memo's text, built from the EVR's stored snapshot (never live data). Pure. Ported from the old
/// portal's Core/Helpers/EvrAttendance/EvrMemoContent.cs:35-152, Training policy only (ruling R2: the CWD branches of
/// VIOLATION, OFFENSE, REMARKS and JUSTIFICATION are not ported). "OPS Training EVR" is the policy's name, not branding.
/// </summary>
public static class EvrMemoContent
{
	private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

	/// <summary>Every <see cref="EvrMemoTemplateKeys.Text"/> value (EvrMemoContent.cs:39-67).</summary>
	public static EvrMemoValues Build(EvrMemoModel m)
	{
		var isDraft = string.Equals(m.Status, EvrReportStatus.DraftReady, StringComparison.OrdinalIgnoreCase);
		var triggers = Triggers(m.TriggerCounters);
		var period = Period(m);

		var text = new Dictionary<string, string>
		{
			["NAME"] = m.TraineeName,
			["DATE"] = m.DateIssued?.ToString("d MMMM yyyy", En) ?? string.Empty,
			["POSITION"] = m.Position ?? string.Empty,
			["DEPARTMENT"] = string.Join(" / ", new[] { m.Department, m.Team }.Where(s => !string.IsNullOrWhiteSpace(s))),
			["REF"] = isDraft ? $"{m.ReferenceCode} (DRAFT — NOT YET ISSUED)" : m.ReferenceCode,
			["VIOLATION"] = string.IsNullOrEmpty(triggers) ? "Attendance" : $"Attendance — {triggers}",
			["PROVISION"] = FirstNonBlank(m.PolicyBasisOverride, m.PolicyBasis),
			["OFFENSE"] = $"Level {m.Level}",
			["PENALTY"] = FirstNonBlank(m.SanctionOverride, m.SanctionName),
			["DATECOMMITTED"] = m.OccurrenceDates.Count == 0
				? "None"
				: string.Join(", ", m.OccurrenceDates.OrderBy(d => d).Select(d => d.ToString("d MMM yyyy", En))),
			["REMARKS"] = Remarks(m, period),
			["JUSTIFICATION"] = Justification(m, triggers, period),
			["EXPLANATION"] = m.TraineeExplanation?.Trim() ?? string.Empty,
		};

		return new EvrMemoValues(text, SafeFileName($"{m.ReferenceCode}_{m.TraineeName}"));
	}

	// EvrMemoContent.cs:71-75: "1 October 2026 to 29 December 2026", or null without both window dates.
	private static string? Period(EvrMemoModel m) =>
		m.WindowStart is { } start && m.WindowEnd is { } end
			? $"{start.ToString("d MMMM yyyy", En)} to {end.ToString("d MMMM yyyy", En)}"
			: null;

	// EvrMemoContent.cs:92-106 (the Training branch).
	private static string Remarks(EvrMemoModel m, string? period)
	{
		var score = m.ScorePercent is null
			? "Below Certification Threshold"
			: $"{m.ScorePercent.Value.ToString("0.##", En)}% ({m.ScorePoints?.ToString("0.##", En) ?? "0"} points)";
		var parts = new List<string>
		{
			$"Absences: {m.AbsenceCount.ToString(En)}",
			$"Tardiness: {m.LateCount.ToString(En)} ({m.LateMinutesTotal.ToString(En)} late minutes)",
			$"Attendance score: {score}",
		};
		if (period is not null) parts.Add($"Certification period: {period}");
		var skipped = Levels(m.SkippedLevels);
		if (skipped is not null) parts.Add($"Levels skipped: {skipped}");
		var superseded = Levels(m.SupersededLevels);
		if (superseded is not null) parts.Add($"Supersedes: {superseded}");
		return string.Join("; ", parts);
	}

	// EvrMemoContent.cs:109-125 (the Training branch): what OPS wrote wins; otherwise the memo states why the level was reached.
	private static string Justification(EvrMemoModel m, string triggers, string? period)
	{
		var written = string.Join(" ", new[] { m.ManualJustification, m.OverrideReason }
			.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
		if (written.Length > 0) return written;
		var last = triggers.LastIndexOf(", ", StringComparison.Ordinal);
		var spoken = last < 0 ? triggers : $"{triggers[..last]} and {triggers[(last + 2)..]}";
		var cause = string.IsNullOrEmpty(triggers) ? string.Empty : $" based on {spoken.ToLower(En)}";
		var during = period is null ? string.Empty : $" during the certification period {period}";
		return $"The trainee reached Level {m.Level} of the OPS Training EVR attendance policy{cause}{during}.";
	}

	// EvrMemoContent.cs:127-128.
	private static string FirstNonBlank(string? preferred, string fallback) =>
		string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();

	// EvrMemoContent.cs:130-134.
	private static string? Levels(string? levels)
	{
		var parts = (levels ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		return parts.Length == 0 ? null : string.Join(", ", parts.Select(p => $"Level {p}"));
	}

	// EvrMemoContent.cs:136-143.
	private static string Triggers(string triggers) =>
		string.Join(", ", triggers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => t switch
		{
			nameof(TriggerCounter.Absence) => "Absences",
			nameof(TriggerCounter.LateCount) => "Tardiness count",
			nameof(TriggerCounter.LateMinutes) => "Late minutes",
			_ => t,
		}));

	// EvrMemoContent.cs:145-151.
	private static string SafeFileName(string name)
	{
		var invalid = Path.GetInvalidFileNameChars().Concat([' ', '/', '\\']).ToHashSet();
		var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
		while (cleaned.Contains("__")) cleaned = cleaned.Replace("__", "_");
		return cleaned.Trim('_');
	}
}
