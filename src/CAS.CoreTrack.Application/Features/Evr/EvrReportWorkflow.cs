using System.Globalization;
using System.Text.Json;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Records;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Evr;

// Plan 09 Task 2c: the EVR report lifecycle shared by the OPS page (EvrReportService), the signing request actions
// (EvrSigningRequestService), the sign page (EvrSigningService) and Team Violation Reports (EvrTeamService). Ported from
// the old portal's EvrReportService.cs / EvrSigningCleanup.cs. BR-EVR-008: an EVR is never deleted - the only rows ever
// removed are signatures (revert, void) and the old portal's occurrences.

/// <summary>The messages of the report lifecycle, in the old portal's wording.</summary>
public static class EvrReportMessages
{
	public const string NumberRace = "Could not allocate an EVR number; please try again.";
	public const string MemoBeforeIssue = "Generate the memo before issuing this EVR.";
	public const string MemoFailed = "The memo could not be generated.";
	public const string CancelledHasNoMemo = "A cancelled EVR has no memo.";
	public const string OverrideDraftOnly = "Only a Draft Ready EVR can be overridden.";
	public const string OverrideTooLong = "An override value is too long.";
	public const string OverrideReasonRequired = "A reason is required for an override.";
	public const string ManualInactive = "Only an active trainee can receive an EVR.";
	public const string ManualPeriodEnded = "This trainee's period has ended; a manual EVR can no longer be raised.";
	public const string ManualLevel = "Choose a level from 1 to 4.";
	public const string ManualNoRuleLevel = "The trainee's rule set has no such level.";
	public const string JustificationRequired = "A justification is required for a manual EVR.";
	public const string JustificationTooLong = "The justification is limited to 1000 characters.";
	public const string SanctionTooLong = "The sanction is limited to 200 characters.";
	public const string NoteEmpty = "The note is empty.";
	public const string NoteTooLong = "Notes are limited to 2000 characters.";
	public const string AlreadyCancelled = "This EVR is already cancelled.";
	public const string TeamCancelIssuedOnly = "Team leads can cancel issued EVRs only.";
	public const string AlreadySigned = "You have already signed this EVR.";
	public const string AlreadyOutForSigning = "This EVR is already out for signing. Resend or void it instead.";
	public const string HeadSigned = "Signed. The employee has been asked to acknowledge the EVR.";
	public const string TraineeSigned = "Thank you. Your acknowledgement has been recorded.";

	public const int MaxNoteLength = 2000;
	public const int MaxJustificationLength = 1000;
	public const int MaxSanctionLength = 200;
	public const int MaxPolicyBasisLength = 1000;
	public const int MaxOverrideReasonLength = 1000;
	public const int MaxBulk = 10;
	public const int MaxPreview = 50;

	public static string SelectAtLeastOne(string verb) => $"Select at least one EVR to {verb}.";
	public static string AtMost(string verb) => $"{char.ToUpperInvariant(verb[0])}{verb[1..]} at most {MaxBulk} EVRs at a time.";
}

/// <summary>evr.Histories.Action values written for an EVR (EntityType "Evr").</summary>
public static class EvrReportActions
{
	public const string ManualCreated = "ManualCreated";
	public const string Overridden = "Overridden";
	public const string OverrideCleared = "OverrideCleared";
	public const string NoteAdded = "NoteAdded";
	public const string Approved = "Approved";
	public const string Issued = "Issued";
	public const string Reverted = "Reverted";
	public const string Cancelled = "Cancelled";
	public const string MarkedReviewed = "MarkedReviewed";
	public const string MemoGenerated = "MemoGenerated";
	public const string MemoFailed = "MemoFailed";
	public const string SentForSigning = "SentForSigning";
	public const string SigningResent = "SigningResent";
	public const string SigningVoided = "SigningVoided";
	public const string SignatureRemoved = "SignatureRemoved";
	public const string HeadSigned = "HeadSigned";
	public const string TraineeSigned = "TraineeSigned";
}

/// <summary>Access and reading helpers of an EVR row.</summary>
internal static class EvrReportAccess
{
	public static RecordRef Ref(int reportId) => new("EVR", reportId);

	/// <summary>
	/// The EVR as a scoped record. IsSignedByEmployee is always false: the state machine (BR-EVR-002) governs what a
	/// signed EVR still allows (cancel, mark reviewed), so the record scope only answers reach, self and read-only.
	/// </summary>
	public static ScopedRecord AsScoped(this EvrReport report) => new(report.EmployeeId, report.CreatedBy, null, false);

