namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>An <c>evr.RuleSets</c> row, as the resolver reads it.</summary>
public sealed record RuleSetCandidate(int RuleSetId, int Version, DateOnly EffectiveDate, bool IsActive);

/// <summary>An <c>evr.DepartmentRuleSetMap</c> row: <see cref="RuleSetId"/> is mapped to the campaign (HRIS department) <see cref="DepartmentId"/>.</summary>
public sealed record RuleSetMapping(int DepartmentId, int RuleSetId);

/// <summary>
/// BR-EVR-006 (ruling R12): the rule set an enrolment is bound to for a start date. Effective = <c>IsActive</c> and
/// <c>EffectiveDate</c> on or before the start date. A campaign with an effective set mapped to its department uses
/// it; otherwise (no map row, or none of its mapped sets effective yet) the effective global set is used, a global set
/// being one with no map row at all. Within either group: latest <c>EffectiveDate</c>, then highest <c>Version</c>.
/// NEW in CoreTrack: the old portal took the latest active effective set by Version only, with no map
/// (Persistence/Repositories/EvrRuleSetRepository.cs:17-23); the design file's SQL (EVR_Attendance_Schema.sql:64-84)
/// would have given a mapped department no fallback, which R12 replaces.
/// </summary>
public static class EvrRuleSetResolver
{
	/// <summary>The chosen <c>RuleSetId</c>, or null when no mapped or global set is effective (the caller answers 422 <see cref="NoRuleSetMessage"/>).</summary>
	/// <param name="ruleSets">Every rule set (the resolver filters active and effective).</param>
	/// <param name="maps">Every <c>evr.DepartmentRuleSetMap</c> row (needed to tell global sets from mapped ones).</param>
	/// <param name="departmentId">The trainee's department, or null (then only global sets apply).</param>
	/// <param name="startDate">The enrolment's start date (window start).</param>
	public static int? Resolve(IEnumerable<RuleSetCandidate> ruleSets, IEnumerable<RuleSetMapping> maps, int? departmentId, DateOnly startDate)
	{
		var mapList = maps.ToList();
		var effective = ruleSets.Where(r => r.IsActive && r.EffectiveDate <= startDate).ToList();

		var mappedHere = departmentId is { } dept
			? effective.Where(r => mapList.Any(m => m.RuleSetId == r.RuleSetId && m.DepartmentId == dept)).ToList()
			: [];
		var candidates = mappedHere.Count > 0
			? mappedHere
			: effective.Where(r => mapList.All(m => m.RuleSetId != r.RuleSetId)).ToList();

		return candidates
			.OrderByDescending(r => r.EffectiveDate)
			.ThenByDescending(r => r.Version)
			.Select(r => (int?)r.RuleSetId)
			.FirstOrDefault();
	}

	/// <summary>BR-EVR-006: the 422 text when no set is effective (the old wording, EvrEnrolmentService.cs:103).</summary>
	public static string NoRuleSetMessage(DateOnly date) => $"No rule set is effective on {date:yyyy-MM-dd}.";
}
