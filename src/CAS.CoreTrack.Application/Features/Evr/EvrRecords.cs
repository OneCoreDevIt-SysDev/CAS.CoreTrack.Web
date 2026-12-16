using System.Text.Json;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Records;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

// Shared machinery of the Trainee Attendance services (Plan 09 Tasks 2b-2d): who may do what beyond [HasPermission]
// (BR-EVR-001, ScopePolicies.Evr), the history rows, the rule set catalogue (BR-EVR-006) and the row factories ported
// from the old portal's Persistence/Helpers (EvrReportFactory, EvrCertificationFactory).

/// <summary>BR-EVR-001 checks the record scope cannot express (ScopePolicies.Evr holds the reach).</summary>
internal static class EvrAccess
{
	public const string ManagementOnlyMessage =
		"This Trainee Attendance action is for Administrators, Operations Managers and Business Process Managers only.";

	public const string NotAnEmployeeMessage =
		"Only HRIS employees can change CoreTrack data, and this login is not linked to one.";

	/// <summary>
	/// Detection and rule sets are run-wide: only a type that reaches every trainee (Admin, OM, BPM) may use them,
	/// whatever the grants say (the SFR3 precedent). 403 otherwise.
	/// </summary>
	public static async Task EnsureReachesAllAsync(this ICurrentUser user, CancellationToken ct)
	{
		var codes = await user.GetAccessTypeCodesAsync(ct);
		if (!codes.Any(code => ScopePolicies.Evr.ReachOf(code) == RecordReach.All))
			throw new ForbiddenException(ManagementOnlyMessage);
	}

	/// <summary>The caller's HRIS employee id; a write by a login with none is refused (403).</summary>
	public static async Task<int> ActorAsync(this ICurrentUser user, CancellationToken ct) =>
		await user.GetEmployeeIdAsync(ct) ?? throw new ForbiddenException(NotAnEmployeeMessage);

	/// <summary>
	/// Whether the caller reaches any trainee besides themselves (Team or All). BR-EVR-001: an Agent (reach Own) sees
	/// their own Issued/Signed EVRs only (2c's My EVRs), never the Tracker or a Trainee Detail - not even their own.
	/// </summary>
	public static async Task<bool> ReachesOthersAsync(this ICurrentUser user, CancellationToken ct)
	{
		var codes = await user.GetAccessTypeCodesAsync(ct);
		return codes.Any(code => ScopePolicies.Evr.ReachOf(code) is RecordReach.Team or RecordReach.TeamAndSubTeam
			or RecordReach.Department or RecordReach.All);
	}

	/// <summary>The enrolment as a scoped record: the trainee is the subject, never signed (an enrolment has no signature).</summary>
	public static ScopedRecord AsScoped(this EvrEnrolment enrolment) =>
		new(enrolment.EmployeeId, enrolment.CreatedBy, null, false);

	public static RecordRef Ref(int enrolmentId) => new("Trainee enrolment", enrolmentId);
}

/// <summary>evr.Histories.EntityType values (the old portal's).</summary>
internal static class EvrHistoryEntity
{
	public const string Enrolment = "Enrolment";
	public const string Evr = "Evr";
	public const string RuleSet = "RuleSet";
}

internal static class EvrHistories
{
	/// <summary>A history row; <paramref name="performedBy"/> null = the system (detection acting on its own, ruling R11).</summary>
	public static EvrHistory Create(string entityType, int entityId, string action, object? detail, int? performedBy, DateTime now) => new()
	{
		EntityType = entityType,
		EntityId = entityId,
		Action = action,
		Detail = detail is null ? null : JsonSerializer.Serialize(detail),
		PerformedBy = performedBy,
		// R16: PerformedAt is not stamped by the interceptor.
		PerformedAt = now
	};
}

/// <summary>Every rule set with its levels and department maps, loaded once per request (BR-EVR-006, ruling R12).</summary>
internal sealed class EvrRuleCatalogue
{
	private readonly Dictionary<int, EvrRuleSet> _byId;
	private readonly List<RuleSetCandidate> _candidates;
	private readonly List<RuleSetMapping> _maps;

	private EvrRuleCatalogue(List<EvrRuleSet> sets, List<EvrDepartmentRuleSetMap> maps)
	{
		_byId = sets.ToDictionary(s => s.RuleSetId);
		_candidates = sets.Select(s => new RuleSetCandidate(s.RuleSetId, s.Version, s.EffectiveDate, s.IsActive)).ToList();
		_maps = maps.Select(m => new RuleSetMapping(m.DepartmentId, m.RuleSetId)).ToList();
	}