	public static bool HasActiveRequest(this EvrReport report) =>
		report.SigningRequests.Any(s => s.Status == EvrSigningRequestStatus.Active);

	public static EvrSigningRequest? ActiveRequest(this EvrReport report) =>
		report.SigningRequests.FirstOrDefault(s => s.Status == EvrSigningRequestStatus.Active);

	public static bool HasSignature(this EvrReport report, string role) => report.Signatures.Any(s => s.Role == role);

	public static SigningSnapshot Snapshot(this EvrReport report) => new(
		report.Status, report.HasActiveRequest(), report.ActiveRequest()?.HeadEmployeeId,
		report.HasSignature(EvrSignatureRole.Head), report.HasSignature(EvrSignatureRole.Trainee), report.EmployeeId);

	public static string? SigningState(this EvrReport report) => EvrSigningState.For(
		report.Status, report.HasActiveRequest(), report.HasSignature(EvrSignatureRole.Head), report.HasSignature(EvrSignatureRole.Trainee));

	/// <summary>The "All" status filter value: every status, Cancelled included.</summary>
	public const string AllStatuses = "All";

	/// <summary>
	/// Ruling R11: lists hide Cancelled by default. Empty = every status but Cancelled; "All" = every status; any other
	/// value = that status only (so "Cancelled" shows the cancelled ones).
	/// </summary>
	public static IQueryable<EvrReport> WithStatus(this IQueryable<EvrReport> query, string? status)
	{
		if (string.IsNullOrWhiteSpace(status)) return query.Where(r => r.Status != EvrReportStatus.Cancelled);
		if (string.Equals(status.Trim(), AllStatuses, StringComparison.OrdinalIgnoreCase)) return query;
		var wanted = status.Trim();
		return query.Where(r => r.Status == wanted);
	}

	public static string EffectiveSanction(this EvrReport report) =>
		string.IsNullOrWhiteSpace(report.SanctionOverride) ? report.SanctionName : report.SanctionOverride;

	/// <summary>The stored <c>[{"date":"yyyy-MM-dd","type":"Absence"}]</c>; anything unreadable is skipped.</summary>
	public static IReadOnlyList<OccurrenceDate> Occurrences(string? json)
	{
		if (string.IsNullOrWhiteSpace(json)) return [];
		try
		{
			using var document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
			var list = new List<OccurrenceDate>();
			foreach (var item in document.RootElement.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("date", out var date)) continue;
				if (!DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
				var type = item.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? string.Empty : string.Empty;
				list.Add(new OccurrenceDate(day, type));
			}
			return list;
		}
		catch (JsonException)
		{
			return [];
		}
	}

