using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.Extensions.Logging;
using static CAS.CoreTrack.Application.Tests.Evr.EvrDb;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// Detection end to end through <see cref="IEvrDetectionService"/> on the relational harness: auto-enrolment, the
/// planner's decisions applied in the old order (BR-EVR-003, rulings R11 and R20), the R16 timestamps, finalisation,
/// one run at a time, and the Level 4 alert (BR-EVR-005, ruling R4). Rule set v1 unless a test adds another
/// (BR-EVR-006). The clock is 2026-12-03 10:00 Manila; the trainees were hired 2026-11-02; the cutoff is 2026-12-01.
/// </summary>
public sealed class EvrDetectionServiceTests : IDisposable
{
	private readonly EvrDb _db = new();

	public void Dispose() => _db.Dispose();

	private static DateOnly Nov(int day) => new(2026, 11, day);

	// ---- BR-EVR-003 ------------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_003_OneAbsence_AutoEnrolsAndDraftsLevel1()
	{
		_db.Absent(Trainee, Nov(10));

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, run.Status);
		Assert.Equal(EvrTriggerType.Manual, run.TriggerType);
		Assert.Equal(1, run.EventsCreated);
		Assert.Equal(1, run.DraftsCreated);
		var enrolment = _db.EnrolmentOf(Trainee);
		Assert.Equal("Auto", _db.Text($"SELECT Source FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		Assert.Equal("2027-01-30", _db.Text($"SELECT WindowEnd FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Scalar($"SELECT CreatedBy FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		// Counters 1 / 0 / 0, level 1.
		Assert.Equal("1|0|0|1|1", _db.Text($"SELECT AbsenceCount || '|' || LateCount || '|' || LateMinutesTotal || '|' || CurrentLevel || '|' || HighestLevelReached FROM evr.TraineeStatuses WHERE EnrolmentId = {enrolment}"));
		Assert.Equal("2026-12-01", _db.Text($"SELECT EvaluatedThroughDate FROM evr.TraineeStatuses WHERE EnrolmentId = {enrolment}"));
		// The level event: Pending, from 0, nothing skipped, triggered by Absence, CreatedAt set (R16).
		Assert.Equal("1|0||Absence|Pending|2026-12-03 10:00:00", _db.Text(
			$"SELECT Level || '|' || PreviousLevel || '|' || IFNULL(SkippedLevels, '') || '|' || TriggerCounters || '|' || Status || '|' || CreatedAt FROM evr.LevelEvents WHERE EnrolmentId = {enrolment}"));
		// The EVR: Draft Ready, DRAFT-2026-0001, Verbal Warning, 100% / 40 points.
		Assert.Equal("DRAFT-2026-0001|Draft Ready|Verbal Warning|1|0|0", _db.Text(
			$"SELECT ReferenceCode || '|' || Status || '|' || SanctionName || '|' || AbsenceCount || '|' || LateCount || '|' || IsManual FROM evr.Reports WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(100m, decimal.Parse(_db.Text($"SELECT ScorePercent FROM evr.Reports WHERE EnrolmentId = {enrolment}")!, System.Globalization.CultureInfo.InvariantCulture));
		Assert.Equal(40m, decimal.Parse(_db.Text($"SELECT ScorePoints FROM evr.Reports WHERE EnrolmentId = {enrolment}")!, System.Globalization.CultureInfo.InvariantCulture));
		Assert.Equal("OPS Training EVR Policy — Level 1", _db.Text($"SELECT PolicyBasis FROM evr.Reports WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Occurrences", $"EnrolmentId = {enrolment} AND OccurrenceType = 'Absence'"));
		// The run row (R16: StartedAt and FinishedAt from the clock).
		Assert.Equal("Completed|2026-12-03 10:00:00|2026-12-03 10:00:00", _db.Text(
			$"SELECT Status || '|' || StartedAt || '|' || FinishedAt FROM evr.DetectionRuns WHERE DetectionRunId = {run.DetectionRunId}"));
		Assert.Equal(1, _db.Count("Histories", "Action = 'EvrDraftCreated'"));
		Assert.Equal(0, _db.Count("Histories", "PerformedAt IS NULL"));
	}

	// The plan's test: a second occurrence at the same level is logged and refreshes the draft, but no new EVR.
	[Fact]
	public async Task BR_EVR_003_same_level_no_new_evr()
	{
		_db.Late(Trainee, Nov(10), 5);
		var first = await _db.RunAsync();
		Assert.Equal(1, first.DraftsCreated);
		var enrolment = _db.EnrolmentOf(Trainee);

		_db.Late(Trainee, Nov(11), 5);
		var second = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, second.Status);
		Assert.Equal(0, second.EventsCreated);
		Assert.Equal(0, second.DraftsCreated);
		Assert.Equal(1, second.DraftsUpdated);
		Assert.Equal(1, _db.Count("Reports", $"EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("LevelEvents", $"EnrolmentId = {enrolment}"));
		Assert.Equal(2, _db.Count("Occurrences", $"EnrolmentId = {enrolment} AND OccurrenceType = 'Late'"));
		Assert.Equal("1|2|10|LateCount, LateMinutes", _db.Text(
			$"SELECT Level || '|' || LateCount || '|' || LateMinutesTotal || '|' || TriggerCounters FROM evr.Reports WHERE EnrolmentId = {enrolment}"));
		// The event's snapshot follows the counts, and its UpdatedAt moves (EvrReviewRules.ShouldReflag reads it).
		Assert.Equal("2|10|2026-12-03 10:00:00", _db.Text(
			$"SELECT LateCount || '|' || LateMinutesTotal || '|' || UpdatedAt FROM evr.LevelEvents WHERE EnrolmentId = {enrolment}"));
	}

	[Fact]
	public async Task BR_EVR_003_RerunOnUnchangedData_ChangesNothing()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		var histories = _db.Count("Histories");

		var again = await _db.RunAsync();

		Assert.Equal((0, 0, 0, 0, 0), (again.EventsCreated, again.DraftsCreated, again.DraftsUpdated, again.DraftsRemoved, again.EventsWithdrawn));
		Assert.Equal(histories, _db.Count("Histories"));
	}

	// R11: the superseded draft is cancelled by the system actor, never deleted; its number is never reused.
	[Fact]
	public async Task BR_EVR_003_LevelRise_SupersedesAndCancelsTheLowerDraft()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		var enrolment = _db.EnrolmentOf(Trainee);
		_db.Absent(Trainee, Nov(12));

		var run = await _db.RunAsync();

		Assert.Equal((1, 1, 1, 1), (run.EventsCreated, run.DraftsCreated, run.DraftsRemoved, run.DraftsSuperseded));
		Assert.Equal(2, _db.Count("Reports", $"EnrolmentId = {enrolment}"));
		Assert.Equal("Cancelled|Superseded by Level 2||2026-12-03 10:00:00", _db.Text(
			"SELECT Status || '|' || CancelReason || '|' || IFNULL(CancelledBy, '') || '|' || CancelledAt FROM evr.Reports WHERE ReferenceCode = 'DRAFT-2026-0001'"));
		Assert.Equal("Draft Ready|2|1|1", _db.Text(
			"SELECT Status || '|' || Level || '|' || PreviousLevel || '|' || SupersededLevels FROM evr.Reports WHERE ReferenceCode = 'DRAFT-2026-0002'"));
		Assert.Equal("Withdrawn", _db.Text($"SELECT Status FROM evr.LevelEvents WHERE EnrolmentId = {enrolment} AND Level = 1"));
		Assert.Equal(1, _db.Count("Histories", "Action = 'DraftCancelled' AND PerformedBy IS NULL"));
		Assert.Equal(1, _db.Count("Histories", "Action = 'LevelEventSuperseded'"));
	}

	[Fact]
	public async Task BR_EVR_003_LevelSkip_OneEventAtLevel3()
	{
		foreach (var day in new[] { 10, 11, 12 }) _db.Absent(Trainee, Nov(day));

		await _db.RunAsync();

		var enrolment = _db.EnrolmentOf(Trainee);
		Assert.Equal("3|0|1,2", _db.Text($"SELECT Level || '|' || PreviousLevel || '|' || SkippedLevels FROM evr.LevelEvents WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Reports", $"EnrolmentId = {enrolment}"));
		Assert.Equal("Final Written Warning", _db.Text($"SELECT SanctionName FROM evr.Reports WHERE EnrolmentId = {enrolment}"));
	}

	// R11 / R20: a correction withdraws the higher event, cancels its draft and removes the occurrence that stopped counting.
	[Fact]
	public async Task BR_EVR_003_Correction_WithdrawsCancelsAndRemovesTheOccurrence()
	{
		_db.Absent(Trainee, Nov(10));
		var excused = _db.Absent(Trainee, Nov(12));
		await _db.RunAsync();
		var enrolment = _db.EnrolmentOf(Trainee);
		Assert.Equal(2, _db.Count("Occurrences", $"EnrolmentId = {enrolment}"));

		_db.Excuse(excused);
		var run = await _db.RunAsync();

		Assert.Equal(1, run.EventsWithdrawn);
		Assert.Equal(1, run.DraftsRemoved);
		Assert.Equal("Withdrawn", _db.Text($"SELECT Status FROM evr.LevelEvents WHERE EnrolmentId = {enrolment} AND Level = 2"));
		Assert.Equal("Cancelled|Withdrawn by detection", _db.Text(
			$"SELECT Status || '|' || CancelReason FROM evr.Reports WHERE EnrolmentId = {enrolment} AND Level = 2"));
		// A new Level 1 event and draft (Level 1 was skipped on the way up, so it is reached now).
		Assert.Equal(1, _db.Count("LevelEvents", $"EnrolmentId = {enrolment} AND Level = 1 AND Status = 'Pending'"));
		Assert.Equal(1, _db.Count("Reports", $"EnrolmentId = {enrolment} AND Level = 1 AND Status = 'Draft Ready'"));
		// R20: the excused day's occurrence row is gone, with a history row.
		Assert.Equal(1, _db.Count("Occurrences", $"EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Histories", "Action = 'OccurrenceRemoved' AND Detail LIKE '%2026-11-12%'"));
		// Nothing about an EVR was deleted (BR-EVR-008).
		Assert.Equal(2, _db.Count("Reports", $"EnrolmentId = {enrolment}"));
	}

	[Fact]
	public async Task BR_EVR_003_ApprovedLowerEvr_IsNotTouchedByARise()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		var enrolment = _db.EnrolmentOf(Trainee);
		// Approve it as 2c will: the event Consumed, the EVR Approved with its number.
		_db.Db.Exec($"UPDATE evr.Reports SET Status = 'Approved', ReferenceCode = 'EVR-2026-0001' WHERE EnrolmentId = {enrolment}");
		_db.Db.Exec($"UPDATE evr.LevelEvents SET Status = 'Consumed' WHERE EnrolmentId = {enrolment}");
		_db.Absent(Trainee, Nov(12));

		var run = await _db.RunAsync();

		Assert.Equal((1, 1, 0), (run.EventsCreated, run.DraftsCreated, run.DraftsRemoved));
		Assert.Equal("Approved", _db.Text("SELECT Status FROM evr.Reports WHERE ReferenceCode = 'EVR-2026-0001'"));
		Assert.Equal("2|1|", _db.Text($"SELECT Level || '|' || PreviousLevel || '|' || IFNULL(SupersededLevels, '') FROM evr.Reports WHERE EnrolmentId = {enrolment} AND Status = 'Draft Ready'"));
	}

	// A draft code is the highest over every row, Cancelled included (R11, BR-EVR-004).
	[Fact]
	public async Task BR_EVR_004_DraftSequence_CountsCancelledDrafts()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		_db.Absent(Trainee, Nov(12));
		await _db.RunAsync(); // DRAFT-2026-0001 cancelled, DRAFT-2026-0002 created
		_db.Absent(Trainee2, Nov(10));

		await _db.RunAsync();

		Assert.Equal("DRAFT-2026-0003", _db.Text($"SELECT ReferenceCode FROM evr.Reports WHERE EmployeeId = {Trainee2}"));
	}

	[Fact]
	public async Task BR_EVR_003_EarlyEnd_InactiveTrainee_GetsPeriodEnd()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		_db.Employee(Trainee, active: false);

		await _db.RunAsync();

		var enrolment = _db.EnrolmentOf(Trainee);
		Assert.Equal("2026-12-02|Inactive in HRIS", _db.Text($"SELECT PeriodEndDate || '|' || EndReason FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Histories", "Action = 'PeriodEndedEarly'"));
	}

