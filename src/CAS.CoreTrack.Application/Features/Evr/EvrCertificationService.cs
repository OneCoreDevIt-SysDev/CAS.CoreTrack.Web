using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Certification Summary (old EvrCertificationService): one row per trainee in scope (BR-EVR-001), frozen once
/// detection finalised the period, live while it runs; Admin recompute of a frozen summary (BR-EVR-006). The Excel
/// export is not in Task 2b (no spreadsheet writer in Infrastructure yet).
/// </summary>
public sealed class EvrCertificationService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock) : IEvrCertificationService
{
	public const string NoSummaryMessage = "This trainee has no certification summary yet.";

	private static readonly string[] HistoryActions = ["Finalised", "PeriodEndedEarly", "SummaryRecomputed", EvrExtensionRules.HistoryAction];

	public async Task<ApiResponse<List<EvrCertificationRowDto>>> ListAsync(EvrCertificationFilter filter, CancellationToken ct = default)
	{
		if (!await currentUser.ReachesOthersAsync(ct)) return ApiResponses.Ok(new List<EvrCertificationRowDto>());

		// BR-EVR-008: an Excluded trainee left the Tracker and has no certification. R39: never the caller's own enrolment.
		var query = await scope.ApplyAsync(
			uow.Repository<EvrEnrolment>().Query().Where(e => e.Status != EvrEnrolmentStatus.Excluded).NotAbout(await currentUser.GetEmployeeIdAsync(ct)),
			ScopePolicies.Evr, e => e.EmployeeId, ct);
		if (filter.TeamId is { } team)
		{
			var members = RosterTeamNames.MemberIds(uow, team);
			query = query.Where(e => members.Contains(e.EmployeeId));
		}
		var enrolments = await executor.ToListAsync(query, ct);
		var rows = await RowsAsync(enrolments, ct);

		var search = filter.Search?.Trim();
		var filtered = rows
			.Where(r => filter.DepartmentId is null || r.DepartmentId == filter.DepartmentId)
			.Where(r => filter.PeriodEndFrom is null || r.PeriodEnd >= filter.PeriodEndFrom)
			.Where(r => filter.PeriodEndTo is null || r.PeriodEnd <= filter.PeriodEndTo)
			.Where(r => filter.HiredFrom is null || r.DateHired >= filter.HiredFrom)
			.Where(r => filter.HiredTo is null || r.DateHired <= filter.HiredTo)
			.Where(r => string.IsNullOrWhiteSpace(filter.EndType) || string.Equals(r.EndType, filter.EndType.Trim(), StringComparison.OrdinalIgnoreCase))
			.Where(r => filter.FinalLevel is null || r.FinalLevel == filter.FinalLevel)
			.Where(r => EvrDayStage.Matches(filter.Stage, r.DayNumber))
			.Where(r => string.IsNullOrEmpty(search)
				|| r.TraineeName.Contains(search, StringComparison.OrdinalIgnoreCase)
				|| (r.Eid?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
			.OrderBy(r => r.PeriodEnd).ThenBy(r => r.TraineeName)
			.ToList();
		return ApiResponses.Ok(filtered);
	}

	public async Task<ApiResponse<EvrCertificationDetailDto>> GetAsync(int enrolmentId, CancellationToken ct = default)
	{
		var reference = new RecordRef("Certification summary", enrolmentId);
		if (!await currentUser.ReachesOthersAsync(ct)) throw reference.NotFound();
		var enrolment = await executor.FirstOrDefaultAsync(uow.Repository<EvrEnrolment>().Query().Where(e => e.EnrolmentId == enrolmentId), ct);
		await scope.EnsureCanViewAsync(ScopePolicies.Evr, reference, enrolment?.AsScoped(), ct);
		// R39: the caller's own enrolment answers as a missing one.
		if (enrolment.IsHiddenFrom(await currentUser.GetEmployeeIdAsync(ct))) throw reference.NotFound();
		return ApiResponses.Ok(await DetailAsync(enrolmentId, ct));
	}

	public async Task<ApiResponse<EvrCertificationDetailDto>> RecomputeAsync(int enrolmentId, RecomputeEvrCertificationRequest request,
		CancellationToken ct = default)
	{
		// evr.settings (Admin); the reach check keeps a mis-granted type out (BR-EVR-006).
		await currentUser.EnsureReachesAllAsync(ct);
		var actor = await currentUser.ActorAsync(ct);
		var summary = await uow.Repository<EvrCertificationSummary>().GetTrackedAsync(s => s.EnrolmentId == enrolmentId, ct)
			?? throw new NotFoundException(NoSummaryMessage);
		var enrolment = await executor.FirstOrDefaultAsync(uow.Repository<EvrEnrolment>().Query().Where(e => e.EnrolmentId == enrolmentId), ct);
		await scope.EnsureCanEditAsync(ScopePolicies.Evr, new RecordRef("Certification summary", enrolmentId), enrolment?.AsScoped(), ct);

		// The enrolment's own rule set, as at finalisation (BR-EVR-006: a new version never changes a summary's rules).
		var rules = (await EvrRuleCatalogue.LoadAsync(uow, executor, ct)).Get(enrolment!.RuleSetId).ToSnapshot();
		var (employeeId, start, end) = (summary.EmployeeId, summary.WindowStart, summary.PeriodEnd);
		var rows = await executor.ToListAsync(uow.Repository<VwEvrShiftAttendanceLog>().Query()
			.Where(r => r.EmployeeId == employeeId && (r.MnlShiftDate ?? r.ShiftDate) >= start && (r.MnlShiftDate ?? r.ShiftDate) <= end), ct);

		var before = Snapshot(summary);
		EvrCertificationFactory.ApplyValues(summary, EvrCertification.Evaluate(rows.Select(r => r.ToRow()), rules));
		var now = clock.Now;
		summary.EvaluatedThrough = summary.PeriodEnd;
		summary.RecomputeCount += 1;
		summary.LastRecomputedBy = actor;
		// R16: not stamped by the interceptor.
		summary.LastRecomputedAt = now;
		summary.LastRecomputeReason = request.Reason!.Trim();
		await uow.Repository<EvrHistory>().AddAsync(EvrHistories.Create(EvrHistoryEntity.Enrolment, enrolmentId, "SummaryRecomputed",
			new { reason = summary.LastRecomputeReason, before, after = Snapshot(summary) }, actor, now), ct);
		await uow.SaveChangesAsync(ct);

		return ApiResponses.Ok(await DetailAsync(enrolmentId, ct), "Certification summary recomputed.");
	}

	private async Task<EvrCertificationDetailDto> DetailAsync(int enrolmentId, CancellationToken ct)
	{
		var summary = await executor.FirstOrDefaultAsync(uow.Repository<EvrCertificationSummary>().Query().Where(s => s.EnrolmentId == enrolmentId), ct)
			?? throw new NotFoundException(NoSummaryMessage);
		var employee = await EvrPeople.EmployeeAsync(uow, executor, summary.EmployeeId, ct);
		var counts = await CountsAsync([enrolmentId], ct);
		var history = await executor.ToListAsync(uow.Repository<EvrHistory>().Query()
			.Where(h => h.EntityType == EvrHistoryEntity.Enrolment && h.EntityId == enrolmentId && HistoryActions.Contains(h.Action))
			.OrderBy(h => h.PerformedAt).ThenBy(h => h.HistoryId), ct);

		var row = WithCounts(ToRow(summary, employee?.DateHired), counts.GetValueOrDefault(enrolmentId));
		return new EvrCertificationDetailDto
		{
			CertificationSummaryId = row.CertificationSummaryId, EnrolmentId = row.EnrolmentId, EmployeeId = row.EmployeeId,
			Eid = row.Eid, TraineeName = row.TraineeName, DepartmentId = row.DepartmentId, DepartmentName = row.DepartmentName,
			TeamId = row.TeamId, TeamName = row.TeamName, Position = row.Position, DateHired = row.DateHired,
			WindowStart = row.WindowStart, WindowEnd = row.WindowEnd, PeriodEnd = row.PeriodEnd, DayNumber = row.DayNumber,
			WindowDays = row.WindowDays, EndType = row.EndType, EndReason = row.EndReason, RuleSetVersion = row.RuleSetVersion,
			FinalLevel = row.FinalLevel, SanctionName = row.SanctionName, ScorePercent = row.ScorePercent, ScorePoints = row.ScorePoints,
			AbsenceCount = row.AbsenceCount, LateCount = row.LateCount, LateMinutesTotal = row.LateMinutesTotal,
			TriggerCounters = row.TriggerCounters, IsFinalised = row.IsFinalised, HasBeenEvaluated = row.HasBeenEvaluated,
			EvaluatedThrough = row.EvaluatedThrough, FinalisedAt = row.FinalisedAt, RecomputeCount = row.RecomputeCount,
			LastRecomputedAt = row.LastRecomputedAt, LastRecomputeReason = row.LastRecomputeReason, EvrsIssued = row.EvrsIssued,
			EvrsSigned = row.EvrsSigned, EvrsOpen = row.EvrsOpen, EvrsCancelled = row.EvrsCancelled, HighestLevelIssued = row.HighestLevelIssued,
			History = history.Select(h => new EvrHistoryDto { Action = h.Action, Detail = h.Detail, PerformedBy = h.PerformedBy, PerformedAt = h.PerformedAt }).ToList()
		};
	}

	/// <summary>Frozen rows for finalised enrolments, live rows (current counters, rule set and HRIS/roster names) otherwise.</summary>
	private async Task<List<EvrCertificationRowDto>> RowsAsync(IReadOnlyList<EvrEnrolment> enrolments, CancellationToken ct)
	{
		if (enrolments.Count == 0) return [];
		var ids = enrolments.Select(e => e.EnrolmentId).ToList();
		var summaries = (await executor.ToListAsync(uow.Repository<EvrCertificationSummary>().Query().Where(s => ids.Contains(s.EnrolmentId)), ct))
			.ToDictionary(s => s.EnrolmentId);
		var statuses = (await executor.ToListAsync(uow.Repository<EvrTraineeStatus>().Query().Where(s => ids.Contains(s.EnrolmentId)), ct))
			.ToDictionary(s => s.EnrolmentId);
		var employeeIds = enrolments.Select(e => e.EmployeeId).ToList();
		var people = await EvrPeople.EmployeesAsync(uow, executor, employeeIds, ct);
		var teams = await RosterTeamNames.CurrentTeamsAsync(uow, executor, employeeIds, ct);
		var counts = await CountsAsync(ids, ct);
		var catalogue = await EvrRuleCatalogue.LoadAsync(uow, executor, ct);
		var today = DateOnly.FromDateTime(clock.Now);

		return enrolments.Select(e =>
		{
			people.TryGetValue(e.EmployeeId, out var person);
			if (summaries.TryGetValue(e.EnrolmentId, out var summary))
				return WithCounts(ToRow(summary, person?.DateHired), counts.GetValueOrDefault(e.EnrolmentId));

			teams.TryGetValue(e.EmployeeId, out var team);
			statuses.TryGetValue(e.EnrolmentId, out var status);
			var rules = catalogue.Get(e.RuleSetId);
			var values = EvrCertification.FromCounters(
				new Counters(status?.AbsenceCount ?? 0, status?.LateCount ?? 0, status?.LateMinutesTotal ?? 0), rules.ToSnapshot());
			var periodEnd = EvrPeriodRules.EffectiveEnd(e.WindowEnd, e.PeriodEndDate);
			return WithCounts(new EvrCertificationRowDto
			{
				EnrolmentId = e.EnrolmentId,
				EmployeeId = e.EmployeeId,
				Eid = person?.Eid,
				TraineeName = EvrPeople.NameOf(person, e.EmployeeId),
				DepartmentId = person?.DepartmentId,
				DepartmentName = person?.DepartmentName,
				TeamId = team?.TeamId,
				TeamName = team?.TeamName,
				Position = person?.Position,
				DateHired = person?.DateHired,
				WindowStart = e.WindowStart,
				WindowEnd = e.WindowEnd,
				PeriodEnd = periodEnd,
				DayNumber = EvrPeriodRules.DayNumber(e.WindowStart, e.WindowEnd, today),
				WindowDays = EvrPeriodRules.WindowDays(e.WindowStart, e.WindowEnd),
				EndType = EvrEndType.Live(periodEnd, today),
				EndReason = e.EndReason,
				RuleSetVersion = rules.Version,
				FinalLevel = values.FinalLevel,
				SanctionName = values.SanctionName,
				ScorePercent = values.ScorePercent,
				ScorePoints = values.ScorePoints,
				AbsenceCount = values.AbsenceCount,
				LateCount = values.LateCount,
				LateMinutesTotal = values.LateMinutesTotal,
				TriggerCounters = values.TriggerCounters,
				IsFinalised = false,
				HasBeenEvaluated = status is not null,
				EvaluatedThrough = status?.EvaluatedThroughDate
			}, counts.GetValueOrDefault(e.EnrolmentId));
		}).ToList();
	}

	private async Task<Dictionary<int, EvrCounts>> CountsAsync(IReadOnlyList<int> enrolmentIds, CancellationToken ct)
	{
		var ids = enrolmentIds.ToList();
		var reports = await executor.ToListAsync(uow.Repository<EvrReport>().Query().Where(r => ids.Contains(r.EnrolmentId))
			.Select(r => new { r.EnrolmentId, r.Status, r.Level }), ct);
		return reports.GroupBy(r => r.EnrolmentId).ToDictionary(g => g.Key, g => EvrCertification.CountEvrs(g.Select(r => (r.Status, r.Level))));
	}

	private static EvrCertificationRowDto WithCounts(EvrCertificationRowDto row, EvrCounts? counts) => counts is null ? row : row with
	{
		EvrsIssued = counts.Issued,
		EvrsSigned = counts.Signed,
		EvrsOpen = counts.Open,
		EvrsCancelled = counts.Cancelled,
		HighestLevelIssued = counts.HighestLevelIssued
	};

	/// <summary>A frozen summary as a row (also the Trainee Detail's certification card).</summary>
	internal static EvrCertificationRowDto ToRow(EvrCertificationSummary s, DateOnly? dateHired) => new()
	{
		CertificationSummaryId = s.CertificationSummaryId,
		EnrolmentId = s.EnrolmentId,
		EmployeeId = s.EmployeeId,
		Eid = s.Eid,
		TraineeName = s.TraineeName,
		DepartmentId = s.DepartmentId,
		DepartmentName = s.DepartmentName,
		TeamId = s.TeamId,
		TeamName = s.TeamName,
		Position = s.Position,
		DateHired = dateHired,
		WindowStart = s.WindowStart,
		WindowEnd = s.WindowEnd,
		PeriodEnd = s.PeriodEnd,
		DayNumber = EvrPeriodRules.WindowDays(s.WindowStart, s.PeriodEnd),
		WindowDays = EvrPeriodRules.WindowDays(s.WindowStart, s.WindowEnd),
		EndType = s.EndType,
		EndReason = s.EndReason,
		RuleSetVersion = s.RuleSetVersion,
		FinalLevel = s.FinalLevel,
		SanctionName = s.SanctionName,
		ScorePercent = s.ScorePercent,
		ScorePoints = s.ScorePoints,
		AbsenceCount = s.AbsenceCount,
		LateCount = s.LateCount,
		LateMinutesTotal = s.LateMinutesTotal,
		TriggerCounters = s.TriggerCounters,
		IsFinalised = true,
		HasBeenEvaluated = true,
		EvaluatedThrough = s.EvaluatedThrough,
		FinalisedAt = s.FinalisedAt,
		RecomputeCount = s.RecomputeCount,
		LastRecomputedAt = s.LastRecomputedAt,
		LastRecomputeReason = s.LastRecomputeReason
	};

	private static object Snapshot(EvrCertificationSummary s) =>
		new { s.FinalLevel, s.SanctionName, s.ScorePercent, s.ScorePoints, s.AbsenceCount, s.LateCount, s.LateMinutesTotal, s.TriggerCounters };

}
