using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrDb;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// The Violation Reports lifecycle through <see cref="IEvrReportService"/> (Plan 09 Task 2c): the state machine at the
/// service (BR-EVR-002), the EVR number (BR-EVR-004), revert, cancel, notes, override, manual EVRs, the memo (R6) and
/// the record scope (BR-EVR-001, ADR 0006).
/// </summary>
public sealed class EvrReportServiceTests : IDisposable
{
	private readonly EvrDb _db = EvrReportKit.Create();

	public void Dispose() => _db.Dispose();

	private Task<T> As<T>(int caller, Func<IEvrReportService, Task<T>> call, params string[] codes) => _db.As(caller, call, codes);

	private static readonly ApproveEvrRequest Approve = new() { Signature = EvrReportKit.Signature };
	private static readonly EvrReasonRequest Because = new() { Reason = "Raised in error" };

	private long Histories(int reportId, string action) =>
		_db.Count("Histories", $"EntityType = 'Evr' AND EntityId = {reportId} AND Action = '{action}'");

	// ---- BR-EVR-002: every state x every action -------------------------------------------------------------------

	public static TheoryData<string, string, bool> Moves()
	{
		string[] states = [EvrReportStatus.DraftReady, EvrReportStatus.Approved, EvrReportStatus.Issued, EvrReportStatus.Signed, EvrReportStatus.Cancelled];
		var data = new TheoryData<string, string, bool>();
		foreach (var state in states)
		{
			data.Add(state, "approve", state == EvrReportStatus.DraftReady);
			data.Add(state, "issue", state == EvrReportStatus.Approved);
			// Revert only from Approved or Issued; Signed cannot revert (cancel and re-raise instead).
			data.Add(state, "revert", state is EvrReportStatus.Approved or EvrReportStatus.Issued);
			// Cancel from every non-cancelled state.
			data.Add(state, "cancel", state != EvrReportStatus.Cancelled);
		}
		return data;
	}

	[Theory]
	[MemberData(nameof(Moves))]
	public async Task BR_EVR_002_transitions(string from, string action, bool allowed)
	{
		var id = _db.Report(Trainee, from);
		var (to, history) = action switch
		{
			"approve" => (EvrReportStatus.Approved, EvrReportActions.Approved),
			"issue" => (EvrReportStatus.Issued, EvrReportActions.Issued),
			"revert" => (EvrReportStatus.DraftReady, EvrReportActions.Reverted),
			_ => (EvrReportStatus.Cancelled, EvrReportActions.Cancelled)
		};
		Task<ApiResponse> Act() => As(Admin, s => action switch
		{
			"approve" => s.ApproveAsync(id, Approve),
			"issue" => s.IssueAsync(id),
			"revert" => s.RevertAsync(id, Because),
			_ => s.CancelAsync(id, Because)
		});

		if (allowed)
		{
			Assert.True((await Act()).IsSuccess);
			Assert.Equal(to, _db.Status(id));
			Assert.Equal(1, Histories(id, history));
		}
		else
		{
			var refused = await Assert.ThrowsAsync<ConflictException>(Act);
			Assert.Equal(EvrStateMachine.RefusalMessage(from, to), refused.Message);
			Assert.Equal(from, _db.Status(id));
			Assert.Equal(0, Histories(id, history));
		}
	}

