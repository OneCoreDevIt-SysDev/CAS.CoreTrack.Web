using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-006: a new rule set version's validation, messages as the old portal's. Ported from its
/// EvrRuleSetValidatorTests.cs, plus every message the module doc's acceptance cases name.
/// </summary>
public class EvrRuleSetValidatorTests
{
	private static readonly DateOnly Today = new(2026, 10, 13);

	private static EvrRuleSetInput Valid() => new(
		EffectiveDate: Today,
		GraceMinutes: 0,
		SettlementDays: 2,
		ScoreWeightPercent: 40,
		Levels:
		[
			new(1, 1, 1, 0, 100, "Verbal Warning"),
			new(2, 2, 4, 60, 90, "Written Warning"),
			new(3, 3, 7, 120, 80, "Final Written Warning"),
			new(4, 5, 10, 180, null, "End of Probationary Employment / Non-Certification"),
		]);

	private static EvrRuleSetInput WithLevel(int index, Func<EvrRuleLevelInput, EvrRuleLevelInput> change)
	{
		var valid = Valid();
		var levels = valid.Levels!.ToList();
		levels[index] = change(levels[index]);
		return valid with { Levels = levels };
	}

	private static EvrRuleSetInput WithEveryLevel(Func<EvrRuleLevelInput, EvrRuleLevelInput> change) =>
		Valid() with { Levels = Valid().Levels!.Select(change).ToList() };

	[Fact]
	public void BR_EVR_006_Version1_IsValid() => Assert.Empty(EvrRuleSetValidator.Validate(Valid(), Today));

	[Fact]
	public void BR_EVR_006_LevelsInAnyOrder_AreValid() =>
		Assert.Empty(EvrRuleSetValidator.Validate(Valid() with { Levels = Valid().Levels!.Reverse().ToList() }, Today));

	[Fact]
	public void BR_EVR_006_PastEffectiveDate_IsRejected() =>
		Assert.Contains("Effective date cannot be in the past.", EvrRuleSetValidator.Validate(Valid() with { EffectiveDate = Today.AddDays(-1) }, Today));

	[Fact]
	public void BR_EVR_006_NegativeGraceOrSettlement_IsRejected()
	{
		var errors = EvrRuleSetValidator.Validate(Valid() with { GraceMinutes = -1, SettlementDays = -1 }, Today);
		Assert.Contains("Grace minutes cannot be negative.", errors);
		Assert.Contains("Settlement days cannot be negative.", errors);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(100.01)]
	public void BR_EVR_006_ScoreWeightOutOfRange_IsRejected(double weight) =>
		Assert.Contains("Score weight must be above 0 and at most 100.",
			EvrRuleSetValidator.Validate(Valid() with { ScoreWeightPercent = (decimal)weight }, Today));

	[Fact]
	public void BR_EVR_006_ScoreWeight100_IsValid() => Assert.Empty(EvrRuleSetValidator.Validate(Valid() with { ScoreWeightPercent = 100 }, Today));

	[Fact]
	public void BR_EVR_006_NullLevels_IsRejectedNotThrown() =>
		Assert.Contains("Levels 1 to 4 must each be given exactly once.", EvrRuleSetValidator.Validate(Valid() with { Levels = null }, Today));

	[Fact]
	public void BR_EVR_006_MissingLevel_IsRejected() =>
		Assert.Contains("Levels 1 to 4 must each be given exactly once.",
			EvrRuleSetValidator.Validate(Valid() with { Levels = Valid().Levels!.Take(3).ToList() }, Today));

	[Fact]
	public void BR_EVR_006_DuplicateLevel_IsRejected() =>
		Assert.Equal(new[] { "Levels 1 to 4 must each be given exactly once." },
			EvrRuleSetValidator.Validate(WithLevel(3, l => l with { Level = 3 }), Today));

	[Fact]
	public void BR_EVR_006_NonIncreasingBounds_AreRejected() =>
		Assert.Contains("The tardiness count bounds must increase from level to level.",
			EvrRuleSetValidator.Validate(WithLevel(2, l => l with { MinLateCount = 4 }), Today));

	[Fact]
	public void BR_EVR_006_AbsenceBounds_1_2_2_AreRejected() =>
		Assert.Contains("The absences bounds must increase from level to level.",
			EvrRuleSetValidator.Validate(WithLevel(2, l => l with { MinAbsences = 2 }), Today));

	[Fact]
	public void BR_EVR_006_PartiallyEmptyCounter_IsRejected_ButFullyEmptyIsAllowed()
	{
		Assert.Contains("The late minutes bounds must be set for every level, or left empty for every level to switch the counter off.",
			EvrRuleSetValidator.Validate(WithLevel(1, l => l with { MinLateMinutesExclusive = null }), Today));

		Assert.Empty(EvrRuleSetValidator.Validate(WithEveryLevel(l => l with { MinLateMinutesExclusive = null }), Today));
	}

	[Fact]
	public void BR_EVR_006_AllCountersOff_IsRejected() =>
		Assert.Contains("At least one counter must be switched on.",
			EvrRuleSetValidator.Validate(WithEveryLevel(l => l with { MinAbsences = null, MinLateCount = null, MinLateMinutesExclusive = null }), Today));

	[Fact]
	public void BR_EVR_006_Level4WithScore_IsRejected() =>
		Assert.Contains("Level 4 has no score (Below Certification Threshold).",
			EvrRuleSetValidator.Validate(WithLevel(3, l => l with { ScorePercent = 70 }), Today));

	[Fact]
	public void BR_EVR_006_Scores_100_100_80_AreRejected() =>
		Assert.Contains("Scores must decrease from level 1 to level 3.",
			EvrRuleSetValidator.Validate(WithLevel(1, l => l with { ScorePercent = 100 }), Today));

	[Fact]
	public void BR_EVR_006_NonDecreasingScores_AreRejected() =>
		Assert.Contains("Scores must decrease from level 1 to level 3.",
			EvrRuleSetValidator.Validate(WithLevel(2, l => l with { ScorePercent = 95 }), Today));

	[Fact]
	public void BR_EVR_006_MissingScore_IsRejected() =>
		Assert.Contains("Levels 1 to 3 need a score.", EvrRuleSetValidator.Validate(WithLevel(2, l => l with { ScorePercent = null }), Today));

	[Fact]
	public void BR_EVR_006_ScoreAbove100_IsRejected() =>
		Assert.Contains("Scores must be above 0 and at most 100.", EvrRuleSetValidator.Validate(WithLevel(0, l => l with { ScorePercent = 101 }), Today));

	[Fact]
	public void BR_EVR_006_ZeroAbsenceBoundAtLevel1_IsRejected() =>
		Assert.Contains("The absences bound for level 1 must be at least 1.",
			EvrRuleSetValidator.Validate(WithLevel(0, l => l with { MinAbsences = 0 }), Today));

	[Fact]
	public void BR_EVR_006_ZeroLateMinutesBoundAtLevel1_IsValid() =>
		Assert.Empty(EvrRuleSetValidator.Validate(WithLevel(0, l => l with { MinLateMinutesExclusive = 0 }), Today));

	[Theory]
	[InlineData(null)]
	[InlineData("  ")]
	public void BR_EVR_006_MissingSanctionName_IsRejected(string? sanction) =>
		Assert.Contains("Every level needs a sanction name.", EvrRuleSetValidator.Validate(WithLevel(2, l => l with { SanctionName = sanction }), Today));
}