	public static IReadOnlyList<string> OccurrenceTexts(string? json) =>
		Occurrences(json).Select(o => o.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();

	/// <summary>400 with the signature's own message (precedent: RecordLifecycle), before any scope check.</summary>
	public static string RequireSignature(string? signature) =>
		SignatureImage.Validate(signature) is { } error
			? throw new ValidationException(new Dictionary<string, string[]> { ["signature"] = [error] })
			: signature!;

	public static string RequireReason(string? reason) =>
		EvrSigningRules.ReasonError(reason) is { } error
			? throw new ValidationException(new Dictionary<string, string[]> { ["reason"] = [error] })
			: reason!.Trim();

	/// <summary>1 to <paramref name="max"/> distinct ids (400 otherwise).</summary>
	public static List<int> RequireIds(IReadOnlyList<int>? ids, string verb, int max = EvrReportMessages.MaxBulk)
	{
		var list = (ids ?? []).Where(id => id > 0).Distinct().ToList();
		var error = list.Count == 0 ? EvrReportMessages.SelectAtLeastOne(verb)
			: list.Count > max ? (max == EvrReportMessages.MaxBulk ? EvrReportMessages.AtMost(verb) : $"Select between 1 and {max} EVRs.")
			: null;
		return error is null ? list : throw new ValidationException(new Dictionary<string, string[]> { ["ids"] = [error] });
	}

	/// <summary>
	/// BR-EVR-001 / ADR 0006 for the OPS pages: the EVR (untracked, with signatures and requests) when the caller may
	/// read it, else 404 - an Agent never reaches the Violation Reports page, not even for their own EVR (they use My EVRs).
	/// </summary>
	public static async Task<EvrReport> VisibleAsync(this EvrReportWorkflow flow, ICurrentUser user, IRecordScope scope, int reportId, CancellationToken ct)
	{
		var reference = Ref(reportId);
		if (!await user.ReachesOthersAsync(ct)) throw reference.NotFound();
		var report = await flow.LoadAsync(reportId, ct);
		await scope.EnsureCanViewAsync(ScopePolicies.Evr, reference, report?.AsScoped(), ct);
		// R39: the subject's own EVR before it is Issued answers as a missing one.
		if (report!.IsHiddenFrom(await user.GetEmployeeIdAsync(ct))) throw reference.NotFound();
		return report;
	}

	/// <summary>
	/// The tracked EVR the caller may change: 404 out of scope (and, R39, the caller's own EVR before it is Issued, so a
	/// 409 never confirms it exists), 409 about themselves or read-only (HR). Scope runs first.
	/// </summary>
	public static async Task<EvrReport> EditableAsync(this EvrReportWorkflow flow, ICurrentUser user, IRecordScope scope, int reportId, CancellationToken ct)
	{
		var reference = Ref(reportId);
		var report = await flow.LoadTrackedAsync(reportId, ct);
		if (report is not null && report.IsHiddenFrom(await user.GetEmployeeIdAsync(ct))) throw reference.NotFound();
		await scope.EnsureCanEditAsync(ScopePolicies.Evr, reference, report?.AsScoped(), ct);
		return report!;
	}

	/// <summary>Loads the signatures and signing requests of untracked <paramref name="reports"/> in two queries.</summary>
	public static async Task AttachSigningAsync(IUnitOfWork uow, IQueryExecutor executor, IReadOnlyCollection<EvrReport> reports, CancellationToken ct)
	{
		var ids = reports.Select(r => r.ReportId).ToList();
		if (ids.Count == 0) return;
		var signatures = (await executor.ToListAsync(uow.Repository<EvrReportSignature>().Query().Where(s => ids.Contains(s.ReportId)), ct))
			.ToLookup(s => s.ReportId);
		var requests = (await executor.ToListAsync(uow.Repository<EvrSigningRequest>().Query().Where(s => ids.Contains(s.ReportId)), ct))
			.ToLookup(s => s.ReportId);
		foreach (var report in reports)
		{
			report.Signatures = signatures[report.ReportId].ToList();
			report.SigningRequests = requests[report.ReportId].OrderBy(s => s.SentAt).ThenBy(s => s.SigningRequestId).ToList();
		}
	}

	/// <summary>
	/// Runs <paramref name="action"/> for each id, one unit of work at a time (BR-EVR-002 bulk actions): a refused item
	/// is a failure with its message, the others go on. The action returns a warning or null.
	/// </summary>
	public static async Task<EvrBulkResultDto> BulkAsync(IUnitOfWork uow, ILogger logger, IReadOnlyList<int> ids, string verb,
		Func<int, Task<string?>> action)
	{
		var failures = new List<EvrBulkItemDto>();
		var warnings = new List<EvrBulkItemDto>();
		foreach (var id in ids)
		{
			try
			{
				if (await action(id) is { } warning) warnings.Add(new EvrBulkItemDto(id, warning));
			}
			catch (Exception e) when (e is NotFoundException or ConflictException or ForbiddenException)
			{
				failures.Add(new EvrBulkItemDto(id, e.Message));
			}
			catch (ValidationException e)
			{
				failures.Add(new EvrBulkItemDto(id, e.Errors.Values.SelectMany(v => v).FirstOrDefault() ?? e.Message));
			}
			catch (Exception e) when (e is not OperationCanceledException)
			{
				logger.LogError(e, "EVR bulk action failed for report {ReportId}", id);
				failures.Add(new EvrBulkItemDto(id, $"This EVR could not be {verb}."));
			}
			finally
			{
				uow.DiscardChanges();
			}
		}
		return new EvrBulkResultDto { DoneCount = ids.Count - failures.Count, FailedCount = failures.Count, Failures = failures, Warnings = warnings };
	}

	public static string BulkMessage(EvrBulkResultDto result, string verb) =>
		result.FailedCount == 0 ? $"{result.DoneCount} {verb}." : $"{result.DoneCount} {verb}, {result.FailedCount} not {verb}.";
}

/// <summary>
/// The state changes of an EVR (BR-EVR-002, -003, -004). Each move asks <see cref="EvrStateMachine"/> first (409), writes
/// its Histories row and sets its time columns from the clock (ruling R16). It never saves: the caller does, once.
/// </summary>
internal sealed class EvrReportWorkflow(IUnitOfWork uow, IQueryExecutor executor, IDateTimeProvider clock)
{
	public const string ReferenceCodeIndex = "UQ_Reports_ReferenceCode";
	public const string SignatureRoleIndex = "UQ_ReportSignatures_Report_Role";
	public const string ActiveRequestIndex = "UX_SigningRequests_Report_Active";

