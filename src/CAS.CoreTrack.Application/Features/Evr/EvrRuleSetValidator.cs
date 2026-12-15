namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>A new rule set version as posted (the old CreateEvrRuleSetDto, Core/Models/Dtos/EvrAttendance/EvrDtos.cs:28-35).</summary>
public sealed record EvrRuleSetInput(
	DateOnly EffectiveDate, int GraceMinutes, int SettlementDays, decimal ScoreWeightPercent, IReadOnlyList<EvrRuleLevelInput>? Levels);

/// <summary>One level of a posted rule set (the old EvrRuleLevelDto, EvrDtos.cs:3-12). A null bound switches that counter off.</summary>
public sealed record EvrRuleLevelInput(
	int Level, int? MinAbsences, int? MinLateCount, int? MinLateMinutesExclusive, decimal? ScorePercent, string? SanctionName);

/// <summary>
/// BR-EVR-006: whether a new rule set version is valid; the messages are the old ones, every error at once. Pure:
/// "today" is the Manila date the caller passes. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrRuleSetValidator.cs:5-66.
/// </summary>
public static class EvrRuleSetValidator
{
	/// <summary>The errors, empty when valid (EvrRuleSetValidator.cs:7-39).</summary>
	public static List<string> Validate(EvrRuleSetInput input, DateOnly manilaToday)
	{
		var errors = new List<string>();

		if (input.EffectiveDate < manilaToday) errors.Add("Effective date cannot be in the past.");
		if (input.GraceMinutes < 0) errors.Add("Grace minutes cannot be negative.");
		if (input.SettlementDays < 0) errors.Add("Settlement days cannot be negative.");
		if (input.ScoreWeightPercent <= 0 || input.ScoreWeightPercent > 100) errors.Add("Score weight must be above 0 and at most 100.");

		// EvrRuleSetValidator.cs:16-21: the rest needs exactly levels 1 to 4.
		var levels = (input.Levels ?? []).OrderBy(l => l.Level).ToList();
		if (!levels.Select(l => l.Level).SequenceEqual(new[] { 1, 2, 3, 4 }))
		{
			errors.Add("Levels 1 to 4 must each be given exactly once.");
			return errors;
		}

		// EvrRuleSetValidator.cs:23-26.
		var absencesOn = CheckCounter(levels.Select(l => l.MinAbsences).ToList(), "absences", minimumAtLevel1: 1, errors);
		var lateCountOn = CheckCounter(levels.Select(l => l.MinLateCount).ToList(), "tardiness count", minimumAtLevel1: 1, errors);
		var lateMinutesOn = CheckCounter(levels.Select(l => l.MinLateMinutesExclusive).ToList(), "late minutes", minimumAtLevel1: 0, errors);
		if (!absencesOn && !lateCountOn && !lateMinutesOn) errors.Add("At least one counter must be switched on.");

		// EvrRuleSetValidator.cs:28-33: one score message at most, in this order.
		if (levels.Take(3).Any(l => l.ScorePercent is null))
			errors.Add("Levels 1 to 3 need a score.");
		else if (!(levels[0].ScorePercent > levels[1].ScorePercent && levels[1].ScorePercent > levels[2].ScorePercent))
			errors.Add("Scores must decrease from level 1 to level 3.");
		else if (levels[0].ScorePercent > 100 || levels[2].ScorePercent <= 0)
			errors.Add("Scores must be above 0 and at most 100.");

		// EvrRuleSetValidator.cs:35-36.
		if (levels[3].ScorePercent is not null) errors.Add("Level 4 has no score (Below Certification Threshold).");
		if (levels.Any(l => string.IsNullOrWhiteSpace(l.SanctionName))) errors.Add("Every level needs a sanction name.");

		return errors;
	}

	// EvrRuleSetValidator.cs:41-65. Returns whether the counter is switched on: a counter is either set at every level or
	// left empty at every level (switched off).
	private static bool CheckCounter(List<int?> bounds, string name, int minimumAtLevel1, List<string> errors)
	{
		if (bounds.All(b => b is null)) return false;

		if (bounds.Any(b => b is null))
		{
			errors.Add($"The {name} bounds must be set for every level, or left empty for every level to switch the counter off.");
			return true;
		}

		if (bounds[0] < minimumAtLevel1) errors.Add($"The {name} bound for level 1 must be at least {minimumAtLevel1}.");

		for (var i = 1; i < bounds.Count; i++)
		{
			if (bounds[i] <= bounds[i - 1])
			{
				errors.Add($"The {name} bounds must increase from level to level.");
				break;
			}
		}

		return true;
	}
}
