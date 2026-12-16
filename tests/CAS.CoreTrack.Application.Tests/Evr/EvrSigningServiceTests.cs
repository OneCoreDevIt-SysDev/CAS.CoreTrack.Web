using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Dashboard;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Infrastructure.Persistence.UnitOfWork;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Tests.Evr.EvrDb;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-004 signing (Plan 09 Task 2c): send / resend / void from the Violation Reports page, the sign page and its two
/// signatures, My EVRs, Team Violation Reports, the 403/404 matrix (R7, ADR 0006) and the Home sources (key evr) on
/// SQLite, so a projection that does not translate fails here.
/// </summary>
public sealed class EvrSigningServiceTests : IDisposable
{
	private readonly EvrDb _db = EvrReportKit.Create();

	public EvrSigningServiceTests() =>
		// The trainees' Team Roster lead is the default head: TlA for 10 and 11, TlB for 20.
		_db.Db.Exec("UPDATE app.EmployeeRosters SET TeamLeadId = CASE EmployeeId WHEN 20 THEN 3 ELSE 2 END");

	public void Dispose() => _db.Dispose();

	private static readonly SignEvrRequest Sign = new() { Signature = EvrReportKit.Signature };
	private static readonly EvrReasonRequest Because = new() { Reason = "Wrong head" };

	private Task<T> Requests<T>(int caller, Func<IEvrSigningRequestService, Task<T>> call, params string[] codes) => _db.As(caller, call, codes);
	private Task<T> Signing<T>(int caller, Func<IEvrSigningService, Task<T>> call, params string[] codes) => _db.As(caller, call, codes);
	private Task<T> Team<T>(int caller, Func<IEvrTeamService, Task<T>> call, params string[] codes) => _db.As(caller, call, codes);

	private long Histories(int reportId, string action) =>
		_db.Count("Histories", $"EntityType = 'Evr' AND EntityId = {reportId} AND Action = '{action}'");

