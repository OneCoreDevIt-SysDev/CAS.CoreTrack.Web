namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.DepartmentRuleSetMap - "just in case" mapping of a department to a rule set. No rows = the effective global
/// set applies (R12). DepartmentId has no FK (cross-schema pass).
/// </summary>
public class EvrDepartmentRuleSetMap
{
	public int MapId { get; set; }
	public int DepartmentId { get; set; }
	public int RuleSetId { get; set; }

	public EvrRuleSet RuleSet { get; set; } = null!;
}