	public bool IsEmpty => _byId.Count == 0;

	public IReadOnlyCollection<EvrRuleSet> All => _byId.Values;

	public static async Task<EvrRuleCatalogue> LoadAsync(IUnitOfWork uow, IQueryExecutor executor, CancellationToken ct)
	{
		var sets = await executor.ToListAsync(uow.Repository<EvrRuleSet>().Query(), ct);
		var levels = await executor.ToListAsync(uow.Repository<EvrRuleLevel>().Query(), ct);
		var maps = await executor.ToListAsync(uow.Repository<EvrDepartmentRuleSetMap>().Query(), ct);
		var levelsBySet = levels.ToLookup(l => l.RuleSetId);
		foreach (var set in sets)
		{
			set.Levels = levelsBySet[set.RuleSetId].OrderBy(l => l.Level).ToList();
			set.DepartmentMaps = maps.Where(m => m.RuleSetId == set.RuleSetId).ToList();
		}
		return new EvrRuleCatalogue(sets, maps);
	}

	public EvrRuleSet Get(int ruleSetId) =>
		_byId.TryGetValue(ruleSetId, out var set) ? set : throw new InvalidOperationException($"Rule set {ruleSetId} was not found.");

	/// <summary>R12: the campaign's effective mapped set, else the effective global set; null when none is effective.</summary>
	public EvrRuleSet? Resolve(int? departmentId, DateOnly startDate) =>
		EvrRuleSetResolver.Resolve(_candidates, _maps, departmentId, startDate) is { } id ? _byId[id] : null;
}

/// <summary>The HRIS directory (app.TraineeEmployeeView) and the Team Roster as the EVR services read them.</summary>
internal static class EvrPeople
{
	public static string NameOf(VwEvrTraineeEmployee? employee, int employeeId) =>
		employee is null ? $"Employee {employeeId}" : $"{employee.FirstName} {employee.LastName}".Trim();

	public static Task<VwEvrTraineeEmployee?> EmployeeAsync(IUnitOfWork uow, IQueryExecutor executor, int employeeId, CancellationToken ct) =>
		executor.FirstOrDefaultAsync(uow.Repository<VwEvrTraineeEmployee>().Query().Where(v => v.EmployeeId == employeeId), ct);

	public static async Task<Dictionary<int, VwEvrTraineeEmployee>> EmployeesAsync(
		IUnitOfWork uow, IQueryExecutor executor, IReadOnlyCollection<int> employeeIds, CancellationToken ct)
	{
		var ids = employeeIds.Distinct().ToList();
		if (ids.Count == 0) return [];
		var rows = await executor.ToListAsync(uow.Repository<VwEvrTraineeEmployee>().Query().Where(v => ids.Contains(v.EmployeeId)), ct);
		return rows.GroupBy(r => r.EmployeeId).ToDictionary(g => g.Key, g => g.First());
	}

	/// <summary>R13 (bv): the trainee's team is their current Team Roster team (ADR 0011), not the HRIS team.</summary>
	public static async Task<CurrentRosterTeam?> RosterTeamAsync(IUnitOfWork uow, IQueryExecutor executor, int employeeId, CancellationToken ct) =>
		(await RosterTeamNames.CurrentTeamsAsync(uow, executor, [employeeId], ct)).GetValueOrDefault(employeeId);
}

/// <summary>EVR rows from a level event (old Persistence/Helpers/EvrReportFactory.cs), Training policy only (R2).</summary>
internal static class EvrReportFactory
{
	public static string PolicyBasisFor(EvrRuleLevel level) =>
		string.IsNullOrWhiteSpace(level.CertificationEffectText)
			? $"OPS Training EVR Policy — Level {level.Level}"
			: $"OPS Training EVR Policy — Level {level.Level}: {level.CertificationEffectText}";

