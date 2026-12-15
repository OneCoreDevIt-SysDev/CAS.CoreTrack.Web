namespace CAS.CoreTrack.Application.Features.Evr;

// Requests and responses of the Trainee Attendance tracking API (Plan 09 Task 2b). Shapes follow the old portal's
// Core/Models/Dtos/EvrAttendance/EvrDtos.cs and EvrCertificationDtos.cs with CoreTrack names (CreatedAt, not
// CreatedDate) and without the CWD fields (ruling R2). Times are Manila (ADR 0009); "*By" ids are HRIS employee ids
// (ADR 0010).

// ---- Tracker and Trainee Detail ----------------------------------------------------------------------------------

/// <summary>
/// The Tracker's filters (old EvrTrackerFilterDto). <see cref="Status"/>: Active (default), Finalising, Completed,
/// Excluded or All (<see cref="EvrTrackerStatus"/>). <see cref="Stage"/>: 1-30, 31-60, 61-90 or 91+ (<see cref="EvrDayStage"/>).
/// <see cref="DepartmentId"/> is the trainee's current HRIS department; <see cref="TeamId"/> is a Team Roster team
/// (Business Unit, ADR 0011), not the HRIS team.
/// </summary>
public sealed record EvrTrackerFilter
{
	public DateOnly? StartFrom { get; init; }
	public DateOnly? StartTo { get; init; }
	public string? Status { get; init; }
	public string? Stage { get; init; }
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }
}

/// <summary>One enrolment as the Tracker shows it (old EvrTraineeListItemDto, TraineeTrackerTable columns).</summary>
public sealed record EvrTraineeRowDto
{
	public int EnrolmentId { get; init; }
	public int EmployeeId { get; init; }
	public string? Eid { get; init; }
	public string EmployeeName { get; init; } = string.Empty;
	public int? DepartmentId { get; init; }
	public string? DepartmentName { get; init; }

	/// <summary>The trainee's current Team Roster team (Business Unit), null when not rostered.</summary>
	public int? TeamId { get; init; }
	public string? TeamName { get; init; }
	public DateOnly DateHired { get; init; }
	public DateOnly WindowStart { get; init; }
	public DateOnly WindowEnd { get; init; }
	public DateOnly? PeriodEndDate { get; init; }
	public string? EndReason { get; init; }

	/// <summary>Day of the window today (0 before it starts, capped at the window's length).</summary>
	public int DayNumber { get; init; }
	public int WindowDays { get; init; }
	public string EnrolmentStatus { get; init; } = string.Empty;

	/// <summary>Active, Finalising (derived, never stored), Completed or Excluded.</summary>
	public string TrackerStatus { get; init; } = string.Empty;
	public string Source { get; init; } = string.Empty;
	public bool HasBeenEvaluated { get; init; }
	public int AbsenceCount { get; init; }
	public int LateCount { get; init; }
	public int LateMinutesTotal { get; init; }
	public int CurrentLevel { get; init; }
	public decimal? ScorePercent { get; init; }
	public decimal? ScorePoints { get; init; }
	public DateOnly? EvaluatedThroughDate { get; init; }
	public int? LatestEventLevel { get; init; }
	public string? LatestEventStatus { get; init; }

	/// <summary>The highest-level EVR that is not Cancelled (BR-EVR-008: lists hide Cancelled).</summary>
	public int? LatestEvrId { get; init; }
	public string? LatestEvrReference { get; init; }
	public int? LatestEvrLevel { get; init; }
	public string? LatestEvrStatus { get; init; }
}

/// <summary>A level tile: how many listed trainees are at <see cref="Level"/> now (0 = no level reached).</summary>
public sealed record EvrLevelTileDto(int Level, int Count);

/// <summary>The Tracker page: the rows and the level tiles counted over the same rows.</summary>
public sealed record EvrTrackerDto(IReadOnlyList<EvrTraineeRowDto> Rows, IReadOnlyList<EvrLevelTileDto> LevelTiles);

/// <summary>The caller's Trainee Attendance capabilities, for button state only (the server checks every call).</summary>
public sealed record EvrCapabilitiesDto
{
	public bool CanView { get; init; }
	public bool CanEnrol { get; init; }
	public bool CanDetect { get; init; }
	public bool CanEdit { get; init; }
	public bool CanApprove { get; init; }
	public bool CanNote { get; init; }
	public bool CanTeam { get; init; }
	public bool CanRoster { get; init; }
	public bool CanSettings { get; init; }
	public bool CanAcknowledge { get; init; }
}