	private DateTime Now => clock.Now;

	/// <summary>The EVR tracked with its signatures, signing requests and level event; null when there is none.</summary>
	public Task<EvrReport?> LoadTrackedAsync(int reportId, CancellationToken ct) =>
		uow.Repository<EvrReport>().GetTrackedAsync(r => r.ReportId == reportId, ct,
			r => r.Signatures, r => r.SigningRequests, r => r.LevelEvent!);

	/// <summary>The EVR untracked with its signatures and signing requests; null when there is none.</summary>
	public async Task<EvrReport?> LoadAsync(int reportId, CancellationToken ct)
	{
		var report = await executor.FirstOrDefaultAsync(uow.Repository<EvrReport>().Query().Where(r => r.ReportId == reportId), ct);
		if (report is null) return null;
		report.Signatures = await executor.ToListAsync(uow.Repository<EvrReportSignature>().Query().Where(s => s.ReportId == reportId), ct);
		report.SigningRequests = await executor.ToListAsync(uow.Repository<EvrSigningRequest>().Query().Where(s => s.ReportId == reportId), ct);
		return report;
	}

	public Task HistoryAsync(EvrReport report, string action, object? detail, int? actor, CancellationToken ct) =>
		uow.Repository<EvrHistory>().AddAsync(EvrHistories.Create(EvrHistoryEntity.Evr, report.ReportId, action, detail, actor, Now), ct);

	/// <summary>
	/// BR-EVR-004: approve. Draft Ready only, not flagged; the first approval assigns EVR-YYYY-NNNN (Manila year), a
	/// re-approval keeps the number it holds. The Approver signature replaces any earlier one; the level event is Consumed.
	/// </summary>
	public async Task ApproveAsync(EvrReport report, int actor, string signerName, string signature, CancellationToken ct)
	{
		EvrStateMachine.EnsureCanTransition(report.Status, EvrReportStatus.Approved);
		EvrStateMachine.EnsureCanApprove(report.NeedsReview, report.LevelEvent?.Status);

		var previousCode = report.ReferenceCode;
		// BR-EVR-004: number assigned once - a reverted EVR keeps its EVR- code.
		if (EvrReferenceCode.NeedsIssuedCode(report.ReferenceCode))
			report.ReferenceCode = await NextIssuedCodeAsync(ct);

		foreach (var old in report.Signatures.Where(s => s.Role == EvrSignatureRole.Approver).ToList())
			await RemoveSignatureAsync(report, old, actor, "Replaced by a new approval", ct);
		report.Signatures.Add(new EvrReportSignature
		{
			ReportId = report.ReportId,
			Role = EvrSignatureRole.Approver,
			SignedBy = actor,
			SignerName = signerName,
			Signature = signature,
			// R16: the service sets every signing time.
			SignedAt = Now
		});

		report.Status = EvrReportStatus.Approved;
		report.ApprovedBy = actor;
		report.ApprovedAt = Now;
		if (report.LevelEvent is { } levelEvent)
		{
			levelEvent.Status = EvrLevelEventStatus.Consumed;
			levelEvent.ConsumedByReportId = report.ReportId;
			levelEvent.UpdatedAt = Now;
		}
		await HistoryAsync(report, EvrReportActions.Approved, new { referenceCode = report.ReferenceCode, previousCode }, actor, ct);
	}