	[Fact]
	public async Task BR_EVR_003_Finalise_FreezesTheCertificationSummary()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		var enrolment = _db.EnrolmentOf(Trainee);
		// Two days after the window end (2027-01-30) plus the settlement days: finalised.
		_db.SetNow(new DateTime(2027, 2, 1, 8, 0, 0));

		var run = await _db.RunAsync(from: Hired, to: new DateOnly(2027, 2, 1));

		// The other two trainees (auto-enrolled with no occurrence) are finalised too.
		Assert.Equal(3, run.TraineesFinalised);
		Assert.Equal("Completed", _db.Text($"SELECT Status FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		Assert.Equal("Completed|1|Verbal Warning|1|2027-01-30|2027-02-01 08:00:00|0", _db.Text(
			"SELECT EndType || '|' || FinalLevel || '|' || SanctionName || '|' || AbsenceCount || '|' || PeriodEnd || '|' || FinalisedAt || '|' || RecomputeCount " +
			$"FROM evr.CertificationSummaries WHERE EnrolmentId = {enrolment}"));
		Assert.Equal("RosterAlpha", _db.Text($"SELECT TeamName FROM evr.CertificationSummaries WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Histories", $"Action = 'Finalised' AND EntityId = {enrolment}"));
	}

	[Fact]
	public async Task BR_EVR_008_ExcludedEnrolment_IsNeverAutoEnrolledAgain()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		_db.Db.Exec($"UPDATE evr.Enrolments SET Status = 'Excluded' WHERE EmployeeId = {Trainee}");

		var run = await _db.RunAsync();

		Assert.Equal(1, _db.Count("Enrolments", $"EmployeeId = {Trainee}"));
		Assert.Equal(2, run.TraineesProcessed); // Trainee2 and OtherTeamTrainee only
	}

	// ---- One run at a time (old EvrDetectionService.cs:47-70) ---------------------------------------------------

	[Fact]
	public async Task Detection_ARunStillRunning_Answers409()
	{
		_db.Db.Exec("INSERT INTO evr.DetectionRuns (TriggerType, RangeStart, RangeEnd, Status, StartedBy, StartedAt) " +
			"VALUES ('Manual', '2026-11-01', '2026-12-01', 'Running', 1, '2026-12-03 09:30:00')");

		var refused = await Assert.ThrowsAsync<ConflictException>(() => _db.RunAsync());

		Assert.Equal("A detection run is already in progress. Try again in a few minutes.", refused.Message);
		Assert.Equal(1, _db.Count("DetectionRuns"));
	}

	[Fact]
	public async Task Detection_ARunRunningForTwoHours_IsMarkedFailedAndTheNewRunGoesAhead()
	{
		_db.Db.Exec("INSERT INTO evr.DetectionRuns (TriggerType, RangeStart, RangeEnd, Status, StartedBy, StartedAt) " +
			"VALUES ('Manual', '2026-11-01', '2026-12-01', 'Running', 1, '2026-12-03 07:59:00')");

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, run.Status);
		Assert.Equal("Failed|2026-12-03 10:00:00", _db.Text("SELECT Status || '|' || FinishedAt FROM evr.DetectionRuns WHERE DetectionRunId = 1"));
	}

	[Fact]
	public async Task Detection_TheEndIsClampedToTheLastSettledDay()
	{
		var run = await _db.RunAsync(from: Hired, to: new DateOnly(2026, 12, 3));

		Assert.Equal(new DateOnly(2026, 12, 1), run.RangeEnd);
	}

	[Fact]
	public async Task Detection_NeedsAnAllReachCaller()
	{
		// evr.detect is Admin, OM and BPM only; a mis-granted Team Lead is refused before anything is written.
		await Assert.ThrowsAsync<ForbiddenException>(() => _db.RunAsync(caller: TlA));
		Assert.Equal(0, _db.Count("DetectionRuns"));
	}

	[Fact]
	public async Task Detection_RunsAreListedNewestFirst_AndOneRunIsRead()
	{
		var first = await _db.RunAsync();
		var second = await _db.RunAsync();

		var runs = await _db.As<IEvrDetectionService, List<EvrDetectionRunDto>>(Admin, async s => (await s.GetRunsAsync()).Data!);
		Assert.Equal([second.DetectionRunId, first.DetectionRunId], runs.Select(r => r.DetectionRunId));
		var one = await _db.As<IEvrDetectionService, EvrDetectionRunDto>(Admin, async s => (await s.GetRunAsync(first.DetectionRunId)).Data!);
		Assert.Equal(first.DetectionRunId, one.DetectionRunId);
		await Assert.ThrowsAsync<NotFoundException>(() =>
			_db.As<IEvrDetectionService, EvrDetectionRunDto>(Admin, async s => (await s.GetRunAsync(999)).Data!));
	}

	// ---- BR-EVR-006 --------------------------------------------------------------------------------------------

	// The plan's test, end to end: a campaign's mapped set binds its trainees; other campaigns use the global set.
	[Fact]
	public async Task BR_EVR_006_campaign_rule_set()
	{
		// Version 2 for department 19 only: Level 1 needs 2 absences.
		_db.RuleSet(2, version: 2, effective: new DateOnly(2026, 7, 1), settlementDays: 2,
			(1, 2, 1, 0, "100.00", "Coaching"),
			(2, 3, 4, 60, "90.00", "Written Warning"),
			(3, 4, 7, 120, "80.00", "Final Written Warning"),
			(4, 6, 10, 180, null, "End of Probationary Employment / Non-Certification"));
		_db.MapRuleSet(19, 2);
		_db.Absent(Trainee, Nov(10));          // department 19
		_db.Absent(OtherTeamTrainee, Nov(10)); // department 7

		await _db.RunAsync();

		Assert.Equal(2, _db.Scalar($"SELECT RuleSetId FROM evr.Enrolments WHERE EmployeeId = {Trainee}"));
		Assert.Equal(1, _db.Scalar($"SELECT RuleSetId FROM evr.Enrolments WHERE EmployeeId = {OtherTeamTrainee}"));
		// One absence is below version 2's Level 1, so the campaign trainee has no EVR; the other is at Level 1.
		Assert.Equal(0, _db.Count("Reports", $"EmployeeId = {Trainee}"));
		Assert.Equal("Verbal Warning", _db.Text($"SELECT SanctionName FROM evr.Reports WHERE EmployeeId = {OtherTeamTrainee}"));

		// A second absence reaches version 2's Level 1, with its sanction.
		_db.Absent(Trainee, Nov(11));
		await _db.RunAsync();
		Assert.Equal("1|Coaching", _db.Text($"SELECT Level || '|' || SanctionName FROM evr.Reports WHERE EmployeeId = {Trainee}"));
	}

	[Fact]
	public async Task BR_EVR_006_NoEffectiveRuleSet_ForAHireDate_IsARunError()
	{
		_db.Db.Exec("UPDATE evr.RuleSets SET EffectiveDate = '2026-11-20'");

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.CompletedWithErrors, run.Status);
		Assert.Contains(run.Errors, e => e.Contains("No rule set is effective on 2026-11-02.", StringComparison.Ordinal));
		Assert.Equal(0, _db.Count("Enrolments"));
	}

	// ---- BR-EVR-005 (ruling R4) -------------------------------------------------------------------------------

	private void FiveAbsences(int employeeId)
	{
		foreach (var day in new[] { 10, 11, 12, 13, 14 }) _db.Absent(employeeId, Nov(day));
	}

	// The plan's test: one e-mail to the configured recipients, AlertSentAt stamped, never sent twice.
	[Fact]
	public async Task BR_EVR_005_level4_alert_sent()
	{
		_db.Settings.Values["EvrLevel4AlertRecipients"] = "hr1@x.com; hr2@x.com, bad";
		FiveAbsences(Trainee);

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, run.Status);
		var mail = Assert.Single(_db.Db.Email.Sent);
		Assert.Equal(["hr1@x.com", "hr2@x.com"], mail.To);
		Assert.Equal("Trainee reached Level 4 — First10 Last10 (E10)", mail.Subject);
		Assert.DoesNotContain("[OpsPortal]", mail.Subject, StringComparison.Ordinal);
		Assert.Contains("/trainee-attendance/trainee/" + _db.EnrolmentOf(Trainee), mail.HtmlBody, StringComparison.Ordinal);
		Assert.Equal("2026-12-03 10:00:00", _db.Text("SELECT AlertSentAt FROM evr.LevelEvents WHERE Level = 4"));

		await _db.RunAsync();
		Assert.Single(_db.Db.Email.Sent);
	}

	[Fact]
	public async Task BR_EVR_005_NoRecipients_NothingSent_RetriedOnTheNextRun()
	{
		FiveAbsences(Trainee);

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, run.Status);
		Assert.Empty(_db.Db.Email.Sent);
		Assert.Null(_db.Text("SELECT AlertSentAt FROM evr.LevelEvents WHERE Level = 4"));
		Assert.Contains(_db.Db.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("EvrLevel4AlertRecipients", StringComparison.Ordinal));

		_db.Settings.Values["EvrLevel4AlertRecipients"] = "hr1@x.com";
		await _db.RunAsync();
		Assert.Single(_db.Db.Email.Sent);
		Assert.NotNull(_db.Text("SELECT AlertSentAt FROM evr.LevelEvents WHERE Level = 4"));
	}

	[Fact]
	public async Task BR_EVR_005_OnlyInvalidAddresses_NothingSent()
	{
		_db.Settings.Values["EvrLevel4AlertRecipients"] = "bad; also-bad";
		FiveAbsences(Trainee);

		await _db.RunAsync();

		Assert.Empty(_db.Db.Email.Sent);
		Assert.Null(_db.Text("SELECT AlertSentAt FROM evr.LevelEvents WHERE Level = 4"));
	}

	[Fact]
	public async Task BR_EVR_005_SenderThrows_RunStillCompleted_AlertSentAtNull()
	{
		_db.Settings.Values["EvrLevel4AlertRecipients"] = "hr1@x.com";
		_db.Db.Email.Fail = new InvalidOperationException("SMTP down");
		FiveAbsences(Trainee);

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, run.Status);
		Assert.Equal("Completed", _db.Text($"SELECT Status FROM evr.DetectionRuns WHERE DetectionRunId = {run.DetectionRunId}"));
		Assert.Null(_db.Text("SELECT AlertSentAt FROM evr.LevelEvents WHERE Level = 4"));
		// R41 (SEC L4): the failure is logged with the exception type only - no exception object, no message text
		// (an SMTP error can echo recipient addresses).
		var logged = Assert.Single(_db.Db.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Level 4 alert", StringComparison.Ordinal));
		Assert.Null(logged.Exception);
		Assert.Contains(nameof(InvalidOperationException), logged.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("SMTP down", logged.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(7, true)]
	[InlineData(8, false)]
	public async Task BR_EVR_005_OnlyEventsOfTheLastSevenDays_AreMailed(int daysOld, bool mailed)
	{
		FiveAbsences(Trainee);
		await _db.RunAsync(); // no recipients yet
		_db.Db.Exec($"UPDATE evr.LevelEvents SET CreatedAt = '{_db.Now.AddDays(-daysOld):yyyy-MM-dd HH:mm:ss}' WHERE Level = 4");
		_db.Settings.Values["EvrLevel4AlertRecipients"] = "hr1@x.com";

		await _db.RunAsync();

		Assert.Equal(mailed ? 1 : 0, _db.Db.Email.Sent.Count);
	}

	[Fact]
	public async Task BR_EVR_005_ExcludedEnrolmentOrWithdrawnEvent_NothingSent()
	{
		FiveAbsences(Trainee);
		FiveAbsences(Trainee2);
		await _db.RunAsync();
		_db.Db.Exec($"UPDATE evr.Enrolments SET Status = 'Excluded' WHERE EmployeeId = {Trainee}");
		// A Completed enrolment is not re-detected, so its Withdrawn event stays as set here (only the status blocks it).
		_db.Db.Exec($"UPDATE evr.Enrolments SET Status = 'Completed' WHERE EmployeeId = {Trainee2}");
		_db.Db.Exec($"UPDATE evr.LevelEvents SET Status = 'Withdrawn' WHERE EnrolmentId = {_db.EnrolmentOf(Trainee2)}");
		_db.Settings.Values["EvrLevel4AlertRecipients"] = "hr1@x.com";

		await _db.RunAsync();

		Assert.Empty(_db.Db.Email.Sent);
	}

	// ---- Task 2b fix round 1 ------------------------------------------------------------------------------------

	// BR-EVR-008 (old EvrDetectionService.cs:205): a trainee removed while the run is under way is skipped, even
	// though the run listed them before the removal.
	[Fact]
	public async Task BR_EVR_008_ExcludedDuringARun_IsSkipped()
	{
		await _db.RunAsync(); // enrols the three trainees
		var last = (int)_db.Scalar("SELECT MAX(EnrolmentId) FROM evr.Enrolments");
		var employee = (int)_db.Scalar($"SELECT EmployeeId FROM evr.Enrolments WHERE EnrolmentId = {last}");
		_db.Absent(employee, Nov(10));
		// The run's first save inserts the run row; the second is the first trainee's. The last-listed trainee is
		// removed then: after the run took its list, before that trainee is processed.
		_db.Db.BeforeNextSave = () =>
		{
			_db.Db.BeforeNextSave = () =>
			{
				_db.Db.Exec($"UPDATE evr.Enrolments SET Status = 'Excluded' WHERE EnrolmentId = {last}");
				return Task.CompletedTask;
			};
			return Task.CompletedTask;
		};

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.Completed, run.Status);
		Assert.Equal(2, run.TraineesProcessed);
		Assert.Equal(0, run.EventsCreated);
		Assert.Equal(0, _db.Count("Occurrences", $"EnrolmentId = {last}"));
		Assert.Equal(0, _db.Count("LevelEvents", $"EnrolmentId = {last}"));
		Assert.Equal(0, _db.Count("Reports", $"EnrolmentId = {last}"));
		Assert.Equal("Excluded", _db.Text($"SELECT Status FROM evr.Enrolments WHERE EnrolmentId = {last}"));
	}

	// BR-EVR-003: one save per trainee. A refused save loses only that trainee's changes (IUnitOfWork.DiscardChanges),
	// and the next trainee's save does not send them again.
	[Fact]
	public async Task BR_EVR_003_OneTraineesRefusedSave_LeavesTheOthersSaved()
	{
		await _db.RunAsync(); // enrols the three trainees
		var first = (int)_db.Scalar("SELECT MIN(EnrolmentId) FROM evr.Enrolments");
		var failing = (int)_db.Scalar($"SELECT EmployeeId FROM evr.Enrolments WHERE EnrolmentId = {first}");
		var other = new[] { Trainee, Trainee2, OtherTeamTrainee }.First(e => e != failing);
		_db.Absent(failing, Nov(10));
		_db.Absent(other, Nov(10));
		_db.Db.Exec($"CREATE TRIGGER evr.RefuseOccurrence BEFORE INSERT ON Occurrences WHEN NEW.EnrolmentId = {first} " +
			"BEGIN SELECT RAISE(ABORT, 'refused by the test'); END;");

		var run = await _db.RunAsync();

		Assert.Equal(EvrDetectionRunStatus.CompletedWithErrors, run.Status);
		Assert.Contains(run.Errors, e => e.StartsWith($"Enrolment {first}: ", StringComparison.Ordinal));
		// R41 (SEC L5): the stored text is generic; the exception's own message goes to the log only.
		Assert.Equal(EvrDetectionService.TraineeFailedMessage(first), run.Errors.Single(e => e.StartsWith($"Enrolment {first}: ", StringComparison.Ordinal)));
		Assert.DoesNotContain(run.Errors, e => e.Contains("refused by the test", StringComparison.Ordinal));
		Assert.DoesNotContain("refused by the test", _db.Text($"SELECT ErrorsJson FROM evr.DetectionRuns WHERE DetectionRunId = {run.DetectionRunId}"), StringComparison.Ordinal);
		Assert.Contains(_db.Db.Logs.Entries, e => e.Level == LogLevel.Error && e.Exception is not null && e.Message.Contains($"enrolment {first}", StringComparison.Ordinal));
		Assert.Equal(2, run.TraineesProcessed);
		// Nothing of the refused trainee was saved: no occurrence, event, EVR or counter change.
		Assert.Equal(0, _db.Count("Occurrences", $"EnrolmentId = {first}"));
		Assert.Equal(0, _db.Count("LevelEvents", $"EnrolmentId = {first}"));
		Assert.Equal(0, _db.Count("Reports", $"EnrolmentId = {first}"));
		Assert.Equal(0, _db.Scalar($"SELECT AbsenceCount FROM evr.TraineeStatuses WHERE EnrolmentId = {first}"));
		// The next trainee saved in full.
		var saved = _db.EnrolmentOf(other);
		Assert.Equal(1, _db.Count("Occurrences", $"EnrolmentId = {saved}"));
		Assert.Equal(1, _db.Count("LevelEvents", $"EnrolmentId = {saved}"));
		Assert.Equal(1, _db.Count("Reports", $"EnrolmentId = {saved}"));
	}
}
