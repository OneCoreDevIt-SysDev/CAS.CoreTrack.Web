using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-004 signatures (old portal EvrSigningService.Employee.cs, .Team.cs): who stands in which relation to an EVR,
/// and the two signing acts. Access: the EVR's trainee, or the head named on a non-voided request; anyone else is
/// held to their record scope (404 out of reach, ADR 0006) and, within reach, is not a signer (403). Only Issued and
/// Signed EVRs exist on the sign page (404 otherwise). One signature per role (UQ_ReportSignatures_Report_Role).
/// </summary>
internal sealed class EvrSignActions(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock,
	IEmailLinks links,
	EvrSigningMailer mailer)
{
	public const string HeadSignedMessage = EvrReportMessages.HeadSigned;
	public const string TraineeSignedMessage = EvrReportMessages.TraineeSigned;

	private readonly EvrReportWorkflow _flow = new(uow, executor, clock);

	public EvrReportWorkflow Flow => _flow;

	/// <summary>The EVR and the caller's role on it (Head, Trainee or null = within reach but not a signer).</summary>
	public async Task<(EvrReport Report, int Me, string? Role)> RelatedAsync(int reportId, bool tracked, CancellationToken ct)
	{
		var me = await currentUser.ActorAsync(ct);
		var report = tracked ? await _flow.LoadTrackedAsync(reportId, ct) : await _flow.LoadAsync(reportId, ct);
		var reference = EvrReportAccess.Ref(reportId);
		var role = report is null ? null
			: report.EmployeeId == me ? EvrSignatureRole.Trainee
			: report.SigningRequests.Any(s => s.HeadEmployeeId == me && s.Status != EvrSigningRequestStatus.Voided) ? EvrSignatureRole.Head
			: null;
		if (role is null) await scope.EnsureCanViewAsync(ScopePolicies.Evr, reference, report?.AsScoped(), ct);
		if (report!.Status is not (EvrReportStatus.Issued or EvrReportStatus.Signed)) throw reference.NotFound();
		return (report, me, role);
	}

	/// <summary>The caller's role, or 403 "You are not the signer for this EVR."</summary>
	public static string SignerRole(string? role) => role ?? throw new ForbiddenException(EvrSigningRules.NotSignerMessage);

	/// <summary>BR-EVR-004: the named head signs first; the trainee is e-mailed to acknowledge.</summary>
	public async Task<string> SignAsHeadAsync(int reportId, string signature, CancellationToken ct)
	{
		var (report, me, role) = await RelatedAsync(reportId, tracked: true, ct);
		SignerRole(role);
		if (EvrSigningRules.HeadSignBlocker(report.Snapshot(), me) is { } block) throw block.ToException();

		var active = report.ActiveRequest()!;
		// R40 (SEC L3): the signature also updates the EVR row, so a void, revert or cancel committed since this read
		// makes the save 409 and no head signature outlives its request.
		_flow.Touch(report);
		report.Signatures.Add(await NewSignatureAsync(report, active, EvrSignatureRole.Head, me, signature, null, ct));
		await _flow.HistoryAsync(report, EvrReportActions.HeadSigned, new { signingRequestId = active.SigningRequestId }, me, ct);
		await SaveSignatureAsync(ct);

		var trainee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
		var logins = await EvrSigners.LoginsAsync(uow, executor, [report.EmployeeId], ct);
		var to = EvrSigners.EmailOf(trainee?.CompanyEmail, logins.GetValueOrDefault(report.EmployeeId));
		await mailer.TrySendAsync(report.ReportId, to is null ? [] : [to], null,
			EvrSigningEmail.TraineeRequest(report.ReferenceCode, report.EffectiveSanction(), report.ReportId, links.AppUrl), "EVR TO ACKNOWLEDGE", ct);
		return HeadSignedMessage;
	}

	/// <summary>
	/// BR-EVR-004: the trainee acknowledges after the head (optional explanation); in the same unit of work the EVR moves
	/// Issued to Signed (BR-EVR-002) and the request is Completed. The sender gets the Signed notice, Cc the request's Cc.
	/// </summary>
	public async Task<string> SignAsTraineeAsync(int reportId, string signature, string? explanation, CancellationToken ct)
	{
		var (report, me, role) = await RelatedAsync(reportId, tracked: true, ct);
		SignerRole(role);
		if (EvrSigningRules.TraineeSignBlocker(report.Snapshot(), me) is { } block) throw block.ToException();
		EvrStateMachine.EnsureCanTransition(report.Status, EvrReportStatus.Signed);

		var active = report.ActiveRequest()!;
		var comment = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
		report.Signatures.Add(await NewSignatureAsync(report, active, EvrSignatureRole.Trainee, me, signature, comment, ct));
		report.Status = EvrReportStatus.Signed;
		active.Status = EvrSigningRequestStatus.Completed;
		active.CompletedAt = clock.Now;
		await _flow.HistoryAsync(report, EvrReportActions.TraineeSigned,
			new { signingRequestId = active.SigningRequestId, explanation = comment is not null }, me, ct);
		await SaveSignatureAsync(ct);

		var sender = await EvrPeople.EmployeeAsync(uow, executor, active.SentBy, ct);
		var logins = await EvrSigners.LoginsAsync(uow, executor, [active.SentBy], ct);
		var to = EvrSigners.EmailOf(sender?.CompanyEmail, logins.GetValueOrDefault(active.SentBy));
		var trainee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
		await mailer.TrySendAsync(report.ReportId, to is null ? [] : [to], EvrCcEmails.Split(active.CcEmails),
			EvrSigningEmail.SignedNotice(report.ReferenceCode, EvrPeople.NameOf(trainee, report.EmployeeId), links.AppUrl), "EVR SIGNED", ct);
		return TraineeSignedMessage;
	}

	private async Task<EvrReportSignature> NewSignatureAsync(EvrReport report, EvrSigningRequest request, string role, int me,
		string signature, string? comment, CancellationToken ct) => new()
		{
			ReportId = report.ReportId,
			SigningRequestId = request.SigningRequestId,
			Role = role,
			SignedBy = me,
			SignerName = EvrPeople.NameOf(await EvrPeople.EmployeeAsync(uow, executor, me, ct), me),
			Signature = signature,
			Comment = comment,
			// R16: the service sets every signing time; never invented, always the moment of the act.
			SignedAt = clock.Now
		};

	private async Task SaveSignatureAsync(CancellationToken ct)
	{
		try
		{
			await uow.SaveChangesAsync(ct);
		}
		catch (UniqueConstraintException e) when (e.Is(EvrReportWorkflow.SignatureRoleIndex))
		{
			// A second signature for the same role lost the race (a double click, two tabs).
			throw new ConflictException(EvrReportMessages.AlreadySigned, e);
		}
	}
}