	/// <summary>
	/// BR-EVR-004: the next EVR- number of this Manila year: the highest over EVERY row (Cancelled and migrated rows
	/// included, ruling R11) + 1. Two approvals racing for the same number meet UQ_Reports_ReferenceCode; the service retries once.
	/// </summary>
	public async Task<string> NextIssuedCodeAsync(CancellationToken ct)
	{
		var year = Now.Year;
		var prefix = EvrReferenceCode.PrefixFor(EvrReferenceCode.IssuedPrefix, year);
		var codes = await executor.ToListAsync(
			uow.Repository<EvrReport>().Query().Where(r => r.ReferenceCode.StartsWith(prefix)).Select(r => r.ReferenceCode), ct);
		return EvrReferenceCode.Next(EvrReferenceCode.IssuedPrefix, year, codes);
	}

	/// <summary>BR-EVR-002: issue. Approved only, and only once the memo rendered (MemoStatus Generated).</summary>
	public async Task IssueAsync(EvrReport report, int actor, CancellationToken ct)
	{
		EvrStateMachine.EnsureCanTransition(report.Status, EvrReportStatus.Issued);
		if (report.MemoStatus != EvrMemoStatus.Generated) throw new ConflictException(EvrReportMessages.MemoBeforeIssue);
		report.Status = EvrReportStatus.Issued;
		report.IssuedDate = DateOnly.FromDateTime(Now);
		await HistoryAsync(report, EvrReportActions.Issued, new { referenceCode = report.ReferenceCode, issuedDate = report.IssuedDate }, actor, ct);
	}

	/// <summary>
	/// BR-EVR-002: revert an Approved or Issued EVR to Draft Ready. The Active request is voided, the Approver signature
	/// removed, the memo and approval cleared; the EVR keeps its EVR- number (BR-EVR-004) and its level event is Pending again.
	/// </summary>
	public async Task RevertAsync(EvrReport report, int actor, string reason, CancellationToken ct)
	{
		EvrStateMachine.EnsureCanTransition(report.Status, EvrReportStatus.DraftReady);
		var from = report.Status;
		await VoidActiveAsync(report, actor, reason, ct);
		foreach (var approver in report.Signatures.Where(s => s.Role == EvrSignatureRole.Approver).ToList())
			await RemoveSignatureAsync(report, approver, actor, reason, ct);

		report.Status = EvrReportStatus.DraftReady;
		report.MemoStatus = EvrMemoStatus.None;
		report.MemoError = null;
		report.ApprovedBy = null;
		report.ApprovedAt = null;
		report.IssuedDate = null;
		if (report.LevelEvent is { Status: EvrLevelEventStatus.Consumed } levelEvent)
		{
			levelEvent.Status = EvrLevelEventStatus.Pending;
			levelEvent.ConsumedByReportId = null;
			levelEvent.UpdatedAt = Now;
		}
		await HistoryAsync(report, EvrReportActions.Reverted, new { from, reason, referenceCode = report.ReferenceCode }, actor, ct);
	}

	/// <summary>
	/// BR-EVR-002 / BR-EVR-008: cancel from any state but Cancelled - a status, never a delete. The Active request is
	/// voided; a Pending level event is Consumed so detection does not raise it again (2c addendum). The number is kept for good.
	/// </summary>
	public async Task CancelAsync(EvrReport report, int actor, string reason, CancellationToken ct)
	{
		EvrStateMachine.EnsureCanTransition(report.Status, EvrReportStatus.Cancelled);
		var from = report.Status;
		await VoidActiveAsync(report, actor, reason, ct);
		report.Status = EvrReportStatus.Cancelled;
		report.CancelledBy = actor;
		report.CancelledAt = Now;
		report.CancelReason = reason;
		if (report.LevelEvent is { Status: EvrLevelEventStatus.Pending } levelEvent)
		{
			levelEvent.Status = EvrLevelEventStatus.Consumed;
			levelEvent.ConsumedByReportId = report.ReportId;
			levelEvent.UpdatedAt = Now;
		}
		await HistoryAsync(report, EvrReportActions.Cancelled, new { from, reason, referenceCode = report.ReferenceCode }, actor, ct);
	}

