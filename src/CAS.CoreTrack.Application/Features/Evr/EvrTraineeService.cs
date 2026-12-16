using System.Text.Json;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Tracker, Trainee Detail and the enrolment writes (old EvrTraineeQueryService and EvrEnrolmentService). Every
/// read and write goes through <see cref="ScopePolicies.Evr"/> (BR-EVR-001): out of scope = 404, about yourself = 409,
/// HR read-only. An Agent has no Tracker and no Trainee Detail (they read their own Issued/Signed EVRs in 2c).
/// </summary>
public sealed class EvrTraineeService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock) : IEvrTraineeService
{
	public const string NotOpsMessage = "Only employees in an OPS department can be enrolled.";
	public const string InactiveMessage = "Only active employees can be enrolled.";
	public const string OverlapMessage = "This employee already has an enrolment whose window overlaps that start date.";
	public const string AlreadyEnrolledMessage = "This employee is already enrolled for that start date.";
	public const string NotActiveMessage = "Only an active trainee can be removed.";
	public const string ExtensionOverlapMessage = "The extended window would overlap another enrolment of this employee.";

	private DateOnly Today => DateOnly.FromDateTime(clock.Now);

	// ---- Reads -------------------------------------------------------------------------------------------------------

	public async Task<ApiResponse<EvrTrackerDto>> GetTrackerAsync(EvrTrackerFilter filter, CancellationToken ct = default)
	{
		if (!await currentUser.ReachesOthersAsync(ct)) return ApiResponses.Ok(new EvrTrackerDto([], Tiles([])));

		// R39: a caller who reaches others never sees their own enrolment here.
		var query = await scope.ApplyAsync(uow.Repository<EvrEnrolment>().Query().NotAbout(await currentUser.GetEmployeeIdAsync(ct)),
			ScopePolicies.Evr, e => e.EmployeeId, ct);
		if (filter.StartFrom is { } from) query = query.Where(e => e.WindowStart >= from);
		if (filter.StartTo is { } to) query = query.Where(e => e.WindowStart <= to);
		if (filter.DepartmentId is { } dept)
		{
			var inDepartment = uow.Repository<VwEvrTraineeEmployee>().Query().Where(v => v.DepartmentId == dept).Select(v => v.EmployeeId);
			query = query.Where(e => inDepartment.Contains(e.EmployeeId));
		}
		if (filter.TeamId is { } team)
		{
			var members = RosterTeamNames.MemberIds(uow, team);
			query = query.Where(e => members.Contains(e.EmployeeId));
		}

		var enrolments = await executor.ToListAsync(query.OrderBy(e => e.WindowStart).ThenBy(e => e.EnrolmentId), ct);
		var status = string.IsNullOrWhiteSpace(filter.Status) ? EvrTrackerStatus.Active : filter.Status.Trim();
		var rows = (await RowsAsync(enrolments, ct))
			.Where(r => string.Equals(status, EvrTrackerStatus.All, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(r.TrackerStatus, status, StringComparison.OrdinalIgnoreCase))
			.Where(r => EvrDayStage.Matches(filter.Stage, r.DayNumber))
			.ToList();
		return ApiResponses.Ok(new EvrTrackerDto(rows, Tiles(rows)));
	}

	public async Task<ApiResponse<EvrCapabilitiesDto>> GetCapabilitiesAsync(CancellationToken ct = default) =>
		ApiResponses.Ok(new EvrCapabilitiesDto
		{
			CanView = await currentUser.HasPermissionAsync(EvrPermissions.View, ct),
			CanEnrol = await currentUser.HasPermissionAsync(EvrPermissions.Enrol, ct),
			CanDetect = await currentUser.HasPermissionAsync(EvrPermissions.Detect, ct),
			CanEdit = await currentUser.HasPermissionAsync(EvrPermissions.Edit, ct),
			CanApprove = await currentUser.HasPermissionAsync(EvrPermissions.Approve, ct),
			CanNote = await currentUser.HasPermissionAsync(EvrPermissions.Note, ct),
			CanTeam = await currentUser.HasPermissionAsync(EvrPermissions.Team, ct),
			CanRoster = await currentUser.HasPermissionAsync(EvrPermissions.Roster, ct),
			CanSettings = await currentUser.HasPermissionAsync(EvrPermissions.Settings, ct),
			CanAcknowledge = await currentUser.HasPermissionAsync(EvrPermissions.Acknowledge, ct)
		});

	public async Task<ApiResponse<EvrTraineeDetailDto>> GetDetailAsync(int enrolmentId, CancellationToken ct = default)
	{
		var enrolment = await VisibleAsync(enrolmentId, ct);
		var row = (await RowsAsync([enrolment], ct)).Single();
		var catalogue = await EvrRuleCatalogue.LoadAsync(uow, executor, ct);
		var ruleSet = catalogue.Get(enrolment.RuleSetId);

		var events = await executor.ToListAsync(uow.Repository<EvrLevelEvent>().Query()
			.Where(e => e.EnrolmentId == enrolmentId).OrderBy(e => e.CreatedAt).ThenBy(e => e.LevelEventId), ct);
		var reports = await executor.ToListAsync(uow.Repository<EvrReport>().Query()
			.Where(r => r.EnrolmentId == enrolmentId).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.ReportId), ct);
		var reportIds = reports.Select(r => r.ReportId).ToList();
		var activeRequests = (await executor.ToListAsync(uow.Repository<EvrSigningRequest>().Query()
			.Where(s => reportIds.Contains(s.ReportId) && s.Status == EvrSigningRequestStatus.Active).Select(s => s.ReportId), ct)).ToHashSet();
		var signatures = (await executor.ToListAsync(uow.Repository<EvrReportSignature>().Query()
			.Where(s => reportIds.Contains(s.ReportId)).Select(s => new { s.ReportId, s.Role }), ct))
			.ToLookup(s => s.ReportId, s => s.Role);
		var remarks = await executor.ToListAsync(uow.Repository<EvrTraineeRemark>().Query()
			.Where(r => r.EnrolmentId == enrolmentId).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.TraineeRemarkId), ct);
		var extensions = await executor.ToListAsync(uow.Repository<EvrHistory>().Query()
			.Where(h => h.EntityType == EvrHistoryEntity.Enrolment && h.EntityId == enrolmentId && h.Action == EvrExtensionRules.HistoryAction)
			.OrderBy(h => h.PerformedAt).ThenBy(h => h.HistoryId), ct);
		var summary = await executor.FirstOrDefaultAsync(uow.Repository<EvrCertificationSummary>().Query().Where(s => s.EnrolmentId == enrolmentId), ct);