	[Fact]
	public async Task BR_EVR_002_Issue_WithoutAGeneratedMemo_Is409()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Approved, memoStatus: EvrMemoStatus.Failed);

		var refused = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.IssueAsync(id)));

		Assert.Equal(EvrReportMessages.MemoBeforeIssue, refused.Message);
		Assert.Equal(EvrReportStatus.Approved, _db.Status(id));
	}

	[Fact]
	public async Task BR_EVR_002_Approve_AFlaggedDraft_Is409NeedsReview()
	{
		var flagged = _db.Report(Trainee, EvrReportStatus.DraftReady, needsReview: true);
		var withdrawn = _db.Report(Trainee2, EvrReportStatus.DraftReady, levelEventId: _db.LevelEvent(Trainee2, 1, EvrLevelEventStatus.Withdrawn));

		foreach (var id in new[] { flagged, withdrawn })
		{
			var refused = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.ApproveAsync(id, Approve)));
			Assert.Equal(EvrStateMachine.NeedsReviewMessage, refused.Message);
		}
	}

	[Fact]
	public async Task BR_EVR_002_Approve_SignsAsApprover_ConsumesTheEvent_AndRendersTheMemo()
	{
		var eventId = _db.LevelEvent(Trainee, 1, EvrLevelEventStatus.Pending);
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady, levelEventId: eventId);

		var response = await As(Admin, s => s.ApproveAsync(id, Approve));

		Assert.Equal("EVR EVR-2026-0001 approved.", response.Message);
		Assert.Equal(1, _db.Count("ReportSignatures", $"ReportId = {id} AND Role = 'Approver' AND SignedBy = {Admin} AND SignedAt = '2026-12-03 10:00:00'"));
		Assert.Equal("Consumed", _db.Text($"SELECT Status FROM evr.LevelEvents WHERE LevelEventId = {eventId}"));
		Assert.Equal(id, _db.Scalar($"SELECT ConsumedByReportId FROM evr.LevelEvents WHERE LevelEventId = {eventId}"));
		Assert.Equal(EvrMemoStatus.Generated, _db.Text($"SELECT MemoStatus FROM evr.Reports WHERE ReportId = {id}"));
		Assert.Equal("2026-12-03 10:00:00", _db.Text($"SELECT ApprovedAt FROM evr.Reports WHERE ReportId = {id}"));
		Assert.Equal(EvrMemoDocumentModel.Template, Assert.Single(_db.Db.Pdf.Rendered).Template);
	}

	[Fact]
	public async Task BR_EVR_002_Approve_WhenTheMemoFails_StaysApproved_WithMemoFailed()
	{
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady);
		_db.Db.Pdf.Fail = new InvalidOperationException("renderer down");

		var response = await As(Admin, s => s.ApproveAsync(id, Approve));

		Assert.Contains("memo could not be generated", response.Message);
		Assert.Equal(EvrReportStatus.Approved, _db.Status(id));
		Assert.Equal(EvrMemoStatus.Failed, _db.Text($"SELECT MemoStatus FROM evr.Reports WHERE ReportId = {id}"));
		Assert.Equal(EvrReportMessages.MemoFailed, _db.Text($"SELECT MemoError FROM evr.Reports WHERE ReportId = {id}"));
	}

	[Fact]
	public async Task BR_EVR_002_Issue_SetsTheIssueDate()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Approved);
		_db.Db.Exec($"UPDATE evr.Reports SET IssuedDate = NULL WHERE ReportId = {id}");

		await As(Admin, s => s.IssueAsync(id));

		Assert.Equal("2026-12-03", _db.Text($"SELECT IssuedDate FROM evr.Reports WHERE ReportId = {id}"));
	}

	[Fact]
	public async Task BR_EVR_002_Revert_VoidsTheRequest_RemovesSignatures_WithHistory_AndReopensTheEvent()
	{
		var eventId = _db.LevelEvent(Trainee, 1, EvrLevelEventStatus.Consumed);
		var id = _db.Report(Trainee, EvrReportStatus.Issued, levelEventId: eventId);
		var requestId = _db.Request(id, TlA);
		_db.Sign(id, EvrSignatureRole.Head, TlA, requestId);

		await As(Admin, s => s.RevertAsync(id, Because));

		Assert.Equal(EvrReportStatus.DraftReady, _db.Status(id));
		Assert.Equal(0, _db.Count("ReportSignatures", $"ReportId = {id}"));
		Assert.Equal(2, Histories(id, EvrReportActions.SignatureRemoved));
		Assert.Equal(1, Histories(id, EvrReportActions.SigningVoided));
		Assert.Equal(1, _db.Count("SigningRequests", $"SigningRequestId = {requestId} AND Status = 'Voided' AND VoidedAt = '2026-12-03 10:00:00' AND VoidedBy = {Admin}"));
		Assert.Equal(1, _db.Count("Reports", $"ReportId = {id} AND MemoStatus = 'None' AND ApprovedBy IS NULL AND IssuedDate IS NULL"));
		Assert.Equal("Pending", _db.Text($"SELECT Status FROM evr.LevelEvents WHERE LevelEventId = {eventId}"));
	}

	[Fact]
	public async Task BR_EVR_002_Cancel_ConsumesAPendingEvent_AndStampsTheCancellation()
	{
		var eventId = _db.LevelEvent(Trainee, 1, EvrLevelEventStatus.Pending);
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady, levelEventId: eventId);

		await As(Admin, s => s.CancelAsync(id, Because));

		Assert.Equal(1, _db.Count("Reports", $"ReportId = {id} AND Status = 'Cancelled' AND CancelledBy = {Admin} AND CancelledAt = '2026-12-03 10:00:00' AND CancelReason = 'Raised in error'"));
		Assert.Equal("Consumed", _db.Text($"SELECT Status FROM evr.LevelEvents WHERE LevelEventId = {eventId}"));
	}

	[Fact]
	public async Task BR_EVR_002_Cancel_ASignedEvr_IsAllowed_AndKeepsItsSignatures()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Signed);

		await As(Admin, s => s.CancelAsync(id, Because));

		Assert.Equal(EvrReportStatus.Cancelled, _db.Status(id));
		Assert.Equal(3, _db.Count("ReportSignatures", $"ReportId = {id}"));
	}

	[Fact]
	public async Task BR_EVR_002_RevertAndCancel_NeedAReason_400()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Approved);

		await Assert.ThrowsAsync<ValidationException>(() => As(Admin, s => s.RevertAsync(id, new EvrReasonRequest { Reason = " " })));
		await Assert.ThrowsAsync<ValidationException>(() => As(Admin, s => s.CancelAsync(id, new EvrReasonRequest())));
		Assert.Equal(EvrReportStatus.Approved, _db.Status(id));
	}

	[Fact]
	public async Task BR_EVR_002_Approve_WithoutASignature_Is400()
	{
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady);

		await Assert.ThrowsAsync<ValidationException>(() => As(Admin, s => s.ApproveAsync(id, new ApproveEvrRequest())));
	}

	// ---- BR-EVR-004: the EVR number -------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_004_number_assigned_once()
	{
		// The migrated maximum is respected: EVR-2026-0041 already exists (cancelled, never reused).
		_db.Report(Trainee2, EvrReportStatus.Cancelled, code: "EVR-2026-0041");
		_db.Report(OtherTeamTrainee, EvrReportStatus.Issued, code: "EVR-2025-0900");
		var first = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var second = _db.Report(Trainee2, EvrReportStatus.DraftReady);

		// Approve gives EVR-YYYY-NNNN (the Manila year of the clock), the highest of the year + 1.
		await As(Admin, s => s.ApproveAsync(first, Approve));
		Assert.Equal("EVR-2026-0042", _db.Code(first));

		// Revert and re-approve keep it.
		await As(Admin, s => s.RevertAsync(first, Because));
		Assert.Equal("EVR-2026-0042", _db.Code(first));
		await As(Admin, s => s.ApproveAsync(first, Approve));
		Assert.Equal("EVR-2026-0042", _db.Code(first));

		// The next approval gets NNNN + 1.
		await As(Admin, s => s.ApproveAsync(second, Approve));
		Assert.Equal("EVR-2026-0043", _db.Code(second));

		// A cancelled EVR's number is never reused.
		await As(Admin, s => s.CancelAsync(second, Because));
		var third = _db.Report(Trainee2, EvrReportStatus.DraftReady);
		await As(Admin, s => s.ApproveAsync(third, Approve));
		Assert.Equal("EVR-2026-0044", _db.Code(third));
	}

	[Fact]
	public async Task BR_EVR_004_number_assigned_once_NewYearStartsAtOne()
	{
		_db.Report(Trainee2, EvrReportStatus.Issued, code: "EVR-2026-0077");
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady);
		_db.SetNow(new DateTime(2027, 1, 2, 8, 0, 0));

		await As(Admin, s => s.ApproveAsync(id, Approve));

		Assert.Equal("EVR-2027-0001", _db.Code(id));
	}

	[Fact]
	public async Task BR_EVR_004_number_assigned_once_RaceTakesTheNextNumber()
	{
		var mine = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var theirs = _db.Report(Trainee2, EvrReportStatus.DraftReady);
		// Another approval commits EVR-2026-0001 between this approval's read and its save.
		_db.Db.BeforeNextSave = () =>
		{
			_db.Db.Exec($"UPDATE evr.Reports SET ReferenceCode = 'EVR-2026-0001', Status = 'Approved' WHERE ReportId = {theirs}");
			return Task.CompletedTask;
		};

		await As(Admin, s => s.ApproveAsync(mine, Approve));

		Assert.Equal("EVR-2026-0002", _db.Code(mine));
		Assert.Equal("EVR-2026-0001", _db.Code(theirs));
	}

	[Fact]
	public async Task BR_EVR_004_number_assigned_once_ASecondLostRace_Is409()
	{
		var mine = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var a = _db.Report(Trainee2, EvrReportStatus.DraftReady);
		var b = _db.Report(OtherTeamTrainee, EvrReportStatus.DraftReady);
		_db.Db.BeforeNextSave = () =>
		{
			_db.Db.Exec($"UPDATE evr.Reports SET ReferenceCode = 'EVR-2026-0001' WHERE ReportId = {a}");
			_db.Db.BeforeNextSave = () =>
			{
				_db.Db.Exec($"UPDATE evr.Reports SET ReferenceCode = 'EVR-2026-0002' WHERE ReportId = {b}");
				return Task.CompletedTask;
			};
			return Task.CompletedTask;
		};

		var refused = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.ApproveAsync(mine, Approve)));

		Assert.Equal(EvrReportMessages.NumberRace, refused.Message);
		Assert.Equal(EvrReportStatus.DraftReady, _db.Status(mine));
		Assert.StartsWith("DRAFT-", _db.Code(mine));
	}

	// ---- BR-EVR-008: no delete ------------------------------------------------------------------------------------

	[Fact]
	public void BR_EVR_008_no_delete_InTheEvrServices()
	{
		// The only rows Features/Evr may remove: a signature (revert, void) and an occurrence (detection, ported).
		var root = Path.Combine(EvrSourceScan.RepoRoot(), "src", "CAS.CoreTrack.Application", "Features", "Evr");
		var offenders = Directory.GetFiles(root, "*.cs")
			.SelectMany(file => File.ReadAllLines(file).Select((line, i) => (file, line, i)))
			.Where(x => EvrSourceScan.Removes(x.line))
			.Where(x => !EvrSourceScan.AllowedRemoval(x.line))
			.Select(x => $"{Path.GetFileName(x.file)}:{x.i + 1}: {x.line.Trim()}")
			.ToList();

		Assert.Empty(offenders);
	}

	// ---- Notes, override, mark reviewed, manual EVR ---------------------------------------------------------------

	[Fact]
	public async Task Notes_AreAdded_OnAnyStatus_WithHistory()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Cancelled);

		var note = (await As(Admin, s => s.AddNoteAsync(id, new AddEvrNoteRequest { Note = "  Followed up.  " }))).Data!;

		Assert.Equal(("Followed up.", Admin, ScorecardNow), (note.Note, note.CreatedBy, note.CreatedAt));
		Assert.Equal(1, Histories(id, EvrReportActions.NoteAdded));
	}

	private static readonly DateTime ScorecardNow = Scorecard.ScorecardDb.Now;

	[Fact]
	public async Task Override_DraftReadyOnly_ReasonRequired_AndClearable()
	{
		var draft = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var approved = _db.Report(Trainee2, EvrReportStatus.Approved);

		await Assert.ThrowsAsync<ValidationException>(() => As(Admin, s => s.OverrideAsync(draft, new OverrideEvrRequest { SanctionOverride = "Coaching" })));
		Assert.Equal("Override saved.", (await As(Admin, s => s.OverrideAsync(draft, new OverrideEvrRequest { SanctionOverride = "Coaching", Reason = "First week" }))).Message);
		Assert.Equal("Coaching", _db.Text($"SELECT SanctionOverride FROM evr.Reports WHERE ReportId = {draft}"));
		Assert.Equal("Override cleared.", (await As(Admin, s => s.OverrideAsync(draft, new OverrideEvrRequest()))).Message);
		Assert.Null(_db.Text($"SELECT SanctionOverride FROM evr.Reports WHERE ReportId = {draft}"));

		var refused = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.OverrideAsync(approved, new OverrideEvrRequest { SanctionOverride = "X", Reason = "Y" })));
		Assert.Equal(EvrReportMessages.OverrideDraftOnly, refused.Message);
	}

	[Fact]
	public async Task BR_EVR_003_MarkReviewed_ClearsTheFlag_OnAFlaggedIssuedEvr_Only()
	{
		var flagged = _db.Report(Trainee, EvrReportStatus.Issued, needsReview: true);
		var draft = _db.Report(Trainee2, EvrReportStatus.DraftReady, needsReview: true);

		await As(Admin, s => s.MarkReviewedAsync(flagged, Because));

		Assert.Equal(1, _db.Count("Reports", $"ReportId = {flagged} AND NeedsReview = 0 AND ReviewedAt = '2026-12-03 10:00:00'"));
		await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.MarkReviewedAsync(draft, Because)));
	}

	[Fact]
	public async Task Manual_CreatesADraft_WithCountersFromTheTracker()
	{
		var enrolmentId = _db.Enrolment(Trainee);

		var result = (await As(Admin, s => s.CreateManualAsync(new CreateManualEvrRequest { EnrolmentId = enrolmentId, Level = 2, Justification = "Walked out" }))).Data!;

		Assert.StartsWith("DRAFT-2026-", result.ReferenceCode);
		Assert.Equal(1, _db.Count("Reports", $"ReportId = {result.ReportId} AND IsManual = 1 AND TriggerCounters = 'Manual' AND Level = 2 " +
			"AND SanctionName = 'Written Warning' AND Status = 'Draft Ready' AND LevelEventId IS NULL AND ManualJustification = 'Walked out'"));
		Assert.Equal(1, Histories(result.ReportId, EvrReportActions.ManualCreated));
	}

	[Fact]
	public async Task Manual_OnlyForAnActiveTrainee_InTheirPeriod()
	{
		var excluded = _db.Enrolment(Trainee, status: "Excluded");
		var ended = _db.Enrolment(Trainee2);
		_db.Db.Exec($"UPDATE evr.Enrolments SET PeriodEndDate = '2026-12-01' WHERE EnrolmentId = {ended}");

		var a = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.CreateManualAsync(new CreateManualEvrRequest { EnrolmentId = excluded, Level = 1, Justification = "x" })));
		var b = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.CreateManualAsync(new CreateManualEvrRequest { EnrolmentId = ended, Level = 1, Justification = "x" })));

		Assert.Equal(EvrReportMessages.ManualInactive, a.Message);
		Assert.Equal(EvrReportMessages.ManualPeriodEnded, b.Message);
	}

	[Fact]
	public async Task BR_EVR_001_Manual_ByATeamLead_IsRefused_AndOutOfScopeIs404()
	{
		var mine = _db.Enrolment(Trainee);
		var other = _db.Enrolment(OtherTeamTrainee);
		var request = (int id) => new CreateManualEvrRequest { EnrolmentId = id, Level = 1, Justification = "x" };

		// In scope, but a TL holds no create type (BR-EVR-001: manual EVRs are Admin, OM and BPM only): 409.
		var refused = await Assert.ThrowsAsync<ConflictException>(() => As(TlA, s => s.CreateManualAsync(request(mine))));
		Assert.Equal("Your access does not allow creating a record about this employee.", refused.Message);
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.CreateManualAsync(request(other))));
		Assert.Equal(0, _db.Count("Reports"));
	}

	// ---- BR-EVR-001: the record scope (R7) ------------------------------------------------------------------------

	[Fact]
	public async Task R11_List_HidesCancelledByDefault_AllAndCancelledShowIt()
	{
		var draft = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var issued = _db.Report(Trainee2, EvrReportStatus.Issued);
		var cancelled = _db.Report(OtherTeamTrainee, EvrReportStatus.Cancelled);

		async Task<int[]> Ids(string? status) =>
			(await As(Admin, s => s.ListAsync(new EvrReportFilter { Status = status }))).Data!.Select(r => r.ReportId).Order().ToArray();

		Assert.Equal([draft, issued], await Ids(null));
		Assert.Equal([draft, issued], await Ids(" "));
		Assert.Equal([draft, issued, cancelled], await Ids("All"));
		Assert.Equal([cancelled], await Ids(EvrReportStatus.Cancelled));
	}

	[Fact]
	public async Task BR_EVR_001_List_ScopedByReach_AgentSeesNothing()
	{
		var alpha = _db.Report(Trainee, EvrReportStatus.Issued);
		var bravo = _db.Report(OtherTeamTrainee, EvrReportStatus.Issued);

		async Task<int[]> Ids(int caller, params string[] codes) =>
			(await As(caller, s => s.ListAsync(new EvrReportFilter()), codes)).Data!.Select(r => r.ReportId).Order().ToArray();

		Assert.Equal([alpha, bravo], await Ids(Admin));
		Assert.Equal([alpha, bravo], await Ids(Admin, EvrReportKit.Om));
		Assert.Equal([alpha], await Ids(TlA));
		Assert.Equal([bravo], await Ids(TlB));
		Assert.Empty(await Ids(Trainee));
		Assert.Empty(await Ids(Hr));
	}

	[Fact]
	public async Task BR_EVR_001_Detail_OutOfScope_Is404_ForReadsAndWrites()
	{
		var bravo = _db.Report(OtherTeamTrainee, EvrReportStatus.Approved);
		var own = _db.Report(Trainee, EvrReportStatus.Issued);

		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetAsync(bravo)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetMemoAsync(bravo)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.CancelAsync(bravo, Because)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.AddNoteAsync(bravo, new AddEvrNoteRequest { Note = "x" })));
		// Scope runs before the state machine: an illegal move on a hidden EVR is still 404, never 409.
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.ApproveAsync(bravo, Approve)));
		// An Agent never reaches the OPS detail, not even their own EVR (they use My EVRs).
		await Assert.ThrowsAsync<NotFoundException>(() => As(Trainee, s => s.GetAsync(own)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(Admin, s => s.GetAsync(9999)));
		Assert.Equal(EvrReportStatus.Approved, _db.Status(bravo));
	}

	[Fact]
	public async Task BR_EVR_001_Detail_InScope_CarriesSigningAndHistory()
	{
		var id = _db.Report(Trainee, EvrReportStatus.Issued);
		_db.Request(id, TlA);
		await As(TlA, s => s.AddNoteAsync(id, new AddEvrNoteRequest { Note = "Seen" }));

		var detail = (await As(TlA, s => s.GetAsync(id))).Data!;

		Assert.Equal((EvrSigningStateName.AwaitingHead, "First2 Last2"), (detail.SigningState, detail.HeadName));
		Assert.Equal(["2026-11-20"], detail.OccurrenceDates);
		Assert.Equal("First2 Last2", Assert.Single(detail.Notes).CreatedByName);
		Assert.Contains(detail.History, h => h.Action == EvrReportActions.NoteAdded);
		Assert.Equal(EvrSignatureRole.Approver, Assert.Single(detail.Signatures).Role);
	}

	[Fact]
	public async Task BR_EVR_001_ATeamLeadCannotActOnTheirOwnEvr()
	{
		var tlOwn = _db.Report(TlA, EvrReportStatus.Issued);

		// Visible (their own Issued EVR, R39) but about themselves (BR-ACC-004): 409.
		var refused = await Assert.ThrowsAsync<ConflictException>(() => As(TlA, s => s.AddNoteAsync(tlOwn, new AddEvrNoteRequest { Note = "x" })));
		Assert.Equal("You cannot edit a record about yourself.", refused.Message);
		Assert.Equal(0, _db.Count("ReportNotes"));
	}

	// ---- R39 (SEC L2): the subject's own EVR on the OPS pages --------------------------------------------------------

	[Fact]
	public async Task BR_EVR_001_R39_ALeadsOwnUnissuedEvr_IsHidden_FromTheListDetailMemoAndWrites()
	{
		var draft = _db.Report(TlA, EvrReportStatus.DraftReady);
		var approved = _db.Report(TlA, EvrReportStatus.Approved);
		var issued = _db.Report(TlA, EvrReportStatus.Issued);
		var team = _db.Report(Trainee, EvrReportStatus.DraftReady);

		var listed = (await As(TlA, s => s.ListAsync(new EvrReportFilter { Status = "All" }))).Data!.Select(r => r.ReportId).Order();

		Assert.Equal([issued, team], listed);
		foreach (var hidden in new[] { draft, approved })
		{
			await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetAsync(hidden)));
			await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetMemoAsync(hidden)));
			// A write answers as a missing EVR too: a 409 would confirm the hidden EVR exists (ADR 0006).
			await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.AddNoteAsync(hidden, new AddEvrNoteRequest { Note = "x" })));
		}
		// Admin still sees all of it.
		Assert.Equal(4, (await As(Admin, s => s.ListAsync(new EvrReportFilter { Status = "All" }))).Data!.Count);
	}

	[Fact]
	public async Task BR_EVR_001_R39_ALeadsOwnIssuedEvr_ShowsWithoutNotesOverrideReasonCcOrHistory()
	{
		var issued = _db.Report(TlA, EvrReportStatus.Issued);
		await As(Admin, s => s.AddNoteAsync(issued, new AddEvrNoteRequest { Note = "Internal" }));
		var request = _db.Request(issued, Admin);
		_db.Db.Exec($"UPDATE evr.SigningRequests SET CcEmails = 'hr@corp.test' WHERE SigningRequestId = {request}");
		_db.Db.Exec($"UPDATE evr.Reports SET SanctionOverride = 'Written Warning', OverrideReason = 'Internal reason' WHERE ReportId = {issued}");

		var detail = (await As(TlA, s => s.GetAsync(issued))).Data!;
		var row = (await As(TlA, s => s.ListAsync(new EvrReportFilter()))).Data!.Single(r => r.ReportId == issued);

		Assert.Empty(detail.Notes);
		Assert.Empty(detail.History);
		Assert.Null(detail.OverrideReason);
		Assert.Null(row.OverrideReason);
		Assert.Empty(Assert.Single(detail.SigningRequests).CcEmails);
		// What the memo prints stays: the effective sanction.
		Assert.Equal("Written Warning", detail.EffectiveSanction);
		// Admin reads the same EVR in full.
		var full = (await As(Admin, s => s.GetAsync(issued))).Data!;
		Assert.Equal(("Internal reason", 1), (full.OverrideReason, full.Notes.Count));
		Assert.Equal(["hr@corp.test"], full.SigningRequests.Single().CcEmails);
		Assert.NotEmpty(full.History);
	}

	[Fact]
	public async Task BR_EVR_001_R39_ALeadsOwnUnissuedEvr_IsNotOnTheirTeamList()
	{
		var draft = _db.Report(TlA, EvrReportStatus.DraftReady);
		var issued = _db.Report(TlA, EvrReportStatus.Issued);
		var team = _db.Report(Trainee, EvrReportStatus.Issued);

		var rows = await _db.As<IEvrTeamService, List<EvrTeamReportDto>>(TlA, async s => (await s.ListAsync("All")).Data!);

		Assert.Equal([issued, team], rows.Select(r => r.ReportId).Order());
		await Assert.ThrowsAsync<NotFoundException>(() => _db.As<IEvrTeamService, EvrMemoFile>(TlA, s => s.GetMemoAsync(draft)));
	}

	// ---- Final review Minor 1: the memo-status save after a committed approve or issue -------------------------------

	/// <summary>Lets the next save (the approve) commit, then moves the EVR's rowversion before the one after (the memo status).</summary>
	private void RaceTheMemoStatusSave(int reportId) =>
		_db.Db.BeforeNextSave = () =>
		{
			_db.Db.BeforeNextSave = () =>
			{
				_db.Db.Exec($"UPDATE evr.Reports SET RowVersion = randomblob(8) WHERE ReportId = {reportId}");
				return Task.CompletedTask;
			};
			return Task.CompletedTask;
		};

	[Fact]
	public async Task BR_EVR_002_Approve_WhenTheMemoStatusSaveLosesARace_Is200WithTheWarning()
	{
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady);
		RaceTheMemoStatusSave(id);

		var response = await As(Admin, s => s.ApproveAsync(id, Approve));

		Assert.True(response.IsSuccess);
		Assert.Contains("memo could not be generated", response.Message);
		Assert.Equal(EvrReportStatus.Approved, _db.Status(id));
		Assert.Equal(1, Histories(id, EvrReportActions.Approved));
	}

	[Fact]
	public async Task BR_EVR_002_ApproveMany_WhenTheMemoStatusSaveLosesARace_CountsItApproved_WithTheWarning()
	{
		var id = _db.Report(Trainee, EvrReportStatus.DraftReady);
		RaceTheMemoStatusSave(id);

		var result = (await As(Admin, s => s.ApproveManyAsync(new ApproveManyEvrRequest { Ids = [id], Signature = EvrReportKit.Signature }))).Data!;

		Assert.Equal((1, 0), (result.DoneCount, result.FailedCount));
		Assert.Contains("memo could not be generated", Assert.Single(result.Warnings).Message);
		Assert.Equal(EvrReportStatus.Approved, _db.Status(id));
	}

	[Fact]
	public async Task Memo_RendersOnDemand_ForADraft_ButNotForACancelledEvr()
	{
		var draft = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var cancelled = _db.Report(Trainee2, EvrReportStatus.Cancelled);

		var file = await As(Admin, s => s.GetMemoAsync(draft));

		Assert.Equal(Scorecard.FakePdfRenderer.Bytes, file.Content);
		Assert.EndsWith(".pdf", file.FileName);
		var model = Assert.IsType<EvrMemoDocumentModel>(Assert.Single(_db.Db.Pdf.Rendered).Model);
		Assert.True(model.IsDraft);
		var refused = await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.GetMemoAsync(cancelled)));
		Assert.Equal(EvrReportMessages.CancelledHasNoMemo, refused.Message);
	}

	[Fact]
	public async Task ApproveMany_ReportsEachItem()
	{
		var ok = _db.Report(Trainee, EvrReportStatus.DraftReady);
		var issued = _db.Report(Trainee2, EvrReportStatus.Issued);

		var result = (await As(Admin, s => s.ApproveManyAsync(new ApproveManyEvrRequest { Ids = [ok, issued, 9999], Signature = EvrReportKit.Signature }))).Data!;

		Assert.Equal((1, 2), (result.DoneCount, result.FailedCount));
		Assert.Equal(EvrStateMachine.RefusalMessage(EvrReportStatus.Issued, EvrReportStatus.Approved), result.Failures.Single(f => f.ReportId == issued).Message);
		Assert.Equal(EvrReportStatus.Approved, _db.Status(ok));
		await Assert.ThrowsAsync<ValidationException>(() => As(Admin, s => s.ApproveManyAsync(new ApproveManyEvrRequest { Ids = Enumerable.Range(1, 11).ToList(), Signature = EvrReportKit.Signature })));
	}
}

/// <summary>BR-EVR-008: the source scan of Features/Evr for repository removals.</summary>
internal static class EvrSourceScan
{
	public static string RepoRoot()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CAS.CoreTrack.Web.sln"))) dir = dir.Parent;
		return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
	}

	public static bool Removes(string line) =>
		line.Contains(".Remove(", StringComparison.Ordinal) || line.Contains("RemoveRange(", StringComparison.Ordinal)
		|| line.Contains(".Delete(", StringComparison.Ordinal) || line.Contains("ExecuteDelete", StringComparison.Ordinal);

	/// <summary>A removal of an EvrReportSignature or an EvrOccurrence (a repository or the report's own Signatures list).</summary>
	public static bool AllowedRemoval(string line) =>
		line.Contains("Repository<EvrReportSignature>()", StringComparison.Ordinal)
		|| line.Contains("Repository<EvrOccurrence>()", StringComparison.Ordinal)
		|| line.Contains("report.Signatures.Remove(", StringComparison.Ordinal)
		|| line.TrimStart().StartsWith("//", StringComparison.Ordinal)
		|| line.TrimStart().StartsWith("///", StringComparison.Ordinal);
}