	/// <summary>
	/// Voids the Active signing request, if any, and removes the head and trainee signatures it gathered (each with a
	/// Histories row naming the signer and time), so a new request may be sent. True when one was voided.
	/// </summary>
	public async Task<bool> VoidActiveAsync(EvrReport report, int actor, string reason, CancellationToken ct)
	{
		var active = report.ActiveRequest();
		if (active is null) return false;
		// R40 (SEC L3): the void updates the EVR row, so a head signature committed since this read makes the save 409.
		Touch(report);
		active.Status = EvrSigningRequestStatus.Voided;
		active.VoidedBy = actor;
		active.VoidedAt = Now;
		active.VoidReason = reason;
		foreach (var signature in report.Signatures.Where(s => s.Role is EvrSignatureRole.Head or EvrSignatureRole.Trainee).ToList())
			await RemoveSignatureAsync(report, signature, actor, reason, ct);
		await HistoryAsync(report, EvrReportActions.SigningVoided,
			new { signingRequestId = active.SigningRequestId, headName = active.HeadName, reason }, actor, ct);
		return true;
	}

	/// <summary>
	/// R40 (SEC L3): marks the tracked EVR modified (the OVR precedent: <c>Repository.Update</c>), so its save is an UPDATE
	/// of evr.Reports guarded by the RowVersion: a void, revert, cancel or head signature committed since this read makes
	/// the save 409 (UnitOfWork.ConcurrencyMessage). The interceptor stamps UpdatedAt / UpdatedBy; nothing else changes.
	/// Call it before changing the EVR: Update accepts the current values as the originals.
	/// </summary>
	public void Touch(EvrReport report) => uow.Repository<EvrReport>().Update(report);

	/// <summary>
	/// R40 (SEC L3) self-heal: head and trainee signatures belong to the Active request; with none Active (a void that
	/// lost a race before the fix, or a migrated row), any that remain are removed - each with its SignatureRemoved
	/// history row first, as on a void (ruling R11) - so the next request starts clean. True when any was removed.
	/// </summary>
	public async Task<bool> RemoveOrphanSignaturesAsync(EvrReport report, int actor, CancellationToken ct)
	{
		if (report.HasActiveRequest()) return false;
		var orphans = report.Signatures.Where(s => s.Role is EvrSignatureRole.Head or EvrSignatureRole.Trainee).ToList();
		foreach (var orphan in orphans)
			await RemoveSignatureAsync(report, orphan, actor, OrphanSignatureReason, ct);
		return orphans.Count > 0;
	}

	public const string OrphanSignatureReason = "Not tied to an active signing request";

	/// <summary>BR-EVR-008: a signature is the one EVR row that is removed; the Histories row keeps who signed and when.</summary>
	public async Task RemoveSignatureAsync(EvrReport report, EvrReportSignature signature, int actor, string reason, CancellationToken ct)
	{
		await HistoryAsync(report, EvrReportActions.SignatureRemoved,
			new { role = signature.Role, signerName = signature.SignerName, signedBy = signature.SignedBy, signedAt = signature.SignedAt, reason },
			actor, ct);
		report.Signatures.Remove(signature);
		if (signature.ReportSignatureId != 0) uow.Repository<EvrReportSignature>().Remove(signature);
	}

	/// <summary>BR-EVR-003: clear NeedsReview on a flagged Approved, Issued or Signed EVR.</summary>
	public async Task MarkReviewedAsync(EvrReport report, int actor, string reason, CancellationToken ct)
	{
		if (EvrSigningRules.MarkReviewedBlocker(report.NeedsReview, report.Status) is { } block) throw block.ToException();
		report.NeedsReview = false;
		report.ReviewedAt = Now;
		await HistoryAsync(report, EvrReportActions.MarkedReviewed, new { reason }, actor, ct);
	}

	/// <summary>
	/// Runs <paramref name="attempt"/> (load, change, save) and retries it ONCE when the save lost the EVR-number race
	/// (BR-EVR-004); a second loss is the 409 "Could not allocate an EVR number". Only the save can throw the unique
	/// violation, so nothing else is swallowed.
	/// </summary>
	public async Task<T> WithNumberRetryAsync<T>(Func<Task<T>> attempt)
	{
		try
		{
			return await attempt();
		}
		catch (UniqueConstraintException e) when (e.Is(ReferenceCodeIndex))
		{
			uow.DiscardChanges();
		}
		try
		{
			return await attempt();
		}
		catch (UniqueConstraintException e) when (e.Is(ReferenceCodeIndex))
		{
			uow.DiscardChanges();
			throw new ConflictException(EvrReportMessages.NumberRace, e);
		}
	}
}

/// <summary>
/// The memo PDF (ruling R6: rendered on demand, never stored). <see cref="RefreshStatusAsync"/> records whether it
/// renders (MemoStatus Generated or Failed), which gates Issue.
/// </summary>
internal sealed class EvrMemoRenderer(IUnitOfWork uow, IQueryExecutor executor, IPdfRenderer pdf, IDateTimeProvider clock, ILogger logger)
{
	public async Task<EvrMemoFile> RenderAsync(EvrReport report, CancellationToken ct)
	{
		if (report.Status == EvrReportStatus.Cancelled) throw new ConflictException(EvrReportMessages.CancelledHasNoMemo);
		var model = await ModelAsync(report, ct);
		var content = await pdf.RenderAsync(EvrMemoDocumentModel.Template, model, ct);
		return new EvrMemoFile(content, $"{model.Values.FileBaseName}.pdf");
	}

