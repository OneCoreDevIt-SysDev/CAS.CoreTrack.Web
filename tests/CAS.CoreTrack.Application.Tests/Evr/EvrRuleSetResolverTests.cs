using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-006 pure part (ruling R12): which rule set an enrolment is bound to. The module doc's acceptance cases.
/// The end-to-end version (through enrolment) is Task 2b's.
/// </summary>
public class EvrRuleSetResolverTests
{
	private static readonly RuleSetCandidate V1 = new(RuleSetId: 1, Version: 1, EffectiveDate: new DateOnly(2026, 1, 1), IsActive: true);
	private static readonly RuleSetCandidate V2 = new(RuleSetId: 2, Version: 2, EffectiveDate: new DateOnly(2026, 7, 1), IsActive: true);
	private static readonly RuleSetMapping V2ToDept19 = new(DepartmentId: 19, RuleSetId: 2);

	private static readonly DateOnly Aug1 = new(2026, 8, 1);

	[Fact]
	public void BR_EVR_006_OnlyGlobal_IsUsedByEveryDepartment() =>
		Assert.Equal(1, EvrRuleSetResolver.Resolve([V1], [], departmentId: 19, Aug1));

	// The plan's name: a mapped campaign uses its mapped set; an unmapped one uses the global set.
	[Fact]
	public void BR_EVR_006_campaign_rule_set()
	{
		Assert.Equal(2, EvrRuleSetResolver.Resolve([V1, V2], [V2ToDept19], departmentId: 19, Aug1));
		Assert.Equal(1, EvrRuleSetResolver.Resolve([V1, V2], [V2ToDept19], departmentId: 5, Aug1));
	}

	// R12: a mapped set that is not effective yet falls back to the effective global set.
	[Fact]
	public void BR_EVR_006_MappedSetNotYetEffective_FallsBackToGlobal() =>
		Assert.Equal(1, EvrRuleSetResolver.Resolve([V1, V2], [V2ToDept19], departmentId: 19, new DateOnly(2026, 6, 1)));

	// A set mapped to another department is not global: an unmapped department never picks it up.
	[Fact]
	public void BR_EVR_006_SetMappedElsewhere_IsNotGlobal()
	{
		var v3 = new RuleSetCandidate(3, 3, new DateOnly(2026, 7, 15), true);
		Assert.Equal(1, EvrRuleSetResolver.Resolve([V1, v3], [new RuleSetMapping(19, 3)], departmentId: 5, Aug1));
	}

	[Fact]
	public void BR_EVR_006_NoDepartment_UsesGlobal() =>
		Assert.Equal(1, EvrRuleSetResolver.Resolve([V1, V2], [V2ToDept19], departmentId: null, Aug1));

	// R12: latest EffectiveDate wins, then the highest Version.
	[Fact]
	public void BR_EVR_006_LaterEffectiveDateWins_ThenHigherVersion()
	{
		var v3March = new RuleSetCandidate(3, 3, new DateOnly(2026, 3, 1), true);
		var v2May = new RuleSetCandidate(2, 2, new DateOnly(2026, 5, 1), true);
		Assert.Equal(2, EvrRuleSetResolver.Resolve([v3March, v2May], [], 5, Aug1));

		var v4May = new RuleSetCandidate(4, 4, new DateOnly(2026, 5, 1), true);
		Assert.Equal(4, EvrRuleSetResolver.Resolve([v3March, v2May, v4May], [], 5, Aug1));
	}

	[Fact]
	public void BR_EVR_006_MappedSets_OrderTheSameWay()
	{
		var v3 = new RuleSetCandidate(3, 3, new DateOnly(2026, 7, 1), true);
		Assert.Equal(3, EvrRuleSetResolver.Resolve([V1, V2, v3], [V2ToDept19, new RuleSetMapping(19, 3)], 19, Aug1));
	}

	[Fact]
	public void BR_EVR_006_EffectiveOnTheStartDate_Counts() =>
		Assert.Equal(2, EvrRuleSetResolver.Resolve([V1, V2], [V2ToDept19], 19, new DateOnly(2026, 7, 1)));

	[Fact]
	public void BR_EVR_006_InactiveSet_IsNeverChosen()
	{
		var inactive = V2 with { IsActive = false };
		Assert.Equal(1, EvrRuleSetResolver.Resolve([V1, inactive], [V2ToDept19], 19, Aug1));
	}

	[Fact]
	public void BR_EVR_006_NoneEffective_IsNull_WithThe422Message()
	{
		Assert.Null(EvrRuleSetResolver.Resolve([V2], [V2ToDept19], 5, Aug1));
		Assert.Null(EvrRuleSetResolver.Resolve([V1], [], 5, new DateOnly(2025, 12, 31)));
		Assert.Equal("No rule set is effective on 2025-12-31.", EvrRuleSetResolver.NoRuleSetMessage(new DateOnly(2025, 12, 31)));
	}
}