public sealed record EvrRuleLevelDto
{
	public int Level { get; init; }
	public int? MinAbsences { get; init; }
	public int? MinLateCount { get; init; }
	public int? MinLateMinutesExclusive { get; init; }
	public decimal? ScorePercent { get; init; }
	public string SanctionName { get; init; } = string.Empty;
	public string? CertificationEffectText { get; init; }
}

public sealed record EvrLevelEventDto
{
	public int LevelEventId { get; init; }
	public int Level { get; init; }
	public int PreviousLevel { get; init; }
	public string? SkippedLevels { get; init; }
	public string TriggerCounters { get; init; } = string.Empty;
	public int AbsenceCount { get; init; }
	public int LateCount { get; init; }
	public int LateMinutesTotal { get; init; }
	public string Status { get; init; } = string.Empty;
	public DateTime CreatedAt { get; init; }
	public DateTime? AlertSentAt { get; init; }
}

/// <summary>An EVR of the trainee, as the Trainee Detail's Violation reports tab lists it.</summary>
public sealed record EvrTraineeReportDto
{
	public int ReportId { get; init; }
	public string ReferenceCode { get; init; } = string.Empty;
	public int Level { get; init; }

	/// <summary>The override when set, else the rule level's sanction.</summary>
	public string EffectiveSanction { get; init; } = string.Empty;
	public string Status { get; init; } = string.Empty;
	public string MemoStatus { get; init; } = string.Empty;
	public bool NeedsReview { get; init; }
	public bool IsManual { get; init; }
	public string? CancelReason { get; init; }

	/// <summary>Not sent, Awaiting head, Awaiting trainee, Signed (<see cref="EvrSigningState"/>), or null.</summary>
	public string? SigningState { get; init; }
	public DateTime CreatedAt { get; init; }
}

public sealed record EvrTraineeRemarkDto
{
	public int TraineeRemarkId { get; init; }
	public string Remark { get; init; } = string.Empty;
	public int CreatedBy { get; init; }
	public string? CreatedByName { get; init; }
	public DateTime CreatedAt { get; init; }
}

/// <summary>One training extension, read from its <c>Extended</c> history row (old EvrExtensionHistory).</summary>
public sealed record EvrTraineeExtensionDto
{
	public int Days { get; init; }
	public string? Reason { get; init; }
	public DateOnly? PreviousEnd { get; init; }
	public DateOnly? NewEnd { get; init; }
	public int? PerformedBy { get; init; }
	public string? PerformedByName { get; init; }
	public DateTime PerformedAt { get; init; }
}

/// <summary>The Trainee Detail page (old EvrTraineeDetailDto without the CWD fields).</summary>
public sealed record EvrTraineeDetailDto
{
	public EvrTraineeRowDto Trainee { get; init; } = new();

	/// <summary>The day the period will be finalised, when the Tracker status is Finalising.</summary>
	public DateOnly? FinaliseOn { get; init; }
	public int RuleSetId { get; init; }
	public int RuleSetVersion { get; init; }
	public IReadOnlyList<EvrRuleLevelDto> Levels { get; init; } = [];
	public int? NextAbsenceBound { get; init; }
	public int? NextLateCountBound { get; init; }
	public int? NextLateMinutesBound { get; init; }
	public IReadOnlyList<EvrLevelEventDto> Events { get; init; } = [];
	public IReadOnlyList<EvrTraineeReportDto> Reports { get; init; } = [];
	public IReadOnlyList<EvrTraineeRemarkDto> Remarks { get; init; } = [];
	public IReadOnlyList<EvrTraineeExtensionDto> Extensions { get; init; } = [];

	/// <summary>The frozen certification summary, once the enrolment is Completed.</summary>
	public EvrCertificationRowDto? Certification { get; init; }
}

/// <summary>One shift date as the Day by day tab shows it (old EvrTraineeDayDto without IsCwd).</summary>
public sealed record EvrTraineeDayDto
{
	public DateOnly ShiftDate { get; init; }
	public DateOnly? MnlShiftDate { get; init; }
	public DateTime? ScheduledStart { get; init; }
	public DateTime? EffectiveStart { get; init; }
	public DateTime? ActualClockIn { get; init; }
	public int? MinutesLate { get; init; }

