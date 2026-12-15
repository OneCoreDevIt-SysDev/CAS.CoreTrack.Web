namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.RuleSets - a versioned set of attendance rules. Not IAuditableRecord: the table has CreatedBy / CreatedAt
/// only (no UpdatedBy / UpdatedAt). The interceptor still stamps CreatedBy; the service sets CreatedAt.
/// IsActive = available on the frontend (ADR 0002).
/// </summary>
public class EvrRuleSet
{
	public int RuleSetId { get; set; }

	// Version
	public int Version { get; set; }
	public DateOnly EffectiveDate { get; set; }

	// Rule parameters
	public int GraceMinutes { get; set; }
	public int SettlementDays { get; set; }
	public decimal ScoreWeightPercent { get; set; }
	public bool DraftOnSameLevelOccurrence { get; set; }

	// Availability
	public bool IsActive { get; set; } = true;

	// Audit (INT NOT NULL; HRIS employee id)
	public int CreatedBy { get; set; }
	public DateTime CreatedAt { get; set; }

	public ICollection<EvrRuleLevel> Levels { get; set; } = new List<EvrRuleLevel>();
	public ICollection<EvrDepartmentRuleSetMap> DepartmentMaps { get; set; } = new List<EvrDepartmentRuleSetMap>();
}