/// <summary>My EVRs and the EVR sign page (Plan 09 Task 2c; permission evr.acknowledge).</summary>
public sealed class EvrSigningService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock,
	IPdfRenderer pdf,
	IEmailSender email,
	IEmailTemplate emailTemplate,
	IEmailLinks links,
	ILogger<EvrSigningService> logger) : IEvrSigningService
{
	private EvrSignActions Actions => new(uow, executor, currentUser, scope, clock, links, new EvrSigningMailer(email, emailTemplate, logger));

	public async Task<ApiResponse<List<EvrMyReportDto>>> GetMineAsync(CancellationToken ct = default)
	{
		var me = await currentUser.ActorAsync(ct);
		// BR-EVR-001: the caller's own Issued and Signed EVRs only (never a draft, an approval in progress or a cancelled one).
		var reports = await executor.ToListAsync(uow.Repository<EvrReport>().Query()
			.Where(r => r.EmployeeId == me && (r.Status == EvrReportStatus.Issued || r.Status == EvrReportStatus.Signed))
			.OrderByDescending(r => r.IssuedDate).ThenByDescending(r => r.ReportId), ct);
		return ApiResponses.Ok(await RowsAsync(reports, ct));
	}

	public async Task<ApiResponse<List<EvrMyReportDto>>> GetToSignAsync(bool includeSigned, CancellationToken ct = default)
	{
		var me = await currentUser.ActorAsync(ct);
		var asHead = uow.Repository<EvrSigningRequest>().Query()
			.Where(s => s.HeadEmployeeId == me && s.Status != EvrSigningRequestStatus.Voided).Select(s => s.ReportId);
		var reports = await executor.ToListAsync(uow.Repository<EvrReport>().Query()
			.Where(r => (r.EmployeeId == me || asHead.Contains(r.ReportId))
				&& (r.Status == EvrReportStatus.Issued || r.Status == EvrReportStatus.Signed))
			.OrderByDescending(r => r.IssuedDate).ThenByDescending(r => r.ReportId), ct);
		await EvrReportAccess.AttachSigningAsync(uow, executor, reports, ct);
		var waiting = reports.Where(r => includeSigned || AwaitsMe(r, me)).ToList();
		return ApiResponses.Ok(await RowsAsync(waiting, ct));
	}

	public async Task<ApiResponse<EvrSignPageDto>> GetSignPageAsync(int reportId, CancellationToken ct = default)
	{
		var (report, me, role) = await Actions.RelatedAsync(reportId, tracked: false, ct);
		var myRole = EvrSignActions.SignerRole(role);
		var block = myRole == EvrSignatureRole.Head
			? EvrSigningRules.HeadSignBlocker(report.Snapshot(), me)
			: EvrSigningRules.TraineeSignBlocker(report.Snapshot(), me);
		var employee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
		var request = report.ActiveRequest() ?? report.SigningRequests.Where(s => s.Status == EvrSigningRequestStatus.Completed)
			.OrderByDescending(s => s.SentAt).FirstOrDefault();
		return ApiResponses.Ok(new EvrSignPageDto
		{
			ReportId = report.ReportId,
			ReferenceCode = report.ReferenceCode,
			TraineeName = EvrPeople.NameOf(employee, report.EmployeeId),
			Eid = employee?.Eid,
			Position = report.EmployeePosition,
			DepartmentName = report.DepartmentName,
			TeamName = report.TeamName,
			Level = report.Level,
			Sanction = report.EffectiveSanction(),
			PolicyBasis = string.IsNullOrWhiteSpace(report.PolicyBasisOverride) ? report.PolicyBasis : report.PolicyBasisOverride,
			OccurrenceDates = EvrReportAccess.OccurrenceTexts(report.OccurrenceDatesJson),
			AbsenceCount = report.AbsenceCount,
			LateCount = report.LateCount,
			LateMinutesTotal = report.LateMinutesTotal,
			IssuedDate = report.IssuedDate,
			Status = report.Status,
			SigningState = report.SigningState(),
			HeadName = request?.HeadName,
			MyRole = myRole,
			CanSign = block is null,
			WaitingMessage = block?.Message,
			TraineeExplanation = report.Signatures.FirstOrDefault(s => s.Role == EvrSignatureRole.Trainee)?.Comment,
			MemoAvailable = true,
			Signatures = report.Signatures.Where(s => s.Role is EvrSignatureRole.Head or EvrSignatureRole.Trainee).OrderBy(s => s.SignedAt)
				.Select(s => new EvrSignPageSignatureDto { Role = s.Role, SignerName = s.SignerName, SignedAt = s.SignedAt, Signature = s.Signature })
				.ToList()
		});
	}

	public async Task<EvrMemoFile> GetMemoAsync(int reportId, CancellationToken ct = default)
	{
		var (report, _, role) = await Actions.RelatedAsync(reportId, tracked: false, ct);
		EvrSignActions.SignerRole(role);
		return await new EvrMemoRenderer(uow, executor, pdf, clock, logger).RenderAsync(report, ct);
	}

	public async Task<ApiResponse> SignAsHeadAsync(int reportId, SignEvrRequest request, CancellationToken ct = default)
	{
		var signature = EvrReportAccess.RequireSignature(request.Signature);
		return ApiResponses.Ok(await Actions.SignAsHeadAsync(reportId, signature, ct));
	}

	public async Task<ApiResponse> SignAsTraineeAsync(int reportId, SignEvrRequest request, CancellationToken ct = default)
	{
		var signature = EvrReportAccess.RequireSignature(request.Signature);
		if (EvrSigningRules.ExplanationError(request.Explanation) is { } error)
			throw new ValidationException(new Dictionary<string, string[]> { ["explanation"] = [error] });
		return ApiResponses.Ok(await Actions.SignAsTraineeAsync(reportId, signature, request.Explanation, ct));
	}

	// ---- Helpers -----------------------------------------------------------------------------------------------------

	private static bool AwaitsMe(EvrReport r, int me)
	{
		if (r.Status != EvrReportStatus.Issued || r.ActiveRequest() is not { } active) return false;
		var headSigned = r.HasSignature(EvrSignatureRole.Head);
		return (active.HeadEmployeeId == me && !headSigned)
			|| (r.EmployeeId == me && headSigned && !r.HasSignature(EvrSignatureRole.Trainee));
	}

	private async Task<List<EvrMyReportDto>> RowsAsync(List<EvrReport> reports, CancellationToken ct)
	{
		await EvrReportAccess.AttachSigningAsync(uow, executor, reports, ct);
		var people = await EvrPeople.EmployeesAsync(uow, executor, reports.Select(r => r.EmployeeId).ToList(), ct);
		return reports.Select(r =>
		{
			var employee = people.GetValueOrDefault(r.EmployeeId);
			return new EvrMyReportDto
			{
				ReportId = r.ReportId,
				ReferenceCode = r.ReferenceCode,
				TraineeName = EvrPeople.NameOf(employee, r.EmployeeId),
				Eid = employee?.Eid,
				DepartmentName = r.DepartmentName,
				Level = r.Level,
				Sanction = r.EffectiveSanction(),
				IssuedDate = r.IssuedDate,
				Status = r.Status,
				SigningState = r.SigningState(),
				// Ruling R6: the memo renders on demand for any Issued or Signed EVR.
				MemoAvailable = true,
				HeadSignedAt = r.Signatures.FirstOrDefault(s => s.Role == EvrSignatureRole.Head)?.SignedAt,
				TraineeSignedAt = r.Signatures.FirstOrDefault(s => s.Role == EvrSignatureRole.Trainee)?.SignedAt
			};
		}).ToList();
	}
}