	/// <summary>
	/// A detection draft (EvrReportFactory.cs:20-55). The snapshot of position, department and team is frozen here
	/// (BR-EVR-002); the team is the roster team (R13). CreatedBy/CreatedAt are the interceptor's.
	/// </summary>
	public static EvrReport FromLevelEvent(
		EvrEnrolment enrolment, EvrLevelEvent levelEvent, EvrRuleLevel ruleLevel, RuleSetSnapshot rules,
		VwEvrTraineeEmployee? employee, string? teamName, string? supersededLevels, string referenceCode)
	{
		var score = EvrDetection.ComputeScore(levelEvent.Level, rules);
		return new EvrReport
		{
			EnrolmentId = enrolment.EnrolmentId,
			EmployeeId = enrolment.EmployeeId,
			LevelEvent = levelEvent,
			ReferenceCode = referenceCode,
			Level = levelEvent.Level,
			PreviousLevel = levelEvent.PreviousLevel,
			SkippedLevels = levelEvent.SkippedLevels,
			SupersededLevels = supersededLevels,
			TriggerCounters = levelEvent.TriggerCounters,
			AbsenceCount = levelEvent.AbsenceCount,
			LateCount = levelEvent.LateCount,
			LateMinutesTotal = levelEvent.LateMinutesTotal,
			ScorePercent = score.Percent,
			ScorePoints = score.Points,
			OccurrenceDatesJson = levelEvent.OccurrenceDatesJson,
			SanctionName = ruleLevel.SanctionName,
			PolicyBasis = PolicyBasisFor(ruleLevel),
			Status = EvrReportStatus.DraftReady,
			MemoStatus = EvrMemoStatus.None,
			EmployeePosition = employee?.Position,
			DepartmentName = employee?.DepartmentName,
			TeamName = teamName
		};
	}

	/// <summary>
	/// A manual EVR (old EvrReportFactory.cs:105-144, Training only): the trainee's current counters and occurrence
	/// dates, TriggerCounters "Manual", no level event. The snapshot is frozen here (BR-EVR-002); the team is the roster team (R13).
	/// </summary>
	public static EvrReport FromManual(
		EvrEnrolment enrolment, EvrRuleLevel ruleLevel, RuleSetSnapshot rules, VwEvrTraineeEmployee? employee, string? teamName,
		IEnumerable<OccurrenceDate> occurrences, string justification, string? sanctionOverride, string referenceCode)
	{
		var status = enrolment.TraineeStatus;
		var score = EvrDetection.ComputeScore(ruleLevel.Level, rules);
		return new EvrReport
		{
			EnrolmentId = enrolment.EnrolmentId,
			EmployeeId = enrolment.EmployeeId,
			ReferenceCode = referenceCode,
			Level = ruleLevel.Level,
			PreviousLevel = status?.CurrentLevel ?? 0,
			TriggerCounters = "Manual",
			AbsenceCount = status?.AbsenceCount ?? 0,
			LateCount = status?.LateCount ?? 0,
			LateMinutesTotal = status?.LateMinutesTotal ?? 0,
			ScorePercent = score.Percent,
			ScorePoints = score.Points,
			OccurrenceDatesJson = OccurrenceDatesJson(occurrences.OrderBy(o => o.Date)),
			SanctionName = ruleLevel.SanctionName,
			PolicyBasis = PolicyBasisFor(ruleLevel),
			SanctionOverride = string.IsNullOrWhiteSpace(sanctionOverride) ? null : sanctionOverride.Trim(),
			IsManual = true,
			ManualJustification = justification.Trim(),
			Status = EvrReportStatus.DraftReady,
			MemoStatus = EvrMemoStatus.None,
			EmployeePosition = employee?.Position,
			DepartmentName = employee?.DepartmentName,
			TeamName = teamName
		};
	}

	/// <summary>The occurrence dates as stored: <c>[{"date":"yyyy-MM-dd","type":"Absence"}]</c> (EvrReportFactory.cs:57-58).</summary>
	public static string OccurrenceDatesJson(IEnumerable<OccurrenceDate> dates) =>
		JsonSerializer.Serialize(dates.Select(d => new { date = d.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), type = d.Type }));

	/// <summary>A pending event follows the current counts (EvrReportFactory.cs:62-80). True when anything changed.</summary>
	public static bool RefreshEvent(EvrLevelEvent levelEvent, TriggerCounter triggers, Counters counters, IReadOnlyList<OccurrenceDate> dates)
	{
		var triggerText = triggers.ToString();
		var datesJson = OccurrenceDatesJson(dates);
		if (levelEvent.TriggerCounters == triggerText
			&& levelEvent.AbsenceCount == counters.Absences
			&& levelEvent.LateCount == counters.LateCount
			&& levelEvent.LateMinutesTotal == counters.LateMinutes
			&& levelEvent.OccurrenceDatesJson == datesJson)
			return false;

		levelEvent.TriggerCounters = triggerText;
		levelEvent.AbsenceCount = counters.Absences;
		levelEvent.LateCount = counters.LateCount;
		levelEvent.LateMinutesTotal = counters.LateMinutes;
		levelEvent.OccurrenceDatesJson = datesJson;
		return true;
	}

	/// <summary>
	/// A replaceable draft re-copies its event (EvrReportFactory.cs:85-110): never the code, sanction, policy basis,
	/// snapshot, overrides or notes. True when anything changed.
	/// </summary>
	public static bool RefreshDraft(EvrReport report, EvrLevelEvent levelEvent, RuleSetSnapshot rules)
	{
		var score = EvrDetection.ComputeScore(levelEvent.Level, rules);
		if (report.PreviousLevel == levelEvent.PreviousLevel
			&& report.SkippedLevels == levelEvent.SkippedLevels
			&& report.TriggerCounters == levelEvent.TriggerCounters
			&& report.AbsenceCount == levelEvent.AbsenceCount
			&& report.LateCount == levelEvent.LateCount
			&& report.LateMinutesTotal == levelEvent.LateMinutesTotal
			&& report.ScorePercent == score.Percent
			&& report.ScorePoints == score.Points
			&& report.OccurrenceDatesJson == levelEvent.OccurrenceDatesJson)
			return false;

		report.PreviousLevel = levelEvent.PreviousLevel;
		report.SkippedLevels = levelEvent.SkippedLevels;
		report.TriggerCounters = levelEvent.TriggerCounters;
		report.AbsenceCount = levelEvent.AbsenceCount;
		report.LateCount = levelEvent.LateCount;
		report.LateMinutesTotal = levelEvent.LateMinutesTotal;
		report.ScorePercent = score.Percent;
		report.ScorePoints = score.Points;
		report.OccurrenceDatesJson = levelEvent.OccurrenceDatesJson;
		return true;
	}
}