	/// <summary>
	/// Renders the memo and records the outcome on the tracked EVR, then saves. A failure is logged (type only) and
	/// stored as a generic MemoError; it never fails the action that asked for it. With <paramref name="afterCommit"/>
	/// (approve, issue: their own change is already saved) a save that loses a race to another change of the EVR is
	/// dropped and reported as false - the committed action still answers 200 with the memo warning, and Issue keeps
	/// asking for a regenerated memo. Without it (Regenerate memo) the 409 stands.
	/// </summary>
	public async Task<bool> RefreshStatusAsync(EvrReport report, int actor, CancellationToken ct, bool afterCommit = true)
	{
		bool ok;
		try
		{
			await RenderAsync(report, ct);
			ok = true;
		}
		catch (Exception e) when (e is not OperationCanceledException)
		{
			logger.LogError(e, "EVR memo render failed for report {ReportId}", report.ReportId);
			ok = false;
		}
		var (status, error) = (report.MemoStatus, report.MemoError);
		report.MemoStatus = ok ? EvrMemoStatus.Generated : EvrMemoStatus.Failed;
		report.MemoError = ok ? null : EvrReportMessages.MemoFailed;
		await uow.Repository<EvrHistory>().AddAsync(EvrHistories.Create(EvrHistoryEntity.Evr, report.ReportId,
			ok ? EvrReportActions.MemoGenerated : EvrReportActions.MemoFailed, null, actor, clock.Now), ct);
		try
		{
			await uow.SaveChangesAsync(ct);
		}
		catch (ConflictException) when (afterCommit)
		{
			// Final review Minor 1: the EVR changed between the committed action and this save (UnitOfWork's
			// concurrency 409). Nothing of this save was written; the stored memo status stands.
			logger.LogWarning("The memo status of EVR {ReportId} was not saved: the EVR changed at the same time", report.ReportId);
			uow.DiscardChanges();
			(report.MemoStatus, report.MemoError) = (status, error);
			return false;
		}
		return ok;
	}

	private async Task<EvrMemoDocumentModel> ModelAsync(EvrReport report, CancellationToken ct)
	{
		var employee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
		var enrolmentId = report.EnrolmentId;
		var window = await executor.FirstOrDefaultAsync(uow.Repository<EvrEnrolment>().Query()
			.Where(e => e.EnrolmentId == enrolmentId).Select(e => new { e.WindowStart, e.WindowEnd }), ct);
		var trainee = report.Signatures.FirstOrDefault(s => s.Role == EvrSignatureRole.Trainee);
		var values = EvrMemoContent.Build(new EvrMemoModel(
			report.ReferenceCode, report.Status, report.IssuedDate,
			EvrPeople.NameOf(employee, report.EmployeeId), report.EmployeePosition, report.DepartmentName, report.TeamName,
			window?.WindowStart, window?.WindowEnd,
			report.Level, report.SanctionName, report.SanctionOverride, report.PolicyBasis, report.PolicyBasisOverride,
			report.OverrideReason, report.ManualJustification,
			report.SkippedLevels, report.SupersededLevels, report.TriggerCounters,
			report.AbsenceCount, report.LateCount, report.LateMinutesTotal, report.ScorePercent, report.ScorePoints,
			EvrReportAccess.Occurrences(report.OccurrenceDatesJson).Select(o => o.Date).ToList(), trainee?.Comment));
		var signatures = report.Signatures
			.OrderBy(s => s.SignedAt)
			.Select(s => new EvrMemoSignature(s.Role, s.SignerName, s.SignedAt, s.Signature))
			.ToList();
		return new EvrMemoDocumentModel(values, signatures, report.Status == EvrReportStatus.DraftReady);
	}
}