	/// <summary>NoShift, Excused, Compliant, NotCounted, Absence, Late or OnTime (<see cref="DayClassification"/>).</summary>
	public string Classification { get; init; } = string.Empty;
	public int? ScheduleTagId { get; init; }
	public string? ScheduleTagName { get; init; }

	/// <summary>On or before the cutoff (today minus the settlement days, at most the period end).</summary>
	public bool IsSettled { get; init; }

	/// <summary>Settled and an Absence or Late day.</summary>
	public bool Counted { get; init; }
}

/// <summary>Add a trainee (manual enrolment). <see cref="StartDate"/> defaults to the date hired. The reason is required.</summary>
public sealed record EnrolEvrTraineeRequest
{
	public int EmployeeId { get; init; }
	public DateOnly? StartDate { get; init; }
	public string? Reason { get; init; }
}

/// <summary>The enrolment that was created or reinstated.</summary>
public sealed record EvrEnrolmentResultDto(int EnrolmentId, bool Reinstated);

/// <summary>Remove from the Tracker (Status Excluded, BR-EVR-008). The reason is required.</summary>
public sealed record ExcludeEvrTraineeRequest
{
	public string? Reason { get; init; }
}

/// <summary>Extend training by 1 to 90 days (<see cref="EvrExtensionRules.MaxDays"/>) with a reason of at most 500 characters.</summary>
public sealed record ExtendEvrTraineeRequest
{
	public int Days { get; init; }
	public string? Reason { get; init; }
}

/// <summary>A trainee remark of at most 2,000 characters.</summary>
public sealed record AddEvrRemarkRequest
{
	public string? Remark { get; init; }
}

// ---- Detection -------------------------------------------------------------------------------------------------

/// <summary>
/// Run detection (ruling R5: on demand, TriggerType Manual). The range end is clamped to the last settled day. The
/// optional department (HRIS) and team (Team Roster) narrow auto-enrolment and the trainees processed.
/// </summary>
public sealed record RunEvrDetectionRequest
{
	public DateOnly RangeStart { get; init; }
	public DateOnly RangeEnd { get; init; }
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }
}

public sealed record EvrDetectionRunDto
{
	public int DetectionRunId { get; init; }
	public string TriggerType { get; init; } = string.Empty;
	public DateOnly RangeStart { get; init; }
	public DateOnly RangeEnd { get; init; }
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }
	public string Status { get; init; } = string.Empty;
	public int? StartedBy { get; init; }
	public DateTime StartedAt { get; init; }
	public DateTime? FinishedAt { get; init; }
	public int TraineesProcessed { get; init; }
	public int TraineesFinalised { get; init; }
	public int EventsCreated { get; init; }
	public int EventsFlagged { get; init; }
	public int EventsWithdrawn { get; init; }
	public int DraftsCreated { get; init; }
	public int DraftsUpdated { get; init; }

	/// <summary>Drafts cancelled by detection as the system actor (ruling R11; the column keeps its old name).</summary>
	public int DraftsRemoved { get; init; }
	public int DraftsSuperseded { get; init; }
	public IReadOnlyList<string> Errors { get; init; } = [];
}

// ---- Rule sets -------------------------------------------------------------------------------------------------

public sealed record EvrRuleSetDto
{
	public int RuleSetId { get; init; }
	public int Version { get; init; }
	public DateOnly EffectiveDate { get; init; }
	public int GraceMinutes { get; init; }
	public int SettlementDays { get; init; }
	public decimal ScoreWeightPercent { get; init; }

	/// <summary>Stored, never read by detection (open question (bp)).</summary>
	public bool DraftOnSameLevelOccurrence { get; init; }
	public bool IsActive { get; init; }
	public DateTime CreatedAt { get; init; }

	/// <summary>The departments (campaigns) mapped to this set in <c>evr.DepartmentRuleSetMap</c>; empty = a global set (BR-EVR-006).</summary>
	public IReadOnlyList<int> DepartmentIds { get; init; } = [];
	public IReadOnlyList<EvrRuleLevelDto> Levels { get; init; } = [];
}