/// <summary>DRAFT-YYYY-NNNN codes for one save (old EvrDraftSequence.cs): the max over every row, Cancelled included (R11, R17).</summary>
internal sealed class EvrDraftSequence(IUnitOfWork uow, IQueryExecutor executor, int year)
{
	private int? _last;

	public async Task<string> NextAsync(CancellationToken ct)
	{
		if (_last is null)
		{
			var prefix = EvrReferenceCode.PrefixFor(EvrReferenceCode.DraftPrefix, year);
			var codes = await executor.ToListAsync(
				uow.Repository<EvrReport>().Query().Where(r => r.ReferenceCode.StartsWith(prefix)).Select(r => r.ReferenceCode), ct);
			_last = EvrReferenceCode.MaxSequence(prefix, codes);
		}
		_last++;
		return EvrReferenceCode.Format(EvrReferenceCode.DraftPrefix, year, _last.Value);
	}
}

/// <summary>The frozen certification summary (old EvrCertificationFactory.cs). The team is the roster team (R13).</summary>
internal static class EvrCertificationFactory
{
	public static EvrCertificationSummary Create(
		EvrEnrolment enrolment, VwEvrTraineeEmployee? employee, CurrentRosterTeam? team, RuleSetSnapshot rules,
		CertificationValues values, DateOnly evaluatedThrough, int? runId, DateTime now)
	{
		var periodEnd = EvrPeriodRules.EffectiveEnd(enrolment.WindowEnd, enrolment.PeriodEndDate);
		var endedEarly = periodEnd < enrolment.WindowEnd;
		var summary = new EvrCertificationSummary
		{
			EnrolmentId = enrolment.EnrolmentId,
			EmployeeId = enrolment.EmployeeId,
			TraineeName = EvrPeople.NameOf(employee, enrolment.EmployeeId),
			Eid = employee?.Eid,
			DepartmentId = employee?.DepartmentId ?? 0,
			DepartmentName = employee?.DepartmentName,
			TeamId = team?.TeamId,
			TeamName = team?.TeamName,
			Position = employee?.Position,
			WindowStart = enrolment.WindowStart,
			WindowEnd = enrolment.WindowEnd,
			PeriodEnd = periodEnd,
			EndType = endedEarly ? EvrEndType.EndedEarly : EvrEndType.Completed,
			EndReason = endedEarly ? enrolment.EndReason : null,
			RuleSetId = rules.RuleSetId,
			RuleSetVersion = rules.Version,
			EvaluatedThrough = evaluatedThrough,
			// R16: not stamped by the interceptor.
			FinalisedAt = now,
			FinalisedRunId = runId
		};
		ApplyValues(summary, values);
		return summary;
	}

	public static void ApplyValues(EvrCertificationSummary summary, CertificationValues values)
	{
		summary.FinalLevel = values.FinalLevel;
		summary.SanctionName = values.SanctionName;
		summary.ScorePercent = values.ScorePercent;
		summary.ScorePoints = values.ScorePoints;
		summary.AbsenceCount = values.AbsenceCount;
		summary.LateCount = values.LateCount;
		summary.LateMinutesTotal = values.LateMinutesTotal;
		summary.TriggerCounters = values.TriggerCounters;
	}
}