		var periodEnd = EvrPeriodRules.EffectiveEnd(enrolment.WindowEnd, enrolment.PeriodEndDate);
		var levels = ruleSet.Levels.OrderBy(l => l.Level).ToList();
		return ApiResponses.Ok(new EvrTraineeDetailDto
		{
			Trainee = row,
			FinaliseOn = row.TrackerStatus == EvrTrackerStatus.Finalising ? EvrPeriodRules.FinaliseOn(periodEnd, ruleSet.SettlementDays) : null,
			RuleSetId = ruleSet.RuleSetId,
			RuleSetVersion = ruleSet.Version,
			Levels = levels.Select(EvrRuleSetService.ToDto).ToList(),
			NextAbsenceBound = EvrDetection.NextBound(row.AbsenceCount, levels.Select(l => l.MinAbsences), false),
			NextLateCountBound = EvrDetection.NextBound(row.LateCount, levels.Select(l => l.MinLateCount), false),
			NextLateMinutesBound = EvrDetection.NextBound(row.LateMinutesTotal, levels.Select(l => l.MinLateMinutesExclusive), true),
			Events = events.Select(e => new EvrLevelEventDto
			{
				LevelEventId = e.LevelEventId,
				Level = e.Level,
				PreviousLevel = e.PreviousLevel,
				SkippedLevels = e.SkippedLevels,
				TriggerCounters = e.TriggerCounters,
				AbsenceCount = e.AbsenceCount,
				LateCount = e.LateCount,
				LateMinutesTotal = e.LateMinutesTotal,
				Status = e.Status,
				CreatedAt = e.CreatedAt,
				AlertSentAt = e.AlertSentAt
			}).ToList(),
			Reports = reports.Select(r => new EvrTraineeReportDto
			{
				ReportId = r.ReportId,
				ReferenceCode = r.ReferenceCode,
				Level = r.Level,
				EffectiveSanction = string.IsNullOrWhiteSpace(r.SanctionOverride) ? r.SanctionName : r.SanctionOverride,
				Status = r.Status,
				MemoStatus = r.MemoStatus,
				NeedsReview = r.NeedsReview,
				IsManual = r.IsManual,
				CancelReason = r.CancelReason,
				SigningState = EvrSigningState.For(r.Status, activeRequests.Contains(r.ReportId),
					signatures[r.ReportId].Contains(EvrSignatureRole.Head), signatures[r.ReportId].Contains(EvrSignatureRole.Trainee)),
				CreatedAt = r.CreatedAt
			}).ToList(),
			Remarks = remarks.Select(r => new EvrTraineeRemarkDto
			{
				TraineeRemarkId = r.TraineeRemarkId,
				Remark = r.Remark,
				CreatedBy = r.CreatedBy,
				CreatedByName = r.CreatedByName,
				CreatedAt = r.CreatedAt
			}).ToList(),
			Extensions = extensions.Select(ToExtension).ToList(),
			Certification = summary is null ? null : EvrCertificationService.ToRow(summary, row.DateHired)
		});
	}

	public async Task<ApiResponse<List<EvrTraineeDayDto>>> GetDaysAsync(int enrolmentId, CancellationToken ct = default)
	{
		var enrolment = await VisibleAsync(enrolmentId, ct);
		var ruleSet = (await EvrRuleCatalogue.LoadAsync(uow, executor, ct)).Get(enrolment.RuleSetId);
		var today = Today;
		var periodEnd = EvrPeriodRules.EffectiveEnd(enrolment.WindowEnd, enrolment.PeriodEndDate);
		var cutoff = EvrDetection.Cutoff(periodEnd, today, ruleSet.SettlementDays);
		var last = periodEnd < today ? periodEnd : today;
		if (last < enrolment.WindowStart) return ApiResponses.Ok(new List<EvrTraineeDayDto>());

		var (employeeId, start) = (enrolment.EmployeeId, enrolment.WindowStart);
		var rows = await executor.ToListAsync(uow.Repository<VwEvrShiftAttendanceLog>().Query()
			.Where(r => r.EmployeeId == employeeId && (r.MnlShiftDate ?? r.ShiftDate) >= start && (r.MnlShiftDate ?? r.ShiftDate) <= last), ct);
		var days = EvrDetection.ClassifyDays(rows.Select(r => r.ToRow()), ruleSet.GraceMinutes)
			.OrderBy(d => d.ShiftDate)
			.Select(d =>
			{
				var settled = d.ShiftDate <= cutoff;
				return new EvrTraineeDayDto
				{
					ShiftDate = d.ShiftDate,
					MnlShiftDate = d.Row.MnlShiftDate,
					ScheduledStart = d.Row.MnlScheduledStart,
					EffectiveStart = d.EffectiveStart,
					ActualClockIn = d.Row.MnlActualClockIn,
					MinutesLate = d.MinutesLate,
					Classification = d.Classification.ToString(),
					ScheduleTagId = d.Row.ScheduleTagId,
					ScheduleTagName = d.Row.ScheduleTagName,
					IsSettled = settled,
					Counted = settled && d.Counts
				};
			})
			.ToList();
		return ApiResponses.Ok(days);
	}

	// ---- Writes ------------------------------------------------------------------------------------------------------

	public async Task<ApiResponse<EvrEnrolmentResultDto>> EnrolAsync(EnrolEvrTraineeRequest request, CancellationToken ct = default)
	{
		// BR-EVR-001 / BR-ACC-004: out of scope 404, yourself 409, a type without the create right 409.
		await scope.EnsureCanCreateAboutAsync(ScopePolicies.Evr, request.EmployeeId, ct);
		var actor = await currentUser.ActorAsync(ct);
		var employee = await EvrPeople.EmployeeAsync(uow, executor, request.EmployeeId, ct)
			?? throw RecordRef.Employee(request.EmployeeId).NotFound();
		if (!EvrEnrolmentRules.IsOpsDepartment(employee.DepartmentGroupId ?? 0, employee.CoreServiceId ?? 0))
			throw new ConflictException(NotOpsMessage);
		if (!employee.IsActive) throw new ConflictException(InactiveMessage);

		var startDate = request.StartDate ?? employee.DateHired;
		var existing = await uow.Repository<EvrEnrolment>().GetTrackedAsync(
			e => e.EmployeeId == employee.EmployeeId && e.WindowStart == startDate, ct);
		// A reinstated (Excluded) row keeps its own window, extension included.
		var (start, end) = existing is { Status: EvrEnrolmentStatus.Excluded }
			? (existing.WindowStart, existing.WindowEnd)
			: EvrDetection.Window(startDate);
		if (end < Today)
			throw new ConflictException($"The {EvrPeriodRules.WindowDays(start, end)}-day window starting {startDate:yyyy-MM-dd} has already ended.");

		// BR-EVR-006 / R12 (the old 422; CoreTrack maps no 422).
		var ruleSet = (await EvrRuleCatalogue.LoadAsync(uow, executor, ct)).Resolve(employee.DepartmentId, startDate)
			?? throw new ConflictException(EvrRuleSetResolver.NoRuleSetMessage(startDate));

		var windows = await executor.ToListAsync(uow.Repository<EvrEnrolment>().Query()
			.Where(e => e.EmployeeId == employee.EmployeeId && e.Status != EvrEnrolmentStatus.Excluded)
			.Select(e => new { e.WindowStart, e.WindowEnd, e.PeriodEndDate }), ct);
		if (windows.Any(w => EvrEnrolmentRules.WindowsOverlap(w.WindowStart, EvrPeriodRules.EffectiveEnd(w.WindowEnd, w.PeriodEndDate), start, end)))
			throw new ConflictException(OverlapMessage);
		if (existing is not null && existing.Status != EvrEnrolmentStatus.Excluded) throw new ConflictException(AlreadyEnrolledMessage);

		var enrolment = existing ?? new EvrEnrolment
		{
			EmployeeId = employee.EmployeeId,
			WindowStart = start,
			WindowEnd = end,
			RuleSetId = ruleSet.RuleSetId
		};
		enrolment.Source = EvrEnrolmentSource.Manual;
		enrolment.Status = EvrEnrolmentStatus.Active;
		enrolment.Reason = request.Reason!.Trim();
		if (existing is null)
			await uow.Repository<EvrEnrolment>().AddAsync(enrolment, ct);
		else
		{
			// BR-EVR-008: a reinstated row loses its early end; detection re-applies it if it still holds.
			enrolment.PeriodEndDate = null;
			enrolment.EndReason = null;
		}

		await uow.ExecuteInTransactionAsync(async () =>
		{
			await uow.SaveChangesAsync(ct);
			await History(enrolment.EnrolmentId, existing is null ? "Enrolled" : "Reinstated",
				new { source = EvrEnrolmentSource.Manual, reason = enrolment.Reason }, actor, ct);
			await uow.SaveChangesAsync(ct);
		}, ct);
		return ApiResponses.Ok(new EvrEnrolmentResultDto(enrolment.EnrolmentId, existing is not null),
			existing is null ? "Trainee enrolled." : "Trainee reinstated.");
	}

	public async Task<ApiResponse> ExcludeAsync(int enrolmentId, ExcludeEvrTraineeRequest request, CancellationToken ct = default)
	{
		var enrolment = await EditableAsync(enrolmentId, ct, e => e.LevelEvents);
		var actor = await currentUser.ActorAsync(ct);
		if (enrolment.Status != EvrEnrolmentStatus.Active) throw new ConflictException(NotActiveMessage);

		// BR-EVR-008: removal is a status, never a delete; Pending events are withdrawn.
		var now = clock.Now;
		enrolment.Status = EvrEnrolmentStatus.Excluded;
		enrolment.Reason = request.Reason!.Trim();
		var pending = enrolment.LevelEvents.Where(e => e.Status == EvrLevelEventStatus.Pending).ToList();
		foreach (var levelEvent in pending)
		{
			levelEvent.Status = EvrLevelEventStatus.Withdrawn;
			levelEvent.UpdatedAt = now;
		}
		await History(enrolment.EnrolmentId, "Excluded", new { reason = enrolment.Reason, withdrawnPendingEvents = pending.Count }, actor, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok("Trainee removed from attendance tracking.");
	}

	public async Task<ApiResponse> ExtendAsync(int enrolmentId, ExtendEvrTraineeRequest request, CancellationToken ct = default)
	{
		// Scope before state, so another team's enrolment reveals nothing about its status.
		var enrolment = await EditableAsync(enrolmentId, ct);
		var actor = await currentUser.ActorAsync(ct);
		if (EvrExtensionRules.Blocker(enrolment.Status, enrolment.PeriodEndDate, request.Days) is { } blocker)
			throw new ConflictException(blocker);

		var previousEnd = enrolment.WindowEnd;
		var newEnd = previousEnd.AddDays(request.Days);
		// Detection would end such a period early at the next run, undoing the extension.
		var employee = await EvrPeople.EmployeeAsync(uow, executor, enrolment.EmployeeId, ct);
		if (employee is not null && EvrPeriodRules.EarlyEndReason(employee.IsActive, employee.EmploymentStatus, newEnd, Today) is { } endReason)
			throw new ConflictException($"Not extended: {endReason}. The period would end early at the next detection run.");

		var (employeeId, windowStart) = (enrolment.EmployeeId, enrolment.WindowStart);
		var others = await executor.ToListAsync(uow.Repository<EvrEnrolment>().Query()
			.Where(e => e.EmployeeId == employeeId && e.EnrolmentId != enrolmentId && e.Status != EvrEnrolmentStatus.Excluded)
			.Select(e => new { e.WindowStart, e.WindowEnd, e.PeriodEndDate }), ct);
		if (others.Any(w => EvrEnrolmentRules.WindowsOverlap(w.WindowStart, EvrPeriodRules.EffectiveEnd(w.WindowEnd, w.PeriodEndDate), windowStart, newEnd)))
			throw new ConflictException(ExtensionOverlapMessage);

		enrolment.WindowEnd = newEnd;
		var reason = request.Reason!.Trim();
		await History(enrolment.EnrolmentId, EvrExtensionRules.HistoryAction,
			new { days = request.Days, reason, previousEnd, newEnd, byName = await NameOfAsync(actor, ct) }, actor, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok($"Training extended by {request.Days} day(s), to {newEnd:yyyy-MM-dd}.");
	}

	public async Task<ApiResponse<EvrTraineeRemarkDto>> AddRemarkAsync(int enrolmentId, AddEvrRemarkRequest request, CancellationToken ct = default)
	{
		// Any status: a remark on a completed or removed trainee is still useful.
		await EditableAsync(enrolmentId, ct);
		var actor = await currentUser.ActorAsync(ct);
		var remark = new EvrTraineeRemark
		{
			EnrolmentId = enrolmentId,
			Remark = request.Remark!.Trim(),
			CreatedByName = await NameOfAsync(actor, ct),
			// R16: not stamped by the interceptor (CreatedBy is).
			CreatedAt = clock.Now
		};
		await uow.Repository<EvrTraineeRemark>().AddAsync(remark, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok(new EvrTraineeRemarkDto
		{
			TraineeRemarkId = remark.TraineeRemarkId,
			Remark = remark.Remark,
			CreatedBy = remark.CreatedBy,
			CreatedByName = remark.CreatedByName,
			CreatedAt = remark.CreatedAt
		}, "Remark added.");
	}

	// ---- Helpers -----------------------------------------------------------------------------------------------------

	/// <summary>
	/// A trainee the caller may read (404 otherwise, ADR 0006). An Agent never reaches a Trainee Detail, and (R39) nobody
	/// reaches their own.
	/// </summary>
	private async Task<EvrEnrolment> VisibleAsync(int enrolmentId, CancellationToken ct)
	{
		var reference = EvrAccess.Ref(enrolmentId);
		if (!await currentUser.ReachesOthersAsync(ct)) throw reference.NotFound();
		var enrolment = await executor.FirstOrDefaultAsync(uow.Repository<EvrEnrolment>().Query().Where(e => e.EnrolmentId == enrolmentId), ct);
		await scope.EnsureCanViewAsync(ScopePolicies.Evr, reference, enrolment?.AsScoped(), ct);
		if (enrolment.IsHiddenFrom(await currentUser.GetEmployeeIdAsync(ct))) throw reference.NotFound();
		return enrolment;
	}

	/// <summary>A tracked trainee the caller may change: 404 out of scope, 409 about themselves or read-only (HR).</summary>
	private async Task<EvrEnrolment> EditableAsync(int enrolmentId, CancellationToken ct, params System.Linq.Expressions.Expression<Func<EvrEnrolment, object>>[] includes)
	{
		var reference = EvrAccess.Ref(enrolmentId);
		var enrolment = await uow.Repository<EvrEnrolment>().GetTrackedAsync(e => e.EnrolmentId == enrolmentId, ct, includes);
		await scope.EnsureCanEditAsync(ScopePolicies.Evr, reference, enrolment?.AsScoped(), ct);
		return enrolment!;
	}

	private async Task<string?> NameOfAsync(int employeeId, CancellationToken ct)
	{
		var employee = await EvrPeople.EmployeeAsync(uow, executor, employeeId, ct);
		return employee is null ? null : EvrPeople.NameOf(employee, employeeId);
	}

	private Task History(int enrolmentId, string action, object detail, int actor, CancellationToken ct) =>
		uow.Repository<EvrHistory>().AddAsync(
			EvrHistories.Create(EvrHistoryEntity.Enrolment, enrolmentId, action, detail, actor, clock.Now), ct);

	/// <summary>Tracker rows for the given enrolments (old GetTrackerRowsAsync), with the latest event and non-cancelled EVR.</summary>
	private async Task<List<EvrTraineeRowDto>> RowsAsync(IReadOnlyList<EvrEnrolment> enrolments, CancellationToken ct)
	{
		if (enrolments.Count == 0) return [];
		var ids = enrolments.Select(e => e.EnrolmentId).ToList();
		var statuses = (await executor.ToListAsync(uow.Repository<EvrTraineeStatus>().Query().Where(s => ids.Contains(s.EnrolmentId)), ct))
			.ToDictionary(s => s.EnrolmentId);
		var events = (await executor.ToListAsync(uow.Repository<EvrLevelEvent>().Query().Where(e => ids.Contains(e.EnrolmentId))
			.Select(e => new { e.EnrolmentId, e.LevelEventId, e.Level, e.Status, e.CreatedAt }), ct))
			.ToLookup(e => e.EnrolmentId);
		// BR-EVR-008: lists hide Cancelled EVRs.
		var reports = (await executor.ToListAsync(uow.Repository<EvrReport>().Query()
			.Where(r => ids.Contains(r.EnrolmentId) && r.Status != EvrReportStatus.Cancelled)
			.Select(r => new { r.EnrolmentId, r.ReportId, r.ReferenceCode, r.Level, r.Status }), ct))
			.ToLookup(r => r.EnrolmentId);
		var employeeIds = enrolments.Select(e => e.EmployeeId).ToList();
		var people = await EvrPeople.EmployeesAsync(uow, executor, employeeIds, ct);
		var teams = await RosterTeamNames.CurrentTeamsAsync(uow, executor, employeeIds, ct);
		var today = Today;

		return enrolments.Select(e =>
		{
			people.TryGetValue(e.EmployeeId, out var person);
			teams.TryGetValue(e.EmployeeId, out var team);
			statuses.TryGetValue(e.EnrolmentId, out var status);
			var latestEvent = events[e.EnrolmentId].OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.LevelEventId).FirstOrDefault();
			var latestEvr = reports[e.EnrolmentId].OrderByDescending(x => x.Level).ThenByDescending(x => x.ReportId).FirstOrDefault();
			var periodEnd = EvrPeriodRules.EffectiveEnd(e.WindowEnd, e.PeriodEndDate);
			return new EvrTraineeRowDto
			{
				EnrolmentId = e.EnrolmentId,
				EmployeeId = e.EmployeeId,
				Eid = person?.Eid,
				EmployeeName = EvrPeople.NameOf(person, e.EmployeeId),
				DepartmentId = person?.DepartmentId,
				DepartmentName = person?.DepartmentName,
				TeamId = team?.TeamId,
				TeamName = team?.TeamName,
				DateHired = person?.DateHired ?? e.WindowStart,
				WindowStart = e.WindowStart,
				WindowEnd = e.WindowEnd,
				PeriodEndDate = e.PeriodEndDate,
				EndReason = e.EndReason,
				DayNumber = EvrPeriodRules.DayNumber(e.WindowStart, e.WindowEnd, today),
				WindowDays = EvrPeriodRules.WindowDays(e.WindowStart, e.WindowEnd),
				EnrolmentStatus = e.Status,
				TrackerStatus = EvrPeriodRules.TrackerStatus(e.Status, periodEnd, today),
				Source = e.Source,
				HasBeenEvaluated = status is not null,
				AbsenceCount = status?.AbsenceCount ?? 0,
				LateCount = status?.LateCount ?? 0,
				LateMinutesTotal = status?.LateMinutesTotal ?? 0,
				CurrentLevel = status?.CurrentLevel ?? 0,
				ScorePercent = status?.ScorePercent,
				ScorePoints = status?.ScorePoints,
				EvaluatedThroughDate = status?.EvaluatedThroughDate,
				LatestEventLevel = latestEvent?.Level,
				LatestEventStatus = latestEvent?.Status,
				LatestEvrId = latestEvr?.ReportId,
				LatestEvrReference = latestEvr?.ReferenceCode,
				LatestEvrLevel = latestEvr?.Level,
				LatestEvrStatus = latestEvr?.Status
			};
		}).ToList();
	}

	private static List<EvrLevelTileDto> Tiles(IReadOnlyCollection<EvrTraineeRowDto> rows) =>
		Enumerable.Range(0, 5).Select(level => new EvrLevelTileDto(level, rows.Count(r => r.CurrentLevel == level))).ToList();

	private static EvrTraineeExtensionDto ToExtension(EvrHistory history)
	{
		int days = 0;
		string? reason = null, byName = null;
		DateOnly? previousEnd = null, newEnd = null;
		if (!string.IsNullOrEmpty(history.Detail))
		{
			using var json = JsonDocument.Parse(history.Detail);
			var root = json.RootElement;
			if (root.TryGetProperty("days", out var d) && d.TryGetInt32(out var n)) days = n;
			if (root.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String) reason = r.GetString();
			if (root.TryGetProperty("byName", out var b) && b.ValueKind == JsonValueKind.String) byName = b.GetString();
			if (root.TryGetProperty("previousEnd", out var p) && DateOnly.TryParseExact(p.GetString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var pe)) previousEnd = pe;
			if (root.TryGetProperty("newEnd", out var e) && DateOnly.TryParseExact(e.GetString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var ne)) newEnd = ne;
		}
		return new EvrTraineeExtensionDto
		{
			Days = days,
			Reason = reason,
			PreviousEnd = previousEnd,
			NewEnd = newEnd,
			PerformedBy = history.PerformedBy,
			PerformedByName = byName,
			PerformedAt = history.PerformedAt
		};
	}
}