/// <summary>A new rule set version (BR-EVR-006); validated by <see cref="EvrRuleSetValidator"/>.</summary>
public sealed record CreateEvrRuleSetRequest
{
	public DateOnly EffectiveDate { get; init; }
	public int GraceMinutes { get; init; }
	public int SettlementDays { get; init; }
	public decimal ScoreWeightPercent { get; init; } = 40m;
	public bool DraftOnSameLevelOccurrence { get; init; }
	public IReadOnlyList<EvrRuleLevelRequest>? Levels { get; init; }
}

public sealed record EvrRuleLevelRequest
{
	public int Level { get; init; }
	public int? MinAbsences { get; init; }
	public int? MinLateCount { get; init; }
	public int? MinLateMinutesExclusive { get; init; }
	public decimal? ScorePercent { get; init; }
	public string? SanctionName { get; init; }
	public string? CertificationEffectText { get; init; }
}

// ---- Certification -------------------------------------------------------------------------------------------

/// <summary>The Certification Summary filters (old EvrCertificationFilterDto). <see cref="TeamId"/> is a Team Roster team.</summary>
public sealed record EvrCertificationFilter
{
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }
	public DateOnly? PeriodEndFrom { get; init; }
	public DateOnly? PeriodEndTo { get; init; }
	public DateOnly? HiredFrom { get; init; }
	public DateOnly? HiredTo { get; init; }

	/// <summary>Completed, Ended early, In training or Finalising (<see cref="EvrEndType"/>).</summary>
	public string? EndType { get; init; }
	public int? FinalLevel { get; init; }
	public string? Stage { get; init; }
	public string? Search { get; init; }
}

/// <summary>A frozen summary (<see cref="IsFinalised"/>) or a live row for a trainee still in their period.</summary>
public record EvrCertificationRowDto
{
	/// <summary>The summary id; 0 for a live row.</summary>
	public int CertificationSummaryId { get; init; }
	public int EnrolmentId { get; init; }
	public int EmployeeId { get; init; }
	public string? Eid { get; init; }
	public string TraineeName { get; init; } = string.Empty;
	public int? DepartmentId { get; init; }
	public string? DepartmentName { get; init; }
	public int? TeamId { get; init; }
	public string? TeamName { get; init; }
	public string? Position { get; init; }
	public DateOnly? DateHired { get; init; }
	public DateOnly WindowStart { get; init; }
	public DateOnly WindowEnd { get; init; }
	public DateOnly PeriodEnd { get; init; }
	public int DayNumber { get; init; }
	public int WindowDays { get; init; }
	public string EndType { get; init; } = string.Empty;
	public string? EndReason { get; init; }
	public int RuleSetVersion { get; init; }
	public int FinalLevel { get; init; }
	public string? SanctionName { get; init; }
	public decimal? ScorePercent { get; init; }
	public decimal? ScorePoints { get; init; }
	public int AbsenceCount { get; init; }
	public int LateCount { get; init; }
	public int LateMinutesTotal { get; init; }
	public string? TriggerCounters { get; init; }
	public bool IsFinalised { get; init; }
	public bool HasBeenEvaluated { get; init; }
	public DateOnly? EvaluatedThrough { get; init; }
	public DateTime? FinalisedAt { get; init; }
	public int RecomputeCount { get; init; }
	public DateTime? LastRecomputedAt { get; init; }
	public string? LastRecomputeReason { get; init; }
	public int EvrsIssued { get; init; }
	public int EvrsSigned { get; init; }
	public int EvrsOpen { get; init; }
	public int EvrsCancelled { get; init; }
	public int? HighestLevelIssued { get; init; }
}

public sealed record EvrHistoryDto
{
	public string Action { get; init; } = string.Empty;
	public string? Detail { get; init; }
	public int? PerformedBy { get; init; }
	public DateTime PerformedAt { get; init; }
}

/// <summary>One frozen summary with its period-end, finalisation and recompute history.</summary>
public sealed record EvrCertificationDetailDto : EvrCertificationRowDto
{
	public IReadOnlyList<EvrHistoryDto> History { get; init; } = [];
}

/// <summary>Admin recompute of a frozen summary; the reason (at most 500 characters) is required.</summary>
public sealed record RecomputeEvrCertificationRequest
{
	public string? Reason { get; init; }
}