/// <summary>
/// Team Violation Reports (Plan 09 Task 2c; old portal EvrReportService.Team.cs; permission evr.team): the EVRs of the
/// caller's reach (ScopePolicies.Evr), bulk sign as head, bulk cancel of Issued EVRs and the memo.
/// </summary>
public sealed class EvrTeamService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock,
	IPdfRenderer pdf,
	IEmailSender email,
	IEmailTemplate emailTemplate,
	IEmailLinks links,
	ILogger<EvrTeamService> logger) : IEvrTeamService
{
	private EvrSignActions Actions => new(uow, executor, currentUser, scope, clock, links, new EvrSigningMailer(email, emailTemplate, logger));

	public async Task<ApiResponse<List<EvrTeamReportDto>>> ListAsync(string? status, CancellationToken ct = default)
	{
		if (!await currentUser.ReachesOthersAsync(ct)) return ApiResponses.Ok(new List<EvrTeamReportDto>());
		var me = await currentUser.GetEmployeeIdAsync(ct) ?? 0;
		var query = await scope.ApplyAsync(uow.Repository<EvrReport>().Query(), ScopePolicies.Evr, r => r.EmployeeId, ct);
		// R39: an EVR about the caller only once Issued or Signed.
		query = query.ShownTo(me).WithStatus(status);
		var reports = await executor.ToListAsync(query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.ReportId), ct);
		await EvrReportAccess.AttachSigningAsync(uow, executor, reports, ct);
		var employeeIds = reports.Select(r => r.EmployeeId).Distinct().ToList();
		var people = await EvrPeople.EmployeesAsync(uow, executor, employeeIds, ct);
		var teams = await Shared.Roster.RosterTeamNames.CurrentTeamsAsync(uow, executor, employeeIds, ct);
		var leads = new Dictionary<int, int?>();
		foreach (var id in employeeIds) leads[id] = await EvrSigners.DefaultHeadAsync(uow, executor, id, null, ct);
		var leadPeople = await EvrPeople.EmployeesAsync(uow, executor, leads.Values.OfType<int>().ToList(), ct);

		return ApiResponses.Ok(reports.Select(r =>
		{
			var employee = people.GetValueOrDefault(r.EmployeeId);
			var lead = leads.GetValueOrDefault(r.EmployeeId);
			return new EvrTeamReportDto
			{
				ReportId = r.ReportId,
				ReferenceCode = r.ReferenceCode,
				EmployeeId = r.EmployeeId,
				Eid = employee?.Eid,
				TraineeName = EvrPeople.NameOf(employee, r.EmployeeId),
				TeamName = teams.GetValueOrDefault(r.EmployeeId)?.TeamName ?? r.TeamName,
				TeamLeadName = lead is { } l ? EvrPeople.NameOf(leadPeople.GetValueOrDefault(l), l) : null,
				Level = r.Level,
				SanctionName = r.SanctionName,
				SanctionOverride = r.SanctionOverride,
				EffectiveSanction = r.EffectiveSanction(),
				Status = r.Status,
				SigningState = r.SigningState(),
				HeadName = r.ActiveRequest()?.HeadName,
				CreatedAt = r.CreatedAt,
				IssuedDate = r.IssuedDate,
				MemoAvailable = r.Status != EvrReportStatus.Cancelled,
				CanSign = EvrSigningRules.HeadSignBlocker(r.Snapshot(), me) is null,
				CanCancel = r.Status == EvrReportStatus.Issued && r.EmployeeId != me
			};
		}).ToList());
	}

	public async Task<EvrMemoFile> GetMemoAsync(int reportId, CancellationToken ct = default)
	{
		var flow = new EvrReportWorkflow(uow, executor, clock);
		var report = await flow.VisibleAsync(currentUser, scope, reportId, ct);
		return await new EvrMemoRenderer(uow, executor, pdf, clock, logger).RenderAsync(report, ct);
	}

	public async Task<ApiResponse<EvrBulkResultDto>> SignManyAsync(TeamSignManyEvrRequest request, CancellationToken ct = default)
	{
		var ids = EvrReportAccess.RequireIds(request.Ids, "sign");
		var signature = EvrReportAccess.RequireSignature(request.Signature);
		var result = await EvrReportAccess.BulkAsync(uow, logger, ids, "signed", async id =>
		{
			await Actions.SignAsHeadAsync(id, signature, ct);
			return null;
		});
		return ApiResponses.Ok(result, EvrReportAccess.BulkMessage(result, "signed"));
	}

	public async Task<ApiResponse<EvrBulkResultDto>> CancelManyAsync(TeamCancelManyEvrRequest request, CancellationToken ct = default)
	{
		var ids = EvrReportAccess.RequireIds(request.Ids, "cancel");
		var reason = EvrReportAccess.RequireReason(request.Reason);
		var flow = new EvrReportWorkflow(uow, executor, clock);
		var result = await EvrReportAccess.BulkAsync(uow, logger, ids, "cancelled", async id =>
		{
			// Scope first (404), then the team page's own rule: Issued EVRs only.
			var report = await flow.EditableAsync(currentUser, scope, id, ct);
			var actor = await currentUser.ActorAsync(ct);
			if (report.Status == EvrReportStatus.Cancelled) throw new ConflictException(EvrReportMessages.AlreadyCancelled);
			if (report.Status != EvrReportStatus.Issued) throw new ConflictException(EvrReportMessages.TeamCancelIssuedOnly);
			await flow.CancelAsync(report, actor, reason, ct);
			await uow.SaveChangesAsync(ct);
			return null;
		});
		return ApiResponses.Ok(result, EvrReportAccess.BulkMessage(result, "cancelled"));
	}
}
