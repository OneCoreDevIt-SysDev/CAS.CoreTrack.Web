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
/// BR-EVR-004 signing requests from the Violation Reports page (old portal EvrSigningService.cs): send an Issued EVR to
/// its head (one Active request at a time, UX_SigningRequests_Report_Active), send many, preview, head candidates,
/// resend and void. Scope (404) runs before every signing rule (403/409).
/// </summary>
public sealed class EvrSigningRequestService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IRecordScope scope,
	IDateTimeProvider clock,
	IEmailSender email,
	IEmailTemplate emailTemplate,
	IEmailLinks links,
	IEmployeeDirectory directory,
	ILogger<EvrSigningRequestService> logger) : IEvrSigningRequestService
{
	public const string NoEmployeeMessage = "This EVR's employee was not found in HRIS, so it cannot be sent for signing.";
	public const string EmailWarning = "The e-mail could not be sent; use Resend to try again.";
	public const string NotFoundBlocker = "This EVR was not found.";
	public const int MaxCandidates = 20;

	private readonly EvrReportWorkflow _flow = new(uow, executor, clock);
	private EvrSigningMailer Mailer => new(email, emailTemplate, logger);

	public async Task<ApiResponse> SendAsync(int reportId, SendEvrForSigningRequest request, CancellationToken ct = default)
	{
		var cc = Cc(request.CcEmails);
		var (report, warning) = await SendOneAsync(reportId, request.HeadEmployeeId, cc, ct);
		return ApiResponses.Ok(warning is null ? $"EVR {report.ReferenceCode} sent for signing." : $"EVR {report.ReferenceCode} sent for signing. {warning}");
	}

	public async Task<ApiResponse<EvrBulkResultDto>> SendManyAsync(SendManyEvrForSigningRequest request, CancellationToken ct = default)
	{
		var ids = EvrReportAccess.RequireIds(request.Ids, "send");
		var cc = Cc(request.CcEmails);
		var result = await EvrReportAccess.BulkAsync(uow, logger, ids, "sent", async id => (await SendOneAsync(id, null, cc, ct)).Warning);
		return ApiResponses.Ok(result, EvrReportAccess.BulkMessage(result, "sent"));
	}

	public async Task<ApiResponse<List<EvrSigningPreviewDto>>> PreviewAsync(EvrSigningPreviewRequest request, CancellationToken ct = default)
	{
		var ids = EvrReportAccess.RequireIds(request.Ids, "preview", EvrReportMessages.MaxPreview);
		var rows = new List<EvrSigningPreviewDto>();
		foreach (var id in ids)
		{
			EvrReport report;
			try
			{
				report = await _flow.VisibleAsync(currentUser, scope, id, ct);
			}
			catch (NotFoundException)
			{
				// Out of scope and missing read the same (ADR 0006).
				rows.Add(new EvrSigningPreviewDto { ReportId = id, Blocker = NotFoundBlocker });
				continue;
			}
			var target = await TargetAsync(report, null, ct);
			rows.Add(new EvrSigningPreviewDto
			{
				ReportId = id,
				ReferenceCode = report.ReferenceCode,
				TraineeName = target.Trainee is null ? null : EvrPeople.NameOf(target.Trainee, report.EmployeeId),
				HeadEmployeeId = target.HeadId,
				HeadName = target.HeadName,
				HeadEmail = target.HeadEmail,
				Blocker = EvrSigningRules.SendBlocker(report.Status, report.HasActiveRequest())?.Message ?? target.Blocker
			});
		}
		return ApiResponses.Ok(rows);
	}

	public async Task<ApiResponse<List<EvrHeadCandidateDto>>> GetHeadCandidatesAsync(int reportId, string? search, CancellationToken ct = default)
	{
		var report = await _flow.VisibleAsync(currentUser, scope, reportId, ct);
		var trainee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
		var traineeId = report.EmployeeId;
		var departmentId = trainee?.DepartmentId;

		var query = uow.Repository<VwEvrTraineeEmployee>().Query().Where(v => v.IsActive && v.EmployeeId != traineeId);
		if (!string.IsNullOrWhiteSpace(search))
		{
			var term = search.Trim();
			query = query.Where(v => v.FirstName.Contains(term) || v.LastName.Contains(term)
				|| (v.FirstName + " " + v.LastName).Contains(term) || (v.Eid != null && v.Eid.Contains(term)));
		}
		var people = await executor.ToListAsync(query
			.OrderBy(v => v.DepartmentId == departmentId ? 0 : 1).ThenBy(v => v.LastName).ThenBy(v => v.FirstName)
			.Take(MaxCandidates), ct);
		var logins = await EvrSigners.LoginsAsync(uow, executor, people.Select(p => p.EmployeeId).ToList(), ct);
		var rosterLead = await EvrSigners.DefaultHeadAsync(uow, executor, traineeId, null, ct);
		// R37: mark whom a send would accept (at most MaxCandidates lookups, memoised by the directory per request).
		var defaultHead = rosterLead ?? trainee?.ImmediateSuperiorId;
		var mayBeHead = new HashSet<int>();
		foreach (var p in people)
			if (await EvrHeadReach.MayBeHeadAsync(directory, p.EmployeeId, defaultHead, traineeId, ct)) mayBeHead.Add(p.EmployeeId);
		return ApiResponses.Ok(people.Select(p => new EvrHeadCandidateDto
		{
			CanBeHead = mayBeHead.Contains(p.EmployeeId),
			EmployeeId = p.EmployeeId,
			Name = EvrPeople.NameOf(p, p.EmployeeId),
			Eid = p.Eid,
			DepartmentName = p.DepartmentName,
			Position = p.Position,
			Email = EvrSigners.EmailOf(p.CompanyEmail, logins.GetValueOrDefault(p.EmployeeId)),
			HasLogin = logins.ContainsKey(p.EmployeeId),
			IsHrisHead = trainee?.ImmediateSuperiorId == p.EmployeeId,
			IsTeamLead = rosterLead == p.EmployeeId
		}).ToList());
	}

	public async Task<ApiResponse> ResendAsync(int reportId, CancellationToken ct = default)
	{
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		var (role, block) = EvrSigningRules.ResendTarget(report.Snapshot());
		if (block is not null) throw block.ToException();

		var active = report.ActiveRequest()!;
		active.LastSentAt = clock.Now;
		await _flow.HistoryAsync(report, EvrReportActions.SigningResent, new { signingRequestId = active.SigningRequestId, to = role }, actor, ct);
		await uow.SaveChangesAsync(ct);

		bool sent;
		string recipient;
		if (role == EvrSignatureRole.Head)
		{
			recipient = active.HeadName;
			sent = await Mailer.TrySendAsync(report.ReportId, [active.HeadEmail], EvrCcEmails.Split(active.CcEmails),
				EvrSigningEmail.HeadRequest(report.ReferenceCode, await TraineeNameAsync(report, ct), report.EffectiveSanction(), report.ReportId, links.AppUrl),
				"EVR TO SIGN", ct);
		}
		else
		{
			var trainee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
			var logins = await EvrSigners.LoginsAsync(uow, executor, [report.EmployeeId], ct);
			recipient = EvrPeople.NameOf(trainee, report.EmployeeId);
			var to = EvrSigners.EmailOf(trainee?.CompanyEmail, logins.GetValueOrDefault(report.EmployeeId));
			sent = await Mailer.TrySendAsync(report.ReportId, to is null ? [] : [to], null,
				EvrSigningEmail.TraineeRequest(report.ReferenceCode, report.EffectiveSanction(), report.ReportId, links.AppUrl), "EVR TO ACKNOWLEDGE", ct);
		}
		return ApiResponses.Ok(sent ? $"Signing request for {report.ReferenceCode} resent to {recipient}." : EmailWarning);
	}

	public async Task<ApiResponse> VoidAsync(int reportId, EvrReasonRequest request, CancellationToken ct = default)
	{
		var reason = EvrReportAccess.RequireReason(request.Reason);
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		if (EvrSigningRules.VoidBlocker(report.Snapshot()) is { } block) throw block.ToException();
		await _flow.VoidActiveAsync(report, actor, reason, ct);
		await uow.SaveChangesAsync(ct);
		return ApiResponses.Ok($"Signing request for {report.ReferenceCode} voided. You can send it again.");
	}

	// ---- Helpers -----------------------------------------------------------------------------------------------------

	private static List<string> Cc(IReadOnlyList<string>? raw)
	{
		var (emails, error) = EvrCcEmails.Parse(raw);
		return error is null ? emails : throw new ValidationException(new Dictionary<string, string[]> { ["ccEmails"] = [error] });
	}

	private sealed record Target(VwEvrTraineeEmployee? Trainee, int? HeadId, string? HeadName, string? HeadEmail, string? Blocker);

	/// <summary>The head a send would go to (the chosen one, else the default) and the precheck's 409 text, or null.</summary>
	private async Task<Target> TargetAsync(EvrReport report, int? chosenHeadId, CancellationToken ct)
	{
		var trainee = await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct);
		if (trainee is null) return new Target(null, null, null, null, NoEmployeeMessage);
		var defaultHeadId = await EvrSigners.DefaultHeadAsync(uow, executor, report.EmployeeId, trainee.ImmediateSuperiorId, ct);
		var headId = chosenHeadId ?? defaultHeadId;
		var head = headId is { } h ? await EvrPeople.EmployeeAsync(uow, executor, h, ct) : null;
		var logins = await EvrSigners.LoginsAsync(uow, executor, headId is { } x ? [report.EmployeeId, x] : [report.EmployeeId], ct);
		var headEmail = EvrSigners.EmailOf(head?.CompanyEmail, headId is { } y ? logins.GetValueOrDefault(y) : null);
		var blocker = EvrSigningRules.SendPrecheck(new SendCandidate(
			report.EmployeeId, headId, head?.IsActive == true, headEmail, headId is { } z && logins.ContainsKey(z),
			EvrSigners.EmailOf(trainee.CompanyEmail, logins.GetValueOrDefault(report.EmployeeId)), logins.ContainsKey(report.EmployeeId)));
		// R37 (SEC M1): a chosen head other than the default must reach the trainee under ScopePolicies.Evr.
		if (blocker is null && chosenHeadId is { } chosen && !await EvrHeadReach.MayBeHeadAsync(directory, chosen, defaultHeadId, report.EmployeeId, ct))
			blocker = EvrSigningRules.HeadOutOfReachMessage;
		return new Target(trainee, headId, head is null ? null : EvrPeople.NameOf(head, headId!.Value), headEmail, blocker);
	}

	private async Task<(EvrReport Report, string? Warning)> SendOneAsync(int reportId, int? chosenHeadId, IReadOnlyCollection<string> cc, CancellationToken ct)
	{
		var report = await _flow.EditableAsync(currentUser, scope, reportId, ct);
		var actor = await currentUser.ActorAsync(ct);
		if (EvrSigningRules.SendBlocker(report.Status, report.HasActiveRequest()) is { } block) throw block.ToException();
		var target = await TargetAsync(report, chosenHeadId, ct);
		if (target.Blocker is not null) throw new ConflictException(target.Blocker);
		// R40 (SEC L3) self-heal: no Active request here (SendBlocker), so any head or trainee signature left is an orphan.
		await _flow.RemoveOrphanSignaturesAsync(report, actor, ct);

		var now = clock.Now;
		var request = new EvrSigningRequest
		{
			ReportId = report.ReportId,
			HeadEmployeeId = target.HeadId!.Value,
			HeadName = target.HeadName!,
			HeadEmail = target.HeadEmail!,
			CcEmails = EvrCcEmails.Join(cc),
			Status = EvrSigningRequestStatus.Active,
			SentBy = actor,
			// R16: the service sets SentAt / LastSentAt.
			SentAt = now,
			LastSentAt = now
		};
		report.SigningRequests.Add(request);
		await _flow.HistoryAsync(report, EvrReportActions.SentForSigning,
			new { headEmployeeId = request.HeadEmployeeId, headName = request.HeadName, ccCount = cc.Count }, actor, ct);
		try
		{
			await uow.SaveChangesAsync(ct);
		}
		catch (UniqueConstraintException e) when (e.Is(EvrReportWorkflow.ActiveRequestIndex))
		{
			// Another send won the race for the one Active request.
			throw new ConflictException(EvrReportMessages.AlreadyOutForSigning, e);
		}

		var sent = await Mailer.TrySendAsync(report.ReportId, [request.HeadEmail], cc.ToList(),
			EvrSigningEmail.HeadRequest(report.ReferenceCode, EvrPeople.NameOf(target.Trainee, report.EmployeeId), report.EffectiveSanction(),
				report.ReportId, links.AppUrl), "EVR TO SIGN", ct);
		return (report, sent ? null : EmailWarning);
	}

	private async Task<string> TraineeNameAsync(EvrReport report, CancellationToken ct) =>
		EvrPeople.NameOf(await EvrPeople.EmployeeAsync(uow, executor, report.EmployeeId, ct), report.EmployeeId);
}
