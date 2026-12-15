namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>evr.RuleLevels - one level of a rule set (thresholds and the sanction). Level &gt;= 1; the rule set decides how many.</summary>
public class EvrRuleLevel
{
	public int RuleLevelId { get; set; }
	public int RuleSetId { get; set; }
	public int Level { get; set; }

	// Triggers (NULL = that counter does not trigger this level)
	public int? MinAbsences { get; set; }
	public int? MinLateCount { get; set; }
	public int? MinLateMinutesExclusive { get; set; }
	public decimal? ScorePercent { get; set; }

	// Outcome
	public string SanctionName { get; set; } = null!;
	public string? CertificationEffectText { get; set; }

	public EvrRuleSet RuleSet { get; set; } = null!;
}
