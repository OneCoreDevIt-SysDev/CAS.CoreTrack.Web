using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Violation Reports page (Plan 09 Task 2c; old portal EvrReportService.cs, .Editing.cs): list, detail, manual EVR,
/// override, notes, approve (BR-EVR-004 numbering), issue, revert, cancel, mark reviewed and the memo (ruling R6).
/// Scope (404, ADR 0006) runs before any state rule (409, BR-EVR-002). BR-EVR-008: nothing here deletes an EVR.
/// </summary>
public sealed class EvrReportService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock,
	IPdfRenderer pdf,
	ILogger<EvrReportService> logger) : IEvrReportService
{
	private readonly EvrReportWorkflow _flow = new(uow, executor, clock);
	private EvrMemoRenderer Memo => new(uow, executor, pdf, clock, logger);

	// ---- Reads -------------------------------------------------------------------------------------------------------

	public async Task<ApiResponse<List<EvrReportRowDto>>> ListAsync(EvrReportFilter filter, CancellationToken ct = default)
	{
		// BR-EVR-001: an Agent (reach Own) never sees the Violation Reports page.
		if (!await currentUser.ReachesOthersAsync(ct)) return ApiResponses.Ok(new List<EvrReportRowDto>());

		var me = await currentUser.GetEmployeeIdAsync(ct);
		var query = await scope.ApplyAsync(uow.Repository<EvrReport>().Query(), ScopePolicies.Evr, r => r.EmployeeId, ct);
		// R39: an EVR about the caller only once Issued or Signed.
		query = query.ShownTo(me).WithStatus(filter.Status);
		if (filter.Level is { } level) query = query.Where(r => r.Level == level);
		if (filter.NeedsReview is { } needsReview) query = query.Where(r => r.NeedsReview == needsReview);
		if (filter.From is { } from)
		{
			var start = from.ToDateTime(TimeOnly.MinValue);
			query = query.Where(r => r.CreatedAt >= start);
		}
		if (filter.To is { } to)
		{
			var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
			query = query.Where(r => r.CreatedAt < end);
		}
		if (filter.DepartmentId is { } departmentId)
		{
			var inDepartment = uow.Repository<VwEvrTraineeEmployee>().Query().Where(v => v.DepartmentId == departmentId).Select(v => v.EmployeeId);
			query = query.Where(r => inDepartment.Contains(r.EmployeeId));
		}
		if (filter.TeamId is { } teamId)
		{
			var members = Shared.Roster.RosterTeamNames.MemberIds(uow, teamId);
			query = query.Where(r => members.Contains(r.EmployeeId));
		}

		var reports = await executor.ToListAsync(query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.ReportId), ct);
		await EvrReportAccess.AttachSigningAsync(uow, executor, reports, ct);
		var people = await EvrPeople.EmployeesAsync(uow, executor, reports.Select(r => r.EmployeeId).ToList(), ct);
		var rows = reports.Select(r => Row(r, people.GetValueOrDefault(r.EmployeeId), r.IsAbout(me)));
		if (!string.IsNullOrWhiteSpace(filter.SigningState))
			rows = rows.Where(r => string.Equals(r.SigningState, filter.SigningState.Trim(), StringComparison.OrdinalIgnoreCase));
		return ApiResponses.Ok(rows.ToList());
	}

	public async Task<ApiResponse<EvrReportDetailDto>> GetAsync(int reportId, CancellationToken ct = default)
	{
		var report = await _flow.VisibleAsync(currentUser, scope, reportId, ct);
		// R39: the subject reads their own (Issued or Signed) EVR without notes, override reason, cancel reason, Cc or history.
		var asSubject = report.IsAbout(await currentUser.GetEmployeeIdAsync(ct));
		var notes = asSubject ? [] : await executor.ToListAsync(uow.Repository<EvrReportNote>().Query()
			.Where(n => n.ReportId == reportId).OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.ReportNoteId), ct);
		var history = asSubject ? [] : await executor.ToListAsync(uow.Repository<EvrHistory>().Query()
			.Where(h => h.EntityType == EvrHistoryEntity.Evr && h.EntityId == reportId)
			.OrderBy(h => h.PerformedAt).ThenBy(h => h.HistoryId), ct);
		var people = await EvrPeople.EmployeesAsync(uow, executor,
			[report.EmployeeId, .. notes.Select(n => n.CreatedBy), .. report.SigningRequests.Select(s => s.SentBy),
				.. report.SigningRequests.Where(s => s.VoidedBy is not null).Select(s => s.VoidedBy!.Value)], ct);
		string? NameOf(int? id) => id is { } x && people.TryGetValue(x, out var e) ? EvrPeople.NameOf(e, x) : null;

		return ApiResponses.Ok(new EvrReportDetailDto(Row(report, people.GetValueOrDefault(report.EmployeeId), asSubject))
		{
			EmployeePosition = report.EmployeePosition,
			PreviousLevel = report.PreviousLevel,
			SkippedLevels = report.SkippedLevels,
			SupersededLevels = report.SupersededLevels,
			AbsenceCount = report.AbsenceCount,
			LateCount = report.LateCount,
			LateMinutesTotal = report.LateMinutesTotal,
			ScorePercent = report.ScorePercent,
			ScorePoints = report.ScorePoints,
			ManualJustification = report.ManualJustification,
			MemoError = report.MemoError,
			ApprovedBy = report.ApprovedBy,
			ApprovedAt = report.ApprovedAt,
			CancelledBy = report.CancelledBy,
			CancelledAt = report.CancelledAt,
			CancelReason = asSubject ? null : report.CancelReason,
			ReviewedAt = report.ReviewedAt,
			TraineeExplanation = report.Signatures.FirstOrDefault(s => s.Role == EvrSignatureRole.Trainee)?.Comment,
			Signatures = report.Signatures.OrderBy(s => s.SignedAt)
				.Select(s => new EvrReportSignatureDto { Role = s.Role, SignerName = s.SignerName, SignedAt = s.SignedAt }).ToList(),
			SigningRequests = report.SigningRequests.Select(s => new EvrSigningRequestDto
			{
				SigningRequestId = s.SigningRequestId,
				HeadEmployeeId = s.HeadEmployeeId,
				HeadName = s.HeadName,
				HeadEmail = s.HeadEmail,
				CcEmails = asSubject ? [] : EvrCcEmails.Split(s.CcEmails),
				Status = s.Status,
				SentBy = s.SentBy,
				SentByName = NameOf(s.SentBy),
				SentAt = s.SentAt,
				LastSentAt = s.LastSentAt,
				CompletedAt = s.CompletedAt,
				VoidedBy = s.VoidedBy,
				VoidedByName = NameOf(s.VoidedBy),
				VoidedAt = s.VoidedAt,
				VoidReason = s.VoidReason
			}).ToList(),
			Notes = notes.Select(n => new EvrReportNoteDto
			{
				ReportNoteId = n.ReportNoteId,
				Note = n.Note,
				CreatedBy = n.CreatedBy,
				CreatedByName = NameOf(n.CreatedBy),
				CreatedAt = n.CreatedAt
			}).ToList(),
			History = history.Select(h => new EvrHistoryDto { Action = h.Action, Detail = h.Detail, PerformedBy = h.PerformedBy, PerformedAt = h.PerformedAt }).ToList()
		});
	}

	public async Task<EvrMemoFile> GetMemoAsync(int reportId, CancellationToken ct = default) =>
		await Memo.RenderAsync(await _flow.VisibleAsync(currentUser, scope, reportId, ct), ct);

	// ---- Writes ------------------------------------------------------------------------------------------------------

	public async Task<ApiResponse<EvrManualResultDto>> CreateManualAsync(CreateManualEvrRequest request, CancellationToken ct = default)
	{
		var enrolmentId = request.EnrolmentId;
		var enrolment = await executor.FirstOrDefaultAsync(uow.Repository<EvrEnrolment>().Query().Where(e => e.EnrolmentId == enrolmentId), ct);
		// Scope first (404), then who may raise one (Admin, OM, BPM; never about yourself).
		await scope.EnsureCanViewAsync(ScopePolicies.Evr, EvrAccess.Ref(enrolmentId), enrolment?.AsScoped(), ct);
		await scope.EnsureCanCreateAboutAsync(ScopePolicies.Evr, enrolment.EmployeeId, ct);
		var actor = await currentUser.ActorAsync(ct);

		if (enrolment.Status != EvrEnrolmentStatus.Active) throw new ConflictException(EvrReportMessages.ManualInactive);
		if (EvrPeriodRules.EffectiveEnd(enrolment.WindowEnd, enrolment.PeriodEndDate) < DateOnly.FromDateTime(clock.Now))
			throw new ConflictException(EvrReportMessages.ManualPeriodEnded);

		var ruleSet = (await EvrRuleCatalogue.LoadAsync(uow, executor, ct)).Get(enrolment.RuleSetId);
		var ruleLevel = ruleSet.Levels.FirstOrDefault(l => l.Level == request.Level)
			?? throw new ConflictException(EvrReportMessages.ManualNoRuleLevel);
		enrolment.TraineeStatus = await executor.FirstOrDefaultAsync(uow.Repository<EvrTraineeStatus>().Query().Where(s => s.EnrolmentId == enrolmentId), ct);
		var occurrences = await executor.ToListAsync(uow.Repository<EvrOccurrence>().Query()
			.Where(o => o.EnrolmentId == enrolmentId).Select(o => new { o.ShiftDate, o.OccurrenceType }), ct);
		var employee = await EvrPeople.EmployeeAsync(uow, executor, enrolment.EmployeeId, ct);
		var team = await EvrPeople.RosterTeamAsync(uow, executor, enrolment.EmployeeId, ct);

		var report = await _flow.WithNumberRetryAsync(async () =>
		{
			var code = await new EvrDraftSequence(uow, executor, clock.Now.Year).NextAsync(ct);
			var created = EvrReportFactory.FromManual(enrolment, ruleLevel, ruleSet.ToSnapshot(), employee, team?.TeamName,
				occurrences.Select(o => new OccurrenceDate(o.ShiftDate, o.OccurrenceType)), request.Justification!, request.SanctionOverride, code);
			await uow.ExecuteInTransactionAsync(async () =>
			{
				await uow.Repository<EvrReport>().AddAsync(created, ct);
				await uow.SaveChangesAsync(ct);
				await _flow.HistoryAsync(created, EvrReportActions.ManualCreated,
					new { level = created.Level, justification = created.ManualJustification, sanctionOverride = created.SanctionOverride }, actor, ct);
				await uow.SaveChangesAsync(ct);
			}, ct);
			return created;
		});
		return ApiResponses.Ok(new EvrManualResultDto(report.ReportId, report.ReferenceCode), $"Manual EVR {report.ReferenceCode} created as a draft.");
	}

	public async Task<ApiResponse> OverrideAsync(int reportId, OverrideEvrRequest request, CancellationToken ct = default)
	{
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		if (report.Status != EvrReportStatus.DraftReady) throw new ConflictException(EvrReportMessages.OverrideDraftOnly);

		var sanction = Clean(request.SanctionOverride);
		var basis = Clean(request.PolicyBasisOverride);
		if (sanction is null && basis is null)
		{
			report.SanctionOverride = null;
			report.PolicyBasisOverride = null;
			report.OverrideReason = null;
			await _flow.HistoryAsync(report, EvrReportActions.OverrideCleared, null, actor, ct);
			await uow.SaveChangesAsync(ct);
			return ApiResponses.Ok("Override cleared.");
		}

		var reason = Clean(request.Reason)
			?? throw new ValidationException(new Dictionary<string, string[]> { ["reason"] = [EvrReportMessages.OverrideReasonRequired] });
		report.SanctionOverride = sanction;
		report.PolicyBasisOverride = basis;
		report.OverrideReason = reason;
		await _flow.HistoryAsync(report, EvrReportActions.Overridden, new { sanctionOverride = sanction, policyBasisOverride = basis, reason }, actor, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok("Override saved.");
	}

	public async Task<ApiResponse<EvrReportNoteDto>> AddNoteAsync(int reportId, AddEvrNoteRequest request, CancellationToken ct = default)
	{
		// Any status: a note on a cancelled or signed EVR is still useful.
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		var note = new EvrReportNote
		{
			ReportId = report.ReportId,
			Note = request.Note!.Trim(),
			// R16: CreatedAt is not stamped by the interceptor (CreatedBy is).
			CreatedAt = clock.Now
		};
		await uow.Repository<EvrReportNote>().AddAsync(note, ct);
		await _flow.HistoryAsync(report, EvrReportActions.NoteAdded, new { length = note.Note.Length }, actor, ct);
		await uow.SaveChangesAsync(ct);
		var employee = await EvrPeople.EmployeeAsync(uow, executor, actor, ct);
		return ApiResponses.Ok(new EvrReportNoteDto
		{
			ReportNoteId = note.ReportNoteId,
			Note = note.Note,
			CreatedBy = note.CreatedBy,
			CreatedByName = employee is null ? null : EvrPeople.NameOf(employee, actor),
			CreatedAt = note.CreatedAt
		}, "Note added.");
	}

	public async Task<ApiResponse> ApproveAsync(int reportId, ApproveEvrRequest request, CancellationToken ct = default)
	{
		var signature = EvrReportAccess.RequireSignature(request.Signature);
		var (report, warning) = await ApproveOneAsync(reportId, signature, ct);
		return ApiResponses.Ok(warning is null ? $"EVR {report.ReferenceCode} approved." : $"EVR {report.ReferenceCode} approved. {warning}");
	}

	public async Task<ApiResponse<EvrBulkResultDto>> ApproveManyAsync(ApproveManyEvrRequest request, CancellationToken ct = default)
	{
		var ids = EvrReportAccess.RequireIds(request.Ids, "approve");
		var signature = EvrReportAccess.RequireSignature(request.Signature);
		var result = await EvrReportAccess.BulkAsync(uow, logger, ids, "approved",
			async id => (await ApproveOneAsync(id, signature, ct)).Warning);
		return ApiResponses.Ok(result, EvrReportAccess.BulkMessage(result, "approved"));
	}

	public async Task<ApiResponse> IssueAsync(int reportId, CancellationToken ct = default)
	{
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		await _flow.IssueAsync(report, actor, ct);
		await uow.SaveChangesAsync(ct);
		// The memo now carries the issue date; a failure here leaves the EVR Issued with MemoStatus Failed.
		var memoOk = await Memo.RefreshStatusAsync(report, actor, ct);
		return ApiResponses.Ok(memoOk ? $"EVR {report.ReferenceCode} issued." : $"EVR {report.ReferenceCode} issued. {MemoWarning}");
	}

	public async Task<ApiResponse> RevertAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default)
	{
		var reason = EvrReportAccess.RequireReason(request.Reason);
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		await _flow.RevertAsync(report, actor, reason, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok($"EVR {report.ReferenceCode} returned to Draft Ready.");
	}

	public async Task<ApiResponse> CancelAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default)
	{
		var reason = EvrReportAccess.RequireReason(request.Reason);
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		await _flow.CancelAsync(report, actor, reason, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok($"EVR {report.ReferenceCode} cancelled.");
	}

	public async Task<ApiResponse> MarkReviewedAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default)
	{
		var reason = EvrReportAccess.RequireReason(request.Reason);
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		await _flow.MarkReviewedAsync(report, actor, reason, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok($"EVR {report.ReferenceCode} marked reviewed.");
	}

	public async Task<ApiResponse<EvrMemoStateDto>> RegenerateMemoAsync(int reportId, CancellationToken ct = default)
	{
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		if (report.Status == EvrReportStatus.Cancelled) throw new ConflictException(EvrReportMessages.CancelledHasNoMemo);
		// Nothing else was saved: a lost race here is the 409 (Reload and try again), not a memo warning.
		var ok = await Memo.RefreshStatusAsync(report, actor, ct, afterCommit: false);
		return ApiResponses.Ok(new EvrMemoStateDto(report.MemoStatus, report.MemoError), ok ? "Memo generated." : EvrReportMessages.MemoFailed);
	}

	// ---- Helpers -----------------------------------------------------------------------------------------------------

	private const string MemoWarning = "The memo could not be generated; regenerate it before issuing.";

	/// <summary>BR-EVR-004: one approval, retried once when another approval took the same number first; then the memo.</summary>
	private async Task<(EvrReport Report, string? Warning)> ApproveOneAsync(int reportId, string signature, CancellationToken ct)
	{
		var (report, actor) = await _flow.WithNumberRetryAsync(async () =>
		{
			var tracked = await _flow.EditableAsync(currentUser, scope, reportId, ct);
			var me = await currentUser.ActorAsync(ct);
			var employee = await EvrPeople.EmployeeAsync(uow, executor, me, ct);
			await _flow.ApproveAsync(tracked, me, EvrPeople.NameOf(employee, me), signature, ct);
			await uow.SaveChangesAsync(ct);
			return (tracked, me);
		});
		var memoOk = await Memo.RefreshStatusAsync(report, actor, ct);
		return (report, memoOk ? null : MemoWarning);
	}

	private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

	/// <param name="asSubject">R39: the row is about the caller - the override reason is withheld.</param>
	internal static EvrReportRowDto Row(EvrReport r, VwEvrTraineeEmployee? employee, bool asSubject) => new()
	{
		ReportId = r.ReportId,
		ReferenceCode = r.ReferenceCode,
		EnrolmentId = r.EnrolmentId,
		EmployeeId = r.EmployeeId,
		Eid = employee?.Eid,
		EmployeeName = EvrPeople.NameOf(employee, r.EmployeeId),
		DepartmentName = r.DepartmentName,
		TeamName = r.TeamName,
		Level = r.Level,
		SanctionName = r.SanctionName,
		SanctionOverride = r.SanctionOverride,
		EffectiveSanction = r.EffectiveSanction(),
		PolicyBasis = r.PolicyBasis,
		PolicyBasisOverride = r.PolicyBasisOverride,
		OverrideReason = asSubject ? null : r.OverrideReason,
		TriggerCounters = r.TriggerCounters,
		OccurrenceDates = EvrReportAccess.OccurrenceTexts(r.OccurrenceDatesJson),
		Status = r.Status,
		NeedsReview = r.NeedsReview,
		IsManual = r.IsManual,
		MemoStatus = r.MemoStatus,
		CreatedAt = r.CreatedAt,
		IssuedDate = r.IssuedDate,
		SigningState = r.SigningState(),
		HeadName = r.ActiveRequest()?.HeadName
	};
}
