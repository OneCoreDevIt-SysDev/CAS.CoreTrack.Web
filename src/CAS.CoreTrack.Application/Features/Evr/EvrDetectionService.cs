using System.Text.Json;
using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Scorecards;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-003 detection, on demand only (ruling R5: TriggerType Manual). Port of the old portal's
/// Persistence/Applications/EvrDetectionService.cs without the CWD pass (R2): one run at a time, auto-enrolment, then
/// one save per trainee applying <see cref="EvrTraineePlanner"/>'s decisions in the old order, then the Level 4 alert
/// (BR-EVR-005). Drafts are cancelled by the system, never deleted (R11, BR-EVR-008).
/// </summary>
public sealed class EvrDetectionService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IDateTimeProvider clock,
	IApplicationSettingsService settings,
	IEmailSender email,
	IEmailTemplate emailTemplate,
	IEmailLinks links,
	ILogger<EvrDetectionService> logger) : IEvrDetectionService
{
	public const string AlreadyRunningMessage = "A detection run is already in progress. Try again in a few minutes.";
	public const string NoRuleSetMessage = "No rule set exists. Create a rule set before running detection.";

	/// <summary>R41 (SEC L5): the ErrorsJson text of a trainee that failed; the exception itself goes to the log only.</summary>
	public static string TraineeFailedMessage(int enrolmentId) => $"Enrolment {enrolmentId}: could not be processed; see the server log.";

	/// <summary>R41: the ErrorsJson text of a trainee whose EVR changed during the run (the unit of work's concurrency 409).</summary>
	public static string TraineeChangedMessage(int enrolmentId) =>
		$"Enrolment {enrolmentId}: an EVR of this trainee changed during the run; the next run checks it again.";

	/// <summary>R41: the ErrorsJson text of a run that failed outright.</summary>
	public const string RunFailedMessage = "Run failed; see the server log.";

	// Old EvrDetectionService.cs: a run still Running after this long is a crashed one.
	private static readonly TimeSpan StaleLockAge = TimeSpan.FromHours(2);

	private sealed record DraftOutcome(int Created, int Updated, int Removed, int Superseded);

	private sealed record TraineeOutcome(int EventsCreated, int EventsFlagged, int EventsWithdrawn, DraftOutcome Drafts, bool Finalised);

	public async Task<ApiResponse<EvrDetectionRunDto>> RunAsync(RunEvrDetectionRequest request, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		var actor = await currentUser.ActorAsync(ct);
		var now = clock.Now;
		var today = DateOnly.FromDateTime(now);

		var catalogue = await EvrRuleCatalogue.LoadAsync(uow, executor, ct);
		// The old 422; CoreTrack maps no 422, and "nothing to run with" is a state conflict.
		if (catalogue.IsEmpty) throw new ConflictException(NoRuleSetMessage);

		// The old R-A: a manual end past the last settled day is clamped, never rejected; the run records the clamped
		// end. The trainee scope below still uses the requested end (each trainee applies its own cutoff).
		var rangeEnd = request.RangeEnd;
		if (catalogue.Resolve(request.DepartmentId, today) is { } current)
		{
			var settled = EvrDetection.Cutoff(request.RangeEnd, today, current.SettlementDays);
			if (settled >= request.RangeStart) rangeEnd = settled;
		}

		// 1. Lock: UX_DetectionRuns_SingleRunning allows one Running row; a stale one is failed first.
		var running = await executor.FirstOrDefaultAsync(
			uow.Repository<EvrDetectionRun>().Query().Where(r => r.Status == EvrDetectionRunStatus.Running), ct);
		if (running is not null)
		{
			if (now - running.StartedAt < StaleLockAge) throw new ConflictException(AlreadyRunningMessage);
			var stale = await uow.Repository<EvrDetectionRun>().GetByIdAsync(running.DetectionRunId, ct)
				?? throw new ConflictException(AlreadyRunningMessage);
			stale.Status = EvrDetectionRunStatus.Failed;
			stale.FinishedAt = now;
			stale.ErrorsJson = JsonSerializer.Serialize(new[] { "Marked failed: still running after 2 hours." });
			await uow.SaveChangesAsync(ct);
		}

		var run = new EvrDetectionRun
		{
			TriggerType = EvrTriggerType.Manual,
			RangeStart = request.RangeStart,
			RangeEnd = rangeEnd,
			DepartmentId = request.DepartmentId,
			TeamId = request.TeamId,
			Status = EvrDetectionRunStatus.Running,
			StartedBy = actor,
			StartedAt = now
		};
		try
		{
			await uow.Repository<EvrDetectionRun>().AddAsync(run, ct);
			await uow.SaveChangesAsync(ct);
		}
		catch (UniqueConstraintException)
		{
			// Another run started between the check and this insert.
			uow.DiscardChanges();
			throw new ConflictException(AlreadyRunningMessage);
		}

		var runId = run.DetectionRunId;
		var errors = new List<string>();
		int processed = 0, created = 0, flagged = 0, withdrawn = 0, finalised = 0;
		int draftsCreated = 0, draftsUpdated = 0, draftsRemoved = 0, draftsSuperseded = 0;
		var failed = false;

		// The run goes on past the request: a client that disconnects must not leave a Running row behind.
		var work = CancellationToken.None;
		try
		{
			// 2. Enrolment sync, in the run's scope.
			errors.AddRange(await SyncAutoEnrolmentsAsync(today, actor, request.DepartmentId, request.TeamId, catalogue, work));
			uow.DiscardChanges();

			// 3. Scope, then 4. one save per trainee (BR-EVR-003): a failure leaves the others' results standing.
			foreach (var enrolmentId in await ScopeAsync(request.RangeEnd, request.DepartmentId, request.TeamId, work))
			{
				try
				{
					// Null: the trainee was removed (or finalised) after the run took its list; nothing was written.
					if (await ProcessTraineeAsync(enrolmentId, runId, actor, today, catalogue, work) is not { } outcome) continue;
					processed++;
					if (outcome.Finalised) finalised++;
					created += outcome.EventsCreated;
					flagged += outcome.EventsFlagged;
					withdrawn += outcome.EventsWithdrawn;
					draftsCreated += outcome.Drafts.Created;
					draftsUpdated += outcome.Drafts.Updated;
					draftsRemoved += outcome.Drafts.Removed;
					draftsSuperseded += outcome.Drafts.Superseded;
				}
				catch (Exception e)
				{
					// Nothing of this trainee was saved (one save per trainee); an EVR changed during the run (the
					// unit of work's concurrency 409) is re-checked by the next run.
					// R41 (SEC L5): the detail goes to the log; ErrorsJson (shown on the client) gets generic per-type text.
					logger.LogError(e, "EVR detection failed for enrolment {EnrolmentId} in run {RunId}", enrolmentId, runId);
					errors.Add(e is ConflictException ? TraineeChangedMessage(enrolmentId) : TraineeFailedMessage(enrolmentId));
				}
				finally
				{
					uow.DiscardChanges();
				}
			}
		}
		catch (Exception e)
		{
			logger.LogError(e, "EVR detection run {RunId} failed", runId);
			errors.Add(RunFailedMessage);
			failed = true;
			uow.DiscardChanges();
		}

		// 5. Finish: the run row was discarded with the tracker; reload it.
		var finished = await uow.Repository<EvrDetectionRun>().GetByIdAsync(runId, work) ?? run;
		finished.Status = failed ? EvrDetectionRunStatus.Failed
			: errors.Count > 0 ? EvrDetectionRunStatus.CompletedWithErrors
			: EvrDetectionRunStatus.Completed;
		finished.FinishedAt = clock.Now;
		finished.TraineesProcessed = processed;
		finished.TraineesFinalised = finalised;
		finished.EventsCreated = created;
		finished.EventsFlagged = flagged;
		finished.EventsWithdrawn = withdrawn;
		finished.DraftsCreated = draftsCreated;
		finished.DraftsUpdated = draftsUpdated;
		finished.DraftsRemoved = draftsRemoved;
		finished.DraftsSuperseded = draftsSuperseded;
		finished.ErrorsJson = errors.Count > 0 ? JsonSerializer.Serialize(errors) : null;
		await uow.SaveChangesAsync(work);

		// BR-EVR-005 / R4: never fails the run; unsent alerts are retried by the next run.
		if (!failed)
		{
			uow.DiscardChanges();
			await new EvrLevel4AlertSender(uow, executor, clock, settings, email, emailTemplate, links, logger).SendPendingAsync(work);
		}

		// Ruling R26: 200 with the run even when it Failed (the old portal answered 500). The run row is a real result;
		// the client branches on run.Status (Completed, CompletedWithErrors, Failed).
		var message = failed
			? "Detection run failed."
			: $"Detection finished: {processed} trainee(s), {created} new level event(s), {finalised} finalised.";
		return ApiResponses.Ok(ToDto(finished), message);
	}

	public async Task<ApiResponse<List<EvrDetectionRunDto>>> GetRunsAsync(CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		var runs = await executor.ToListAsync(
			uow.Repository<EvrDetectionRun>().Query().OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.DetectionRunId).Take(50), ct);
		return ApiResponses.Ok(runs.Select(ToDto).ToList());
	}

	public async Task<ApiResponse<EvrDetectionRunDto>> GetRunAsync(int detectionRunId, CancellationToken ct = default)
	{
		await currentUser.EnsureReachesAllAsync(ct);
		var run = await executor.FirstOrDefaultAsync(
			uow.Repository<EvrDetectionRun>().Query().Where(r => r.DetectionRunId == detectionRunId), ct)
			?? throw NotFoundException.For("Detection run", detectionRunId);
		return ApiResponses.Ok(ToDto(run));
	}

	// ---- Auto-enrolment (old EvrEnrolmentService.SyncAutoEnrolmentsAsync) ---------------------------------------------

	private async Task<List<string>> SyncAutoEnrolmentsAsync(
		DateOnly today, int actor, int? departmentId, int? teamId, EvrRuleCatalogue catalogue, CancellationToken ct)
	{
		var errors = new List<string>();
		var earliestStart = today.AddDays(-(EvrDetection.WindowDays - 1));
		var query = uow.Repository<VwEvrTraineeEmployee>().Query().Where(e => e.IsActive
			&& e.DepartmentGroupId == OperationsEmployees.DepartmentGroupId
			&& e.CoreServiceId == OperationsEmployees.CoreServiceId
			&& e.DateHired >= earliestStart
			&& e.DateHired <= today);
		if (departmentId is { } dept) query = query.Where(e => e.DepartmentId == dept);
		if (teamId is { } team)
		{
			var members = RosterTeamNames.MemberIds(uow, team);
			query = query.Where(e => members.Contains(e.EmployeeId));
		}

		// Status is free text: the exact match is done in memory (EvrEnrolmentRules.IsTraineeStatus).
		var candidates = (await executor.ToListAsync(query, ct))
			.Where(e => EvrEnrolmentRules.IsAutoEligible(e.IsActive, e.EmploymentStatus, e.DepartmentGroupId ?? 0,
				e.CoreServiceId ?? 0, e.DateHired, today))
			.ToList();
		if (candidates.Count == 0) return errors;

		var ids = candidates.Select(c => c.EmployeeId).Distinct().ToList();
		var windows = (await executor.ToListAsync(
			uow.Repository<EvrEnrolment>().Query().Where(e => ids.Contains(e.EmployeeId))
				.Select(e => new { e.EmployeeId, e.WindowStart, e.WindowEnd, e.PeriodEndDate }), ct))
			.ToLookup(w => w.EmployeeId);

		var added = new List<EvrEnrolment>();
		foreach (var candidate in candidates)
		{
			// BR-EVR-008: any existing row, Excluded included, blocks re-enrolment, and so does any enrolment whose
			// window overlaps this one (it would count the same days twice).
			var (start, end) = EvrDetection.Window(candidate.DateHired);
			var overlapping = windows[candidate.EmployeeId]
				.Where(w => EvrEnrolmentRules.WindowsOverlap(w.WindowStart, EvrPeriodRules.EffectiveEnd(w.WindowEnd, w.PeriodEndDate), start, end))
				.ToList();
			if (overlapping.Count > 0)
			{
				if (overlapping.All(w => w.WindowStart != candidate.DateHired))
					errors.Add($"Employee {candidate.EmployeeId}: not auto-enrolled; an existing enrolment overlaps the window starting {candidate.DateHired:yyyy-MM-dd} (check DateHired or the manual enrolment).");
				continue;
			}

			// BR-EVR-006 / R12: the campaign's set, else the global one, effective on the start date.
			if (catalogue.Resolve(candidate.DepartmentId, candidate.DateHired) is not { } ruleSet)
			{
				errors.Add($"Employee {candidate.EmployeeId}: {EvrRuleSetResolver.NoRuleSetMessage(candidate.DateHired)}");
				continue;
			}

			var enrolment = new EvrEnrolment
			{
				EmployeeId = candidate.EmployeeId,
				WindowStart = start,
				WindowEnd = end,
				Source = EvrEnrolmentSource.Auto,
				Status = EvrEnrolmentStatus.Active,
				RuleSetId = ruleSet.RuleSetId
			};
			await uow.Repository<EvrEnrolment>().AddAsync(enrolment, ct);
			added.Add(enrolment);
		}

		if (added.Count == 0) return errors;
		await uow.SaveChangesAsync(ct);
		foreach (var enrolment in added)
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "Enrolled",
				new { source = EvrEnrolmentSource.Auto, enrolment.RuleSetId }, actor, ct);
		await uow.SaveChangesAsync(ct);
		return errors;
	}

	/// <summary>
	/// The Active enrolments that started by the end of the range. One past its end stays in scope (it is due for
	/// finalising). A department (HRIS) or team (Team Roster) filter drops an enrolment with no such row.
	/// </summary>
	private async Task<List<int>> ScopeAsync(DateOnly rangeEnd, int? departmentId, int? teamId, CancellationToken ct)
	{
		var query = uow.Repository<EvrEnrolment>().Query()
			.Where(e => e.Status == EvrEnrolmentStatus.Active && e.WindowStart <= rangeEnd);
		if (departmentId is { } dept)
		{
			var inDepartment = uow.Repository<VwEvrTraineeEmployee>().Query().Where(v => v.DepartmentId == dept).Select(v => v.EmployeeId);
			query = query.Where(e => inDepartment.Contains(e.EmployeeId));
		}
		if (teamId is { } team)
		{
			var members = RosterTeamNames.MemberIds(uow, team);
			query = query.Where(e => members.Contains(e.EmployeeId));
		}
		return await executor.ToListAsync(query.OrderBy(e => e.EnrolmentId).Select(e => e.EnrolmentId), ct);
	}

	// ---- One trainee (old EvrDetectionService.ProcessTraineeAsync) ---------------------------------------------------

	private async Task<TraineeOutcome?> ProcessTraineeAsync(
		int enrolmentId, int runId, int actor, DateOnly today, EvrRuleCatalogue catalogue, CancellationToken ct)
	{
		// Two tracked loads (occurrences; then events, EVRs and status) instead of one cartesian join.
		var enrolments = uow.Repository<EvrEnrolment>();
		var enrolment = await enrolments.GetTrackedAsync(e => e.EnrolmentId == enrolmentId, ct, e => e.Occurrences)
			?? throw new InvalidOperationException("Enrolment not found.");
		// BR-EVR-008 (old EvrDetectionService.cs:205): the run listed Active enrolments before this load; one removed
		// (Excluded) or finalised since is skipped, not processed, and not counted.
		if (enrolment.Status != EvrEnrolmentStatus.Active) return null;
		await enrolments.GetTrackedAsync(e => e.EnrolmentId == enrolmentId, ct, e => e.LevelEvents, e => e.Reports, e => e.TraineeStatus!);

		var ruleSet = catalogue.Get(enrolment.RuleSetId);
		var rules = ruleSet.ToSnapshot();
		var now = clock.Now;

		// A trainee who left or stopped being a trainee inside the window ends early; a missing HRIS row never does.
		var employee = await EvrPeople.EmployeeAsync(uow, executor, enrolment.EmployeeId, ct);
		if (enrolment.PeriodEndDate is null && employee is not null
			&& EvrPeriodRules.EarlyEndReason(employee.IsActive, employee.EmploymentStatus, enrolment.WindowEnd, today) is { } endReason)
		{
			enrolment.PeriodEndDate = EvrPeriodRules.EarlyEndDate(enrolment.WindowStart, today);
			enrolment.EndReason = endReason;
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "PeriodEndedEarly",
				new { enrolment.PeriodEndDate, reason = endReason, runId }, actor, ct);
		}
		var periodEnd = EvrPeriodRules.EffectiveEnd(enrolment.WindowEnd, enrolment.PeriodEndDate);
		var cutoff = EvrDetection.Cutoff(periodEnd, today, rules.SettlementDays);

		IReadOnlyList<DayResult> daily = [];
		if (cutoff >= enrolment.WindowStart)
		{
			var (employeeId, start) = (enrolment.EmployeeId, enrolment.WindowStart);
			var rows = await executor.ToListAsync(uow.Repository<VwEvrShiftAttendanceLog>().Query()
				.Where(r => r.EmployeeId == employeeId
					&& (r.MnlShiftDate ?? r.ShiftDate) >= start
					&& (r.MnlShiftDate ?? r.ShiftDate) <= cutoff), ct);
			daily = EvrDetection.ClassifyDays(rows.Select(r => r.ToRow()), rules.GraceMinutes);
		}

		// Task 2b addendum: every non-manual EVR goes in, Cancelled included.
		var plan = EvrTraineePlanner.Plan(
			daily,
			enrolment.Occurrences.Select(o => new ExistingOccurrence(
				o.OccurrenceId, o.ShiftDate, o.MnlShiftDate, o.OccurrenceType, o.SourceAttendanceLogId, o.ScheduleTagId,
				o.EffectiveStart, o.ActualClockIn, o.MinutesLate, o.CounterSequence)).ToList(),
			enrolment.LevelEvents.Select(e => new ExistingEvent(e.LevelEventId, e.Level, e.Status)).ToList(),
			enrolment.Reports.Where(r => !r.IsManual)
				.Select(r => new PlannerReport(r.ReportId, r.LevelEventId, r.Status, r.NeedsReview, r.SupersededLevels, r.ReferenceCode)).ToList(),
			rules);
		var detection = plan.Detection;

		// Occurrences.
		foreach (var planned in detection.Occurrences.Where(p => p.IsChanged))
		{
			var occurrence = planned.ExistingId is { } id
				? enrolment.Occurrences.Single(o => o.OccurrenceId == id)
				: new EvrOccurrence { EnrolmentId = enrolment.EnrolmentId };
			occurrence.ShiftDate = planned.ShiftDate;
			occurrence.MnlShiftDate = planned.MnlShiftDate;
			occurrence.OccurrenceType = planned.OccurrenceType;
			occurrence.SourceAttendanceLogId = planned.SourceAttendanceLogId;
			occurrence.ScheduleTagId = planned.ScheduleTagId;
			occurrence.EffectiveStart = planned.EffectiveStart;
			occurrence.ActualClockIn = planned.ActualClockIn;
			occurrence.MinutesLate = planned.MinutesLate;
			occurrence.CounterSequence = planned.CounterSequence;
			occurrence.LastDetectedRunId = runId;
			if (planned.ExistingId is null) enrolment.Occurrences.Add(occurrence);
		}
		// R20: a day that stopped counting loses its occurrence row (a derived fact, not an EVR), with a history row.
		foreach (var gone in enrolment.Occurrences.Where(o => detection.OccurrenceIdsToDelete.Contains(o.OccurrenceId)).ToList())
		{
			uow.Repository<EvrOccurrence>().Remove(gone);
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "OccurrenceRemoved",
				new { shiftDate = gone.ShiftDate, type = gone.OccurrenceType, gone.SourceAttendanceLogId, runId }, actor, ct);
		}

		// Status.
		var status = enrolment.TraineeStatus;
		if (status is null)
		{
			status = new EvrTraineeStatus { EnrolmentId = enrolment.EnrolmentId };
			await uow.Repository<EvrTraineeStatus>().AddAsync(status, ct);
			enrolment.TraineeStatus = status;
		}
		var previousLevel = status.CurrentLevel;
		status.AbsenceCount = detection.Counters.Absences;
		status.LateCount = detection.Counters.LateCount;
		status.LateMinutesTotal = detection.Counters.LateMinutes;
		status.CurrentLevel = detection.Level.Level;
		status.HighestLevelReached = detection.HighestLevelReached;
		status.ScorePercent = detection.Score.Percent;
		status.ScorePoints = detection.Score.Points;
		status.EvaluatedThroughDate = cutoff >= enrolment.WindowStart ? cutoff : null;
		status.LastRunId = runId;
		status.LastEvaluatedAt = now;

		// Events (Task 2b addendum: UpdatedAt on every status or snapshot change; EvrReviewRules.ShouldReflag reads it).
		foreach (var levelEvent in enrolment.LevelEvents.Where(e => detection.EventIdsToWithdraw.Contains(e.LevelEventId)))
		{
			levelEvent.Status = EvrLevelEventStatus.Withdrawn;
			levelEvent.UpdatedAt = now;
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "LevelEventWithdrawn", new { levelEvent.Level, runId }, actor, ct);
		}
		foreach (var levelEvent in enrolment.LevelEvents.Where(e => detection.EventIdsToFlag.Contains(e.LevelEventId)))
		{
			levelEvent.Status = EvrLevelEventStatus.NeedsReview;
			levelEvent.UpdatedAt = now;
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "LevelEventFlagged", new { levelEvent.Level, runId }, actor, ct);
		}
		EvrLevelEvent? createdEvent = null;
		if (detection.NewEvent is { } newEvent)
		{
			createdEvent = new EvrLevelEvent
			{
				EnrolmentId = enrolment.EnrolmentId,
				Level = newEvent.Level,
				PreviousLevel = newEvent.PreviousLevel,
				SkippedLevels = newEvent.SkippedLevels,
				TriggerCounters = newEvent.Triggers.ToString(),
				AbsenceCount = newEvent.Counters.Absences,
				LateCount = newEvent.Counters.LateCount,
				LateMinutesTotal = newEvent.Counters.LateMinutes,
				OccurrenceDatesJson = EvrReportFactory.OccurrenceDatesJson(newEvent.OccurrenceDates),
				Status = EvrLevelEventStatus.Pending,
				DetectedRunId = runId,
				CreatedAt = now
			};
			enrolment.LevelEvents.Add(createdEvent);
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "LevelEventCreated",
				new { newEvent.Level, newEvent.PreviousLevel, newEvent.SkippedLevels, runId }, actor, ct);
		}
		if (previousLevel != detection.Level.Level)
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "LevelChanged",
				new { from = previousLevel, to = detection.Level.Level, runId }, actor, ct);

		var drafts = await ApplyDraftPlanAsync(enrolment, plan, createdEvent, ruleSet, rules, employee, actor, today, now, ct);

		// Once the last day is settled, freeze the result and leave the engine.
		var finalised = false;
		if (EvrPeriodRules.ShouldFinalise(enrolment.Status, periodEnd, today, rules.SettlementDays))
		{
			var values = EvrCertification.FromCounters(detection.Counters, rules);
			var team = await EvrPeople.RosterTeamAsync(uow, executor, enrolment.EmployeeId, ct);
			await uow.Repository<EvrCertificationSummary>().AddAsync(
				EvrCertificationFactory.Create(enrolment, employee, team, rules, values, cutoff, runId, now), ct);
			enrolment.Status = EvrEnrolmentStatus.Completed;
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "Finalised",
				new { endType = periodEnd < enrolment.WindowEnd ? EvrEndType.EndedEarly : EvrEndType.Completed, values.FinalLevel, values.ScorePercent, values.ScorePoints, runId },
				actor, ct);
			finalised = true;
		}

		await uow.SaveChangesAsync(ct);
		return new TraineeOutcome(detection.NewEvent is null ? 0 : 1, detection.EventIdsToFlag.Count, detection.EventIdsToWithdraw.Count, drafts, finalised);
	}

	// Old EvrDetectionService.ApplyDraftPlanAsync, with R11 (cancel, never delete) and the Task 2b addendum.
	private async Task<DraftOutcome> ApplyDraftPlanAsync(
		EvrEnrolment enrolment, TraineePlan plan, EvrLevelEvent? createdEvent, EvrRuleSet ruleSet, RuleSetSnapshot rules,
		VwEvrTraineeEmployee? employee, int actor, DateOnly today, DateTime now, CancellationToken ct)
	{
		var drafts = plan.Drafts;
		var current = plan.Detection;
		int RefOf(EvrLevelEvent e) => ReferenceEquals(e, createdEvent) ? EvrTraineePlanner.NewEventRef : e.LevelEventId;
		var eventsByRef = enrolment.LevelEvents.ToDictionary(RefOf);
		var reports = enrolment.Reports.Where(r => !r.IsManual).ToDictionary(r => r.ReportId);

		foreach (var eventRef in drafts.WithdrawEventRefs)
		{
			var superseded = eventsByRef[eventRef];
			superseded.Status = EvrLevelEventStatus.Withdrawn;
			superseded.UpdatedAt = now;
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "LevelEventSuperseded", new { superseded.Level }, actor, ct);
		}

		// R11 / BR-EVR-008: the draft is cancelled by the system actor, never deleted; its number is never reused.
		foreach (var cancel in drafts.CancelDrafts)
		{
			var report = reports[cancel.ReportId];
			report.Status = EvrReportStatus.Cancelled;
			report.CancelReason = cancel.Reason;
			report.CancelledAt = now;
			report.CancelledBy = null;
			await History(EvrHistoryEntity.Evr, report.ReportId, "DraftCancelled",
				new { report.ReferenceCode, report.Level, reason = cancel.Reason }, null, ct);
		}

		foreach (var reportId in drafts.FlagReportIds)
		{
			var report = reports[reportId];
			// OPS marked it reviewed and the level event has not changed since.
			var flaggedEvent = report.LevelEventId is { } eventId && eventsByRef.TryGetValue(eventId, out var e) ? e : null;
			if (!EvrReviewRules.ShouldReflag(report.Status, report.ReviewedAt, flaggedEvent?.UpdatedAt)) continue;
			report.NeedsReview = true;
			await History(EvrHistoryEntity.Evr, report.ReportId, "FlaggedForReview", new { report.ReferenceCode, report.Level }, actor, ct);
		}

		var updated = new HashSet<int>();
		foreach (var reportId in drafts.UpdateReportIds)
		{
			var report = reports[reportId];
			report.SupersededLevels = drafts.SupersededLevelsByEventRef[report.LevelEventId!.Value];
			updated.Add(report.ReportId);
		}

		// A replaceable draft (and its event) follows the current counts. The planner keeps only events at the
		// current level, never the one created this run.
		var dates = current.Occurrences.Select(p => new OccurrenceDate(p.ShiftDate, p.OccurrenceType)).ToList();
		foreach (var eventRef in drafts.RefreshEventRefs)
		{
			var levelEvent = eventsByRef[eventRef];
			if (!EvrReportFactory.RefreshEvent(levelEvent, current.Level.Triggers, current.Counters, dates)) continue;
			levelEvent.UpdatedAt = now;
			await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "LevelEventRefreshed",
				new { levelEvent.Level, levelEvent.AbsenceCount, levelEvent.LateCount, levelEvent.LateMinutesTotal, levelEvent.TriggerCounters }, actor, ct);
		}
		foreach (var reportId in drafts.RefreshReportIds)
		{
			var report = reports[reportId];
			var levelEvent = eventsByRef[report.LevelEventId!.Value];
			if (!EvrReportFactory.RefreshDraft(report, levelEvent, rules)) continue;
			updated.Add(report.ReportId);
			await History(EvrHistoryEntity.Evr, report.ReportId, "DraftRefreshed",
				new { report.ReferenceCode, report.AbsenceCount, report.LateCount, report.LateMinutesTotal, report.TriggerCounters }, actor, ct);
		}

		if (drafts.CreateForEventRefs.Count > 0)
		{
			var team = await EvrPeople.RosterTeamAsync(uow, executor, enrolment.EmployeeId, ct);
			// BR-EVR-004: the Manila year (ADR 0009); the max over every row, Cancelled included (R11).
			var codes = new EvrDraftSequence(uow, executor, today.Year);
			foreach (var eventRef in drafts.CreateForEventRefs)
			{
				var levelEvent = eventsByRef[eventRef];
				var ruleLevel = ruleSet.Levels.Single(l => l.Level == levelEvent.Level);
				drafts.SupersededLevelsByEventRef.TryGetValue(eventRef, out var superseded);
				var report = EvrReportFactory.FromLevelEvent(
					enrolment, levelEvent, ruleLevel, rules, employee, team?.TeamName, superseded, await codes.NextAsync(ct));
				enrolment.Reports.Add(report);
				await History(EvrHistoryEntity.Enrolment, enrolment.EnrolmentId, "EvrDraftCreated",
					new { report.ReferenceCode, report.Level, superseded }, actor, ct);
			}
		}

		return new DraftOutcome(drafts.CreateForEventRefs.Count, updated.Count, drafts.CancelDrafts.Count, drafts.WithdrawEventRefs.Count);
	}

	private Task History(string entityType, int entityId, string action, object detail, int? actor, CancellationToken ct) =>
		uow.Repository<EvrHistory>().AddAsync(EvrHistories.Create(entityType, entityId, action, detail, actor, clock.Now), ct);

	internal static EvrDetectionRunDto ToDto(EvrDetectionRun run) => new()
	{
		DetectionRunId = run.DetectionRunId,
		TriggerType = run.TriggerType,
		RangeStart = run.RangeStart,
		RangeEnd = run.RangeEnd,
		DepartmentId = run.DepartmentId,
		TeamId = run.TeamId,
		Status = run.Status,
		StartedBy = run.StartedBy,
		StartedAt = run.StartedAt,
		FinishedAt = run.FinishedAt,
		TraineesProcessed = run.TraineesProcessed,
		TraineesFinalised = run.TraineesFinalised,
		EventsCreated = run.EventsCreated,
		EventsFlagged = run.EventsFlagged,
		EventsWithdrawn = run.EventsWithdrawn,
		DraftsCreated = run.DraftsCreated,
		DraftsUpdated = run.DraftsUpdated,
		DraftsRemoved = run.DraftsRemoved,
		DraftsSuperseded = run.DraftsSuperseded,
		Errors = string.IsNullOrEmpty(run.ErrorsJson) ? [] : JsonSerializer.Deserialize<List<string>>(run.ErrorsJson) ?? []
	};
}