	private async Task<int> SentAsync(int trainee = Trainee)
	{
		var id = _db.Report(trainee, EvrReportStatus.Issued);
		await Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest()));
		return id;
	}

	// ---- Send, resend, void -----------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_004_Send_GoesToTheRosterLead_WithAHistoryRow_AndAnEmail()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);

		var response = await Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest { CcEmails = ["hr@corp.test"] }));

		Assert.True(response.IsSuccess);
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id} AND Status = 'Active' AND HeadEmployeeId = {TlA} AND HeadEmail = 'e{TlA}@corp.test' " +
			$"AND SentBy = {Admin} AND SentAt = '2026-12-03 10:00:00' AND LastSentAt = '2026-12-03 10:00:00' AND CcEmails = 'hr@corp.test'"));
		Assert.Equal(1, Histories(id, EvrReportActions.SentForSigning));
		var mail = Assert.Single(_db.Db.Email.Sent);
		Assert.Equal([$"e{TlA}@corp.test"], mail.To);
		Assert.Equal(["hr@corp.test"], mail.Cc);
		Assert.Contains($"/trainee-attendance/sign/{id}", mail.HtmlBody);
		Assert.Null(mail.Attachments);
	}

	// R41 (SEC L6): the subject line carries the trainee's name; the hidden preheader is a constant, never the subject.
	[Fact]
	public async Task BR_EVR_004_R41_TheEmailPreheader_NeverCarriesHrisText()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);
		_db.Db.Exec($"UPDATE app.TraineeEmployeeView SET first_name = '<i>Ann</i>' WHERE employee_id = {Trainee}");

		await Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest()));

		var mail = Assert.Single(_db.Db.Email.Sent);
		Assert.Contains("<i>Ann</i>", mail.Subject, StringComparison.Ordinal);
		Assert.DoesNotContain("<i>Ann</i>", mail.HtmlBody, StringComparison.Ordinal);
		Assert.Contains(EvrSigningEmail.Preheader, mail.HtmlBody, StringComparison.Ordinal);
	}

	[Fact]
	public async Task BR_EVR_004_Send_OnlyAnIssuedEvr_OneActiveRequest()
	{
		var approved = _db.Report(Trainee, EvrReportStatus.Approved);
		var sent = await SentAsync(Trainee2);

		var a = await Assert.ThrowsAsync<ConflictException>(() => Requests(Admin, s => s.SendAsync(approved, new SendEvrForSigningRequest())));
		var b = await Assert.ThrowsAsync<ConflictException>(() => Requests(Admin, s => s.SendAsync(sent, new SendEvrForSigningRequest())));

		Assert.Equal("Only an issued EVR can be sent for signing.", a.Message);
		Assert.Equal(EvrReportMessages.AlreadyOutForSigning, b.Message);
	}

	[Fact]
	public async Task BR_EVR_004_Send_RaceForTheActiveRequest_Is409()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);
		_db.Db.BeforeNextSave = () =>
		{
			_db.Request(id, TlA);
			return Task.CompletedTask;
		};

		var refused = await Assert.ThrowsAsync<ConflictException>(() => Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest())));

		Assert.Equal(EvrReportMessages.AlreadyOutForSigning, refused.Message);
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id}"));
	}

	[Fact]
	public async Task BR_EVR_004_Send_Precheck_HeadWithoutLogin_Is409()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);
		_db.Db.Exec($"UPDATE app.CombinedUserInformationView SET is_active = 0 WHERE user_reference_id = {TlA}");

		var refused = await Assert.ThrowsAsync<ConflictException>(() => Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest())));

		Assert.Equal("The head has no CoreTrack login.", refused.Message);
		Assert.Equal(0, _db.Count("SigningRequests"));
	}

	[Fact]
	public async Task BR_EVR_004_Void_ThenANewRequestIsAllowed()
	{
		var id = await SentAsync();
		await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));

		await Requests(Admin, s => s.VoidAsync(id, Because));

		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id} AND Status = 'Voided' AND VoidedAt = '2026-12-03 10:00:00' AND VoidReason = 'Wrong head'"));
		Assert.Equal(0, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Head'"));
		Assert.Equal(1, Histories(id, EvrReportActions.SignatureRemoved));
		// R37: a chosen head must be the default head or reach the trainee (Admin reaches every trainee).
		await Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest { HeadEmployeeId = Admin }));
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id} AND Status = 'Active' AND HeadEmployeeId = {Admin}"));
		// The voided head no longer reaches the sign page through that request.
		await Assert.ThrowsAsync<ForbiddenException>(() => Signing(TlA, s => s.GetSignPageAsync(id)));
	}

	[Fact]
	public async Task BR_EVR_004_Resend_GoesToTheHead_ThenToTheTrainee()
	{
		var id = await SentAsync();
		_db.Db.Email.Sent.Clear();

		await Requests(Admin, s => s.ResendAsync(id));
		Assert.Equal([$"e{TlA}@corp.test"], _db.Db.Email.Sent.Last().To);
		await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));
		await Requests(Admin, s => s.ResendAsync(id));
		Assert.Equal([$"e{Trainee}@corp.test"], _db.Db.Email.Sent.Last().To);
		Assert.Equal(2, Histories(id, EvrReportActions.SigningResent));
	}

	[Fact]
	public async Task BR_EVR_004_Preview_ShowsTheDefaultHead_AndBlockers()
	{
		var issued = _db.Report(Trainee, EvrReportStatus.Issued);
		var draft = _db.Report(Trainee2, EvrReportStatus.DraftReady);
		var hidden = _db.Report(OtherTeamTrainee, EvrReportStatus.Issued);

		var rows = (await Requests(TlA, s => s.PreviewAsync(new EvrSigningPreviewRequest { Ids = [issued, draft, hidden] }))).Data!;

		Assert.Equal((TlA, (string?)null), (rows[0].HeadEmployeeId, rows[0].Blocker));
		Assert.Equal("Only an issued EVR can be sent for signing.", rows[1].Blocker);
		Assert.Equal(EvrSigningRequestService.NotFoundBlocker, rows[2].Blocker);
	}

	[Fact]
	public async Task BR_EVR_004_HeadCandidates_ExcludeTheTrainee_FlagTheLeadAndLogins()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);

		var rows = (await Requests(Admin, s => s.GetHeadCandidatesAsync(id, "First"))).Data!;

		Assert.DoesNotContain(rows, r => r.EmployeeId == Trainee);
		Assert.True(rows.Single(r => r.EmployeeId == TlA) is { IsTeamLead: true, HasLogin: true });
		Assert.True(rows.Count <= EvrSigningRequestService.MaxCandidates);
		// R37: the default head and anyone whose access reaches the trainee may be named; a peer or another team's lead not.
		Assert.Equal((true, true, false, false),
			(rows.Single(r => r.EmployeeId == TlA).CanBeHead, rows.Single(r => r.EmployeeId == Admin).CanBeHead,
				rows.Single(r => r.EmployeeId == Trainee2).CanBeHead, rows.Single(r => r.EmployeeId == TlB).CanBeHead));
	}

	// ---- R37 (SEC M1): the chosen head ---------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_004_R37_APeerAgentAsHead_Is409_NothingSent()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);

		var peer = await Assert.ThrowsAsync<ConflictException>(() =>
			Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest { HeadEmployeeId = Trainee2 })));
		var otherTeamLead = await Assert.ThrowsAsync<ConflictException>(() =>
			Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest { HeadEmployeeId = TlB })));

		Assert.Equal(EvrSigningRules.HeadOutOfReachMessage, peer.Message);
		Assert.Equal(EvrSigningRules.HeadOutOfReachMessage, otherTeamLead.Message);
		Assert.Equal(0, _db.Count("SigningRequests"));
		Assert.Empty(_db.Db.Email.Sent);
	}

	[Fact]
	public async Task BR_EVR_004_R37_TheDefaultHead_AndAnInReachLead_AreAllowed()
	{
		var byDefault = _db.Report(Trainee, EvrReportStatus.Issued);
		var inReach = _db.Report(Trainee2, EvrReportStatus.Issued);
		// Trainee2's roster lead is now TlB (the default head), yet TlA's Team Roster reach still covers Trainee2.
		_db.Db.Exec($"UPDATE app.EmployeeRosters SET TeamLeadId = {TlB} WHERE EmployeeId = {Trainee2}");

		await Requests(Admin, s => s.SendAsync(byDefault, new SendEvrForSigningRequest { HeadEmployeeId = TlA }));
		await Requests(Admin, s => s.SendAsync(inReach, new SendEvrForSigningRequest { HeadEmployeeId = TlA }));

		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {byDefault} AND Status = 'Active' AND HeadEmployeeId = {TlA}"));
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {inReach} AND Status = 'Active' AND HeadEmployeeId = {TlA}"));
	}

	// ---- R40 (SEC L3): a head signature never outlives its request ------------------------------------------------

	/// <summary>SQL Server moves a rowversion on every UPDATE; SQLite does not, so the race tests add the trigger.</summary>
	private void RowVersionMovesOnEveryUpdate() =>
		_db.Db.Exec("CREATE TRIGGER evr.ReportsRowVersion AFTER UPDATE ON Reports WHEN NEW.RowVersion = OLD.RowVersion " +
			"BEGIN UPDATE Reports SET RowVersion = randomblob(8) WHERE ReportId = NEW.ReportId; END;");

	[Fact]
	public async Task BR_EVR_004_R40_AVoidCommittedDuringTheHeadSignature_MakesTheSignature409()
	{
		var id = await SentAsync();
		RowVersionMovesOnEveryUpdate();
		_db.Db.BeforeNextSave = async () => await Requests(Admin, s => s.VoidAsync(id, Because));

		var refused = await Assert.ThrowsAsync<ConflictException>(() => Signing(TlA, s => s.SignAsHeadAsync(id, Sign)));

		Assert.Equal(UnitOfWork.ConcurrencyMessage, refused.Message);
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id} AND Status = 'Voided'"));
		Assert.Equal(0, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Head'"));
	}

	[Fact]
	public async Task BR_EVR_004_R40_AHeadSignatureCommittedDuringAVoid_MakesTheVoid409()
	{
		var id = await SentAsync();
		RowVersionMovesOnEveryUpdate();
		_db.Db.BeforeNextSave = async () => await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));

		var refused = await Assert.ThrowsAsync<ConflictException>(() => Requests(Admin, s => s.VoidAsync(id, Because)));

		Assert.Equal(UnitOfWork.ConcurrencyMessage, refused.Message);
		// The signature stands on a request that is still Active: no orphan.
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id} AND Status = 'Active'"));
		Assert.Equal(1, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Head'"));
	}

	[Fact]
	public async Task BR_EVR_004_R40_AnOrphanHeadSignature_IsClearedBySend_WithAHistoryRow()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);
		var voided = _db.Request(id, TlA, EvrSigningRequestStatus.Voided);
		_db.Sign(id, EvrSignatureRole.Head, TlA, voided);

		await Requests(Admin, s => s.SendAsync(id, new SendEvrForSigningRequest()));

		Assert.Equal(0, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Head'"));
		Assert.Equal(1, Histories(id, EvrReportActions.SignatureRemoved));
		// The new request's head signs as on any fresh request.
		Assert.Equal(EvrReportMessages.HeadSigned, (await Signing(TlA, s => s.SignAsHeadAsync(id, Sign))).Message);
		Assert.Equal(1, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Head'"));
	}

	// ---- Signatures -------------------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_004_HeadThenTrainee_SignsTheEvr_InOneUnitOfWork()
	{
		var id = await SentAsync();

		Assert.Equal(EvrReportMessages.HeadSigned, (await Signing(TlA, s => s.SignAsHeadAsync(id, Sign))).Message);
		Assert.Equal([$"e{Trainee}@corp.test"], _db.Db.Email.Sent.Last().To);
		_db.SetNow(new DateTime(2026, 12, 4, 9, 30, 0));
		var response = await Signing(Trainee, s => s.SignAsTraineeAsync(id, new SignEvrRequest { Signature = EvrReportKit.Signature, Explanation = " I was sick. " }));

		Assert.Equal(EvrReportMessages.TraineeSigned, response.Message);
		Assert.Equal(EvrReportStatus.Signed, _db.Status(id));
		Assert.Equal(1, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Trainee' AND SignedBy = {Trainee} AND Comment = 'I was sick.' AND SignedAt = '2026-12-04 09:30:00'"));
		Assert.Equal(1, _db.Count("SigningRequests", $"ReportId = {id} AND Status = 'Completed' AND CompletedAt = '2026-12-04 09:30:00'"));
		Assert.Equal(1, Histories(id, EvrReportActions.TraineeSigned));
		// The Signed notice goes to the sender (Admin); the memo is never attached.
		var notice = _db.Db.Email.Sent.Last();
		Assert.Equal([$"e{Admin}@corp.test"], notice.To);
		Assert.Null(notice.Attachments);
	}

	[Fact]
	public async Task BR_EVR_004_OneSignaturePerRole_ASecondIs409()
	{
		var id = await SentAsync();
		await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));

		var again = await Assert.ThrowsAsync<ConflictException>(() => Signing(TlA, s => s.SignAsHeadAsync(id, Sign)));

		Assert.Equal(EvrReportMessages.AlreadySigned, again.Message);
		Assert.Equal(1, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Head'"));
	}

	[Fact]
	public async Task BR_EVR_004_ARacingSecondHeadSignature_Is409()
	{
		var id = await SentAsync();
		var requestId = (int)_db.Scalar($"SELECT SigningRequestId FROM evr.SigningRequests WHERE ReportId = {id}");
		_db.Db.BeforeNextSave = () =>
		{
			_db.Sign(id, EvrSignatureRole.Head, TlA, requestId);
			return Task.CompletedTask;
		};

		var refused = await Assert.ThrowsAsync<ConflictException>(() => Signing(TlA, s => s.SignAsHeadAsync(id, Sign)));

		Assert.Equal(EvrReportMessages.AlreadySigned, refused.Message);
	}

	[Fact]
	public async Task BR_EVR_004_TheTraineeSignsAfterTheHead_Only()
	{
		var id = await SentAsync();

		var early = await Assert.ThrowsAsync<ConflictException>(() => Signing(Trainee, s => s.SignAsTraineeAsync(id, Sign)));

		Assert.Equal("Your immediate head must sign first.", early.Message);
		// The trainee is not the head: 403 on the head's action.
		var notHead = await Assert.ThrowsAsync<ForbiddenException>(() => Signing(Trainee, s => s.SignAsHeadAsync(id, Sign)));
		Assert.Equal(EvrSigningRules.NotSignerMessage, notHead.Message);
	}

	[Fact]
	public async Task BR_EVR_004_ATraineeCannotSignSomeoneElsesEvr_404()
	{
		var id = await SentAsync(Trainee2);
		await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));

		await Assert.ThrowsAsync<NotFoundException>(() => Signing(Trainee, s => s.SignAsTraineeAsync(id, Sign)));
		await Assert.ThrowsAsync<NotFoundException>(() => Signing(Trainee, s => s.GetSignPageAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => Signing(Trainee, s => s.GetMemoAsync(id)));
		Assert.Equal(EvrReportStatus.Issued, _db.Status(id));
	}

	[Fact]
	public async Task BR_EVR_004_ASignatureImageIsRequired_400()
	{
		var id = await SentAsync();

		await Assert.ThrowsAsync<ValidationException>(() => Signing(TlA, s => s.SignAsHeadAsync(id, new SignEvrRequest())));
		await Assert.ThrowsAsync<ValidationException>(() => Signing(Trainee, s => s.SignAsTraineeAsync(id,
			new SignEvrRequest { Signature = EvrReportKit.Signature, Explanation = new string('x', 2001) })));
	}

	// ---- Sign page and My EVRs (BR-EVR-001) -------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_001_SignPage_ForTheHeadAndTheTrainee()
	{
		var id = await SentAsync();

		var head = (await Signing(TlA, s => s.GetSignPageAsync(id))).Data!;
		var trainee = (await Signing(Trainee, s => s.GetSignPageAsync(id))).Data!;

		Assert.Equal((EvrSignatureRole.Head, true), (head.MyRole, head.CanSign));
		Assert.Equal((EvrSignatureRole.Trainee, false, "Your immediate head must sign first."), (trainee.MyRole, trainee.CanSign, trainee.WaitingMessage));
		Assert.Equal(EvrSigningStateName.AwaitingHead, trainee.SigningState);
	}

	[Fact]
	public async Task BR_EVR_001_AnAgentsOwnDraft_IsNotOnMyEvrs_AndIs404()
	{
		var draft = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var approved = _db.Report(Trainee, EvrReportStatus.Approved);
		var cancelled = _db.Report(Trainee, EvrReportStatus.Cancelled);
		var issued = _db.Report(Trainee, EvrReportStatus.Issued);
		var signed = _db.Report(Trainee, EvrReportStatus.Signed);
		_db.Report(Trainee2, EvrReportStatus.Issued);

		var mine = (await Signing(Trainee, s => s.GetMineAsync())).Data!;

		Assert.Equal([issued, signed], mine.Select(r => r.ReportId).Order());
		foreach (var id in new[] { draft, approved, cancelled })
			await Assert.ThrowsAsync<NotFoundException>(() => Signing(Trainee, s => s.GetSignPageAsync(id)));
	}

	[Fact]
	public async Task BR_EVR_001_SignPage_ReachedButNotASigner_Is403_OutOfReachIs404()
	{
		var id = await SentAsync(OtherTeamTrainee);
		_db.Db.Exec($"UPDATE evr.SigningRequests SET HeadEmployeeId = {TlB} WHERE ReportId = {id}");

		await Assert.ThrowsAsync<ForbiddenException>(() => Signing(Admin, s => s.GetSignPageAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => Signing(TlA, s => s.GetSignPageAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => Signing(TlA, s => s.SignAsHeadAsync(id, Sign)));
	}

	[Fact]
	public async Task BR_EVR_004_ToSign_ListsWhatWaitsOnMe()
	{
		var id = await SentAsync();

		Assert.Equal([id], (await Signing(TlA, s => s.GetToSignAsync(false))).Data!.Select(r => r.ReportId));
		Assert.Empty((await Signing(Trainee, s => s.GetToSignAsync(false))).Data!);
		await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));
		Assert.Empty((await Signing(TlA, s => s.GetToSignAsync(false))).Data!);
		Assert.Equal([id], (await Signing(TlA, s => s.GetToSignAsync(true))).Data!.Select(r => r.ReportId));
		Assert.Equal([id], (await Signing(Trainee, s => s.GetToSignAsync(false))).Data!.Select(r => r.ReportId));
	}

	// ---- Team Violation Reports -------------------------------------------------------------------------------------

	[Fact]
	public async Task R11_TeamList_HidesCancelledByDefault_AllAndCancelledShowIt()
	{
		var issued = _db.Report(Trainee, EvrReportStatus.Issued);
		var cancelled = _db.Report(Trainee2, EvrReportStatus.Cancelled);

		async Task<int[]> Ids(string? status) => (await Team(TlA, s => s.ListAsync(status))).Data!.Select(r => r.ReportId).Order().ToArray();

		Assert.Equal([issued], await Ids(null));
		Assert.Equal([issued], await Ids(""));
		Assert.Equal([issued, cancelled], await Ids("All"));
		Assert.Equal([cancelled], await Ids(EvrReportStatus.Cancelled));
	}

	[Fact]
	public async Task BR_EVR_001_Team_ListsTheLeadsTeamOnly_WithCanSign()
	{
		var mine = await SentAsync();
		_db.Report(OtherTeamTrainee, EvrReportStatus.Issued);

		var rows = (await Team(TlA, s => s.ListAsync(null))).Data!;

		var row = Assert.Single(rows);
		Assert.Equal((mine, true, true, "First2 Last2"), (row.ReportId, row.CanSign, row.CanCancel, row.TeamLeadName));
		Assert.Empty((await Team(Trainee, s => s.ListAsync(null))).Data!);
	}

	[Fact]
	public async Task BR_EVR_002_TeamCancel_IssuedOnly_AndScoped()
	{
		var issued = _db.Report(Trainee, EvrReportStatus.Issued);
		var signed = _db.Report(Trainee2, EvrReportStatus.Signed);
		var cancelled = _db.Report(Trainee2, EvrReportStatus.Cancelled);
		var hidden = _db.Report(OtherTeamTrainee, EvrReportStatus.Issued);

		var result = (await Team(TlA, s => s.CancelManyAsync(new TeamCancelManyEvrRequest { Ids = [issued, signed, cancelled, hidden], Reason = "Duplicate" }))).Data!;

		Assert.Equal((1, 3), (result.DoneCount, result.FailedCount));
		Assert.Equal(EvrReportMessages.TeamCancelIssuedOnly, result.Failures.Single(f => f.ReportId == signed).Message);
		Assert.Equal(EvrReportMessages.AlreadyCancelled, result.Failures.Single(f => f.ReportId == cancelled).Message);
		Assert.Equal(EvrReportStatus.Issued, _db.Status(hidden));
		Assert.Equal(EvrReportStatus.Cancelled, _db.Status(issued));
	}

	[Fact]
	public async Task BR_EVR_004_TeamSignMany_SignsWhereTheLeadIsTheHead()
	{
		var a = await SentAsync();
		var b = _db.Report(Trainee2, EvrReportStatus.Issued);

		var result = (await Team(TlA, s => s.SignManyAsync(new TeamSignManyEvrRequest { Ids = [a, b], Signature = EvrReportKit.Signature }))).Data!;

		Assert.Equal((1, 1), (result.DoneCount, result.FailedCount));
		Assert.Equal(1, _db.Count("ReportSignatures", $"ReportId = {a} AND Role = 'Head'"));
	}

	// ---- Home sources (key evr; relational) ----------------------------------------------------------------------------

	private async Task<TResult> HomeAsync<TSource, TResult>(int employeeId, Func<TSource, Task<TResult>> call, params string[] codes) where TSource : class
	{
		await using var request = _db.Db.Request(employeeId, codes);
		var source = request.ServiceProvider.GetServices<TSource>().Single(s => s is EvrAwaitingSource or EvrRecentSource);
		return await call(source);
	}

	[Fact]
	public async Task BR_ACC_007_EvrHomeAwaiting_CountsMyIssuedEvrsWithoutMySignature()
	{
		var id = await SentAsync();
		_db.Report(Trainee, EvrReportStatus.Signed);
		_db.Report(Trainee, EvrReportStatus.DraftReady);

		Assert.Equal(1, await HomeAsync<IAwaitingSignatureSource, int>(Trainee, s => s.CountAsync()));
		await Signing(TlA, s => s.SignAsHeadAsync(id, Sign));
		await Signing(Trainee, s => s.SignAsTraineeAsync(id, Sign));
		Assert.Equal(0, await HomeAsync<IAwaitingSignatureSource, int>(Trainee, s => s.CountAsync()));
	}

	[Fact]
	public async Task BR_ACC_008_EvrHomeRecent_IsScoped_AllStatuses_ButMyOwnOnlyWhenIssuedOrSigned()
	{
		// Ruling R30a: ScopePolicies.Evr over every status; an EVR about the caller only once Issued or Signed (R13 (bt)).
		var issued = _db.Report(Trainee, EvrReportStatus.Issued);
		var draft = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var approved = _db.Report(Trainee, EvrReportStatus.Approved);
		var cancelled = _db.Report(Trainee2, EvrReportStatus.Cancelled);
		var bravo = _db.Report(OtherTeamTrainee, EvrReportStatus.DraftReady);
		var leadsOwnDraft = _db.Report(TlA, EvrReportStatus.DraftReady);
		var signed = await SentAsync(Trainee2);
		await Signing(TlA, s => s.SignAsHeadAsync(signed, Sign));
		await Signing(Trainee2, s => s.SignAsTraineeAsync(signed, Sign));

		var lead = await HomeAsync<IRecentActivitySource, IReadOnlyList<RecentActivityRow>>(TlA, s => s.GetRecentAsync(20));
		var subject = await HomeAsync<IRecentActivitySource, IReadOnlyList<RecentActivityRow>>(Trainee, s => s.GetRecentAsync(20));
		var admin = await HomeAsync<IRecentActivitySource, IReadOnlyList<RecentActivityRow>>(Admin, s => s.GetRecentAsync(20));

		// A lead sees a Draft Ready (and every other status) in scope; another team's EVR stays hidden.
		Assert.Equal([issued, draft, approved, cancelled, signed], lead.Select(r => r.RecordId).Order());
		Assert.DoesNotContain(lead, r => r.RecordId == bravo || r.RecordId == leadsOwnDraft);
		Assert.Equal(("signed", (string?)null, "First11 Last11"), lead.Single(r => r.RecordId == signed) is var s ? (s.Action, s.ActorName, s.SubjectName) : default);
		Assert.Equal(("created", "First1 Last1"), lead.Single(r => r.RecordId == draft) is var d ? (d.Action, d.ActorName) : default);
		Assert.Equal("approved", lead.Single(r => r.RecordId == approved).Action);
		Assert.Equal("issued", lead.Single(r => r.RecordId == issued).Action);
		Assert.Equal("cancelled", lead.Single(r => r.RecordId == cancelled).Action);
		// The subject of a draft or an approval in progress does not see it; their Issued EVR they do.
		Assert.Equal([issued], subject.Select(r => r.RecordId));
		Assert.Contains(admin, r => r.RecordId == bravo || r.RecordId == leadsOwnDraft);
		// Relational: the scoped, filtered projection ran as SQL on SQLite.
		Assert.Contains(_db.Db.Executor.Sql, sql => sql.Contains("\"Reports\"", StringComparison.Ordinal));
	}
}
