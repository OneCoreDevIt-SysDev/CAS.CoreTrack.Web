namespace CAS.CoreTrack.Application.Features.Evr;

// Requests and responses of the EVR report lifecycle, signing, Team Violation Reports and My EVRs (Plan 09 Task 2c).
// Shapes follow the old portal's Core/Models/Dtos/EvrAttendance/EvrReportDtos.cs, EvrSigningDtos.cs and EvrTeamDtos.cs
// with CoreTrack names (ReportId, CreatedAt, SignedAt) and without the CWD fields (ruling R2). Times are Manila
// (ADR 0009); "*By" ids are HRIS employee ids (ADR 0010).

// ---- Violation Reports ---------------------------------------------------------------------------------------------

/// <summary>
/// The Violation Reports filters (old EvrReportFilterDto). <see cref="Status"/> empty = every status but Cancelled
/// (BR-EVR-008: lists hide Cancelled); "Cancelled" shows them. <see cref="DepartmentId"/> is the trainee's current HRIS
/// department; <see cref="TeamId"/> a Team Roster team (ADR 0011). <see cref="From"/> / <see cref="To"/> bound the
/// creation date (inclusive). <see cref="SigningState"/> is one of <see cref="EvrSigningStateName"/>.
/// </summary>
public sealed record EvrReportFilter
{
	public string? Status { get; init; }
	public int? Level { get; init; }
	public int? DepartmentId { get; init; }
	public int? TeamId { get; init; }
	public DateOnly? From { get; init; }
	public DateOnly? To { get; init; }
	public bool? NeedsReview { get; init; }
	public string? SigningState { get; init; }
}

/// <summary>One EVR as the Violation Reports list shows it (old EvrReportListItemDto).</summary>
public record EvrReportRowDto
{
	public int ReportId { get; init; }
	public string ReferenceCode { get; init; } = string.Empty;
	public int EnrolmentId { get; init; }
	public int EmployeeId { get; init; }
	public string? Eid { get; init; }
	public string EmployeeName { get; init; } = string.Empty;

	/// <summary>The department and team frozen on the EVR at creation (the team is the Team Roster team, R13).</summary>
	public string? DepartmentName { get; init; }
	public string? TeamName { get; init; }
	public int Level { get; init; }
	public string SanctionName { get; init; } = string.Empty;
	public string? SanctionOverride { get; init; }

	/// <summary>The override when set, else the rule level's sanction.</summary>
	public string EffectiveSanction { get; init; } = string.Empty;
	public string PolicyBasis { get; init; } = string.Empty;
	public string? PolicyBasisOverride { get; init; }
	public string? OverrideReason { get; init; }

	/// <summary>"Absence, LateCount" as stored, or "Manual".</summary>
	public string TriggerCounters { get; init; } = string.Empty;

	/// <summary>The occurrence dates, "yyyy-MM-dd", ascending.</summary>
	public IReadOnlyList<string> OccurrenceDates { get; init; } = [];
	public string Status { get; init; } = string.Empty;
	public bool NeedsReview { get; init; }
	public bool IsManual { get; init; }

	/// <summary>None, Generated or Failed (<c>EvrMemoStatus</c>). Issue needs Generated.</summary>
	public string MemoStatus { get; init; } = string.Empty;
	public DateTime CreatedAt { get; init; }
	public DateOnly? IssuedDate { get; init; }

	/// <summary>Not sent, Awaiting head, Awaiting trainee or Signed; null when signing does not apply (BR-EVR-004).</summary>
	public string? SigningState { get; init; }

	/// <summary>The head named on the Active signing request, if any.</summary>
	public string? HeadName { get; init; }
}

public sealed record EvrReportSignatureDto
{
	/// <summary>Approver, Head or Trainee.</summary>
	public string Role { get; init; } = string.Empty;
	public string SignerName { get; init; } = string.Empty;
	public DateTime SignedAt { get; init; }
}

public sealed record EvrReportNoteDto
{
	public int ReportNoteId { get; init; }
	public string Note { get; init; } = string.Empty;
	public int CreatedBy { get; init; }
	public string? CreatedByName { get; init; }
	public DateTime CreatedAt { get; init; }
}

public sealed record EvrSigningRequestDto
{
	public int SigningRequestId { get; init; }
	public int HeadEmployeeId { get; init; }
	public string HeadName { get; init; } = string.Empty;
	public string HeadEmail { get; init; } = string.Empty;
	public IReadOnlyList<string> CcEmails { get; init; } = [];

	/// <summary>Active, Completed or Voided.</summary>
	public string Status { get; init; } = string.Empty;
	public int SentBy { get; init; }
	public string? SentByName { get; init; }
	public DateTime SentAt { get; init; }
	public DateTime LastSentAt { get; init; }
	public DateTime? CompletedAt { get; init; }
	public int? VoidedBy { get; init; }
	public string? VoidedByName { get; init; }
	public DateTime? VoidedAt { get; init; }
	public string? VoidReason { get; init; }
}

/// <summary>The EVR detail (old EvrReportDetailDto): the row plus counters, signatures, requests, notes and history.</summary>
public sealed record EvrReportDetailDto : EvrReportRowDto
{
	public EvrReportDetailDto() { }

	/// <summary>The detail of a row (the row's values copied).</summary>
	public EvrReportDetailDto(EvrReportRowDto row) : base(row) { }

	public string? EmployeePosition { get; init; }
	public int PreviousLevel { get; init; }
	public string? SkippedLevels { get; init; }
	public string? SupersededLevels { get; init; }
	public int AbsenceCount { get; init; }
	public int LateCount { get; init; }
	public int LateMinutesTotal { get; init; }
	public decimal? ScorePercent { get; init; }
	public decimal? ScorePoints { get; init; }
	public string? ManualJustification { get; init; }
	public string? MemoError { get; init; }
	public int? ApprovedBy { get; init; }
	public DateTime? ApprovedAt { get; init; }
	public int? CancelledBy { get; init; }
	public DateTime? CancelledAt { get; init; }
	public string? CancelReason { get; init; }
	public DateTime? ReviewedAt { get; init; }

	/// <summary>The trainee's optional explanation, given when they signed.</summary>
	public string? TraineeExplanation { get; init; }
	public IReadOnlyList<EvrReportSignatureDto> Signatures { get; init; } = [];
	public IReadOnlyList<EvrSigningRequestDto> SigningRequests { get; init; } = [];
	public IReadOnlyList<EvrReportNoteDto> Notes { get; init; } = [];

	/// <summary>Every <c>evr.Histories</c> row of the EVR, newest first.</summary>
	public IReadOnlyList<EvrHistoryDto> History { get; init; } = [];
}

/// <summary>Raise a manual EVR (old CreateManualEvrDto): a level 1 to 4, a justification, an optional sanction override.</summary>
public sealed record CreateManualEvrRequest
{
	public int EnrolmentId { get; init; }
	public int Level { get; init; }
	public string? SanctionOverride { get; init; }
	public string? Justification { get; init; }
}

public sealed record EvrManualResultDto(int ReportId, string ReferenceCode);

/// <summary>Override the sanction or policy basis of a Draft Ready EVR (old OverrideEvrDto); both blank clears it.</summary>
public sealed record OverrideEvrRequest
{
	public string? SanctionOverride { get; init; }
	public string? PolicyBasisOverride { get; init; }
	public string? Reason { get; init; }
}

public sealed record AddEvrNoteRequest
{
	public string? Note { get; init; }
}

/// <summary>Approve with the Approver signature (a PNG data URL, D5). The signer is the session employee, never a body value.</summary>
public sealed record ApproveEvrRequest
{
	public string? Signature { get; init; }
}

/// <summary>Approve up to 10 EVRs with one signature (the bulk bar's "Approve &amp; issue").</summary>
public sealed record ApproveManyEvrRequest
{
	public IReadOnlyList<int>? Ids { get; init; }
	public string? Signature { get; init; }
}

/// <summary>A required reason of at most 500 characters: revert, cancel, void, mark reviewed.</summary>
public sealed record EvrReasonRequest
{
	public string? Reason { get; init; }
}

/// <summary>The current memo state after a Regenerate.</summary>
public sealed record EvrMemoStateDto(string MemoStatus, string? MemoError);

/// <summary>
/// The per-item outcome of a bulk action (approve many, send many, team sign many, team cancel many): one item's
/// failure never undoes another. <see cref="Warnings"/> are items done with a follow-up (e.g. the memo or an e-mail).
/// </summary>
public sealed record EvrBulkResultDto
{
	public int DoneCount { get; init; }
	public int FailedCount { get; init; }
	public IReadOnlyList<EvrBulkItemDto> Failures { get; init; } = [];
	public IReadOnlyList<EvrBulkItemDto> Warnings { get; init; } = [];
}

public sealed record EvrBulkItemDto(int ReportId, string Message);

// ---- Signing requests (OPS) ----------------------------------------------------------------------------------------

/// <summary>Send for signing. <see cref="HeadEmployeeId"/> null = the trainee's Team Roster lead, else their HRIS head.</summary>
public sealed record SendEvrForSigningRequest
{
	public int? HeadEmployeeId { get; init; }
	public IReadOnlyList<string>? CcEmails { get; init; }
}

/// <summary>Send up to 10 EVRs, each to its default head.</summary>
public sealed record SendManyEvrForSigningRequest
{
	public IReadOnlyList<int>? Ids { get; init; }
	public IReadOnlyList<string>? CcEmails { get; init; }
}

public sealed record EvrSigningPreviewRequest
{
	public IReadOnlyList<int>? Ids { get; init; }
}

/// <summary>What the send dialog shows per EVR: the default head and why it cannot be sent, if so.</summary>
public sealed record EvrSigningPreviewDto
{
	public int ReportId { get; init; }
	public string ReferenceCode { get; init; } = string.Empty;
	public string? TraineeName { get; init; }
	public int? HeadEmployeeId { get; init; }
	public string? HeadName { get; init; }
	public string? HeadEmail { get; init; }
	public string? Blocker { get; init; }
}

public sealed record EvrHeadCandidateDto
{
	public int EmployeeId { get; init; }
	public string Name { get; init; } = string.Empty;
	public string? Eid { get; init; }
	public string? DepartmentName { get; init; }
	public string? Position { get; init; }
	public string? Email { get; init; }
	public bool HasLogin { get; init; }

	/// <summary>The trainee's HRIS immediate superior.</summary>
	public bool IsHrisHead { get; init; }

	/// <summary>The trainee's Team Roster lead (the default head when set).</summary>
	public bool IsTeamLead { get; init; }

	/// <summary>
	/// Ruling R37: a send accepts this person as head - the trainee's default head (roster lead, else the team's default
	/// lead, else the HRIS immediate superior), or someone whose access reaches the trainee under ScopePolicies.Evr.
	/// A send naming anyone else is refused with 409.
	/// </summary>
	public bool CanBeHead { get; init; }
}

// ---- Sign page, My EVRs, to-sign -----------------------------------------------------------------------------------

/// <summary>Sign as head or as trainee. The explanation (at most 2,000 characters) is the trainee's only; ignored for the head.</summary>
public sealed record SignEvrRequest
{
	public string? Signature { get; init; }
	public string? Explanation { get; init; }
}

/// <summary>One row of My EVRs or EVRs to sign (old EvrEmployeeEvrDto).</summary>
public sealed record EvrMyReportDto
{
	public int ReportId { get; init; }
	public string ReferenceCode { get; init; } = string.Empty;
	public string TraineeName { get; init; } = string.Empty;
	public string? Eid { get; init; }
	public string? DepartmentName { get; init; }
	public int Level { get; init; }
	public string Sanction { get; init; } = string.Empty;
	public DateOnly? IssuedDate { get; init; }
	public string Status { get; init; } = string.Empty;
	public string? SigningState { get; init; }
	public bool MemoAvailable { get; init; }
	public DateTime? HeadSignedAt { get; init; }
	public DateTime? TraineeSignedAt { get; init; }
}

public sealed record EvrSignPageSignatureDto
{
	public string Role { get; init; } = string.Empty;
	public string SignerName { get; init; } = string.Empty;
	public DateTime SignedAt { get; init; }

	/// <summary>The PNG data URL, shown on the page.</summary>
	public string Signature { get; init; } = string.Empty;
}

/// <summary>The EVR sign page (old EvrAcknowledgementDto), for the named head or the EVR's trainee.</summary>
public sealed record EvrSignPageDto
{
	public int ReportId { get; init; }
	public string ReferenceCode { get; init; } = string.Empty;
	public string TraineeName { get; init; } = string.Empty;
	public string? Eid { get; init; }
	public string? Position { get; init; }
	public string? DepartmentName { get; init; }
	public string? TeamName { get; init; }
	public int Level { get; init; }
	public string Sanction { get; init; } = string.Empty;
	public string PolicyBasis { get; init; } = string.Empty;
	public IReadOnlyList<string> OccurrenceDates { get; init; } = [];
	public int AbsenceCount { get; init; }
	public int LateCount { get; init; }
	public int LateMinutesTotal { get; init; }
	public DateOnly? IssuedDate { get; init; }
	public string Status { get; init; } = string.Empty;
	public string? SigningState { get; init; }
	public string? HeadName { get; init; }

	/// <summary>"Head" or "Trainee": how the caller relates to this EVR.</summary>
	public string MyRole { get; init; } = string.Empty;
	public bool CanSign { get; init; }

	/// <summary>Why the caller cannot sign now, when they cannot (shown as is).</summary>
	public string? WaitingMessage { get; init; }
	public string? TraineeExplanation { get; init; }
	public bool MemoAvailable { get; init; }
	public IReadOnlyList<EvrSignPageSignatureDto> Signatures { get; init; } = [];
}

// ---- Team Violation Reports ----------------------------------------------------------------------------------------

/// <summary>A row on Team Violation Reports (old EvrTeamReportDto): an EVR of someone in the caller's team reach.</summary>
public sealed record EvrTeamReportDto
{
	public int ReportId { get; init; }
	public string ReferenceCode { get; init; } = string.Empty;
	public int EmployeeId { get; init; }
	public string? Eid { get; init; }
	public string TraineeName { get; init; } = string.Empty;

	/// <summary>The trainee's current Team Roster team and its effective lead.</summary>
	public string? TeamName { get; init; }
	public string? TeamLeadName { get; init; }
	public int Level { get; init; }
	public string SanctionName { get; init; } = string.Empty;
	public string? SanctionOverride { get; init; }
	public string EffectiveSanction { get; init; } = string.Empty;
	public string Status { get; init; } = string.Empty;
	public string? SigningState { get; init; }
	public string? HeadName { get; init; }
	public DateTime CreatedAt { get; init; }
	public DateOnly? IssuedDate { get; init; }
	public bool MemoAvailable { get; init; }

	/// <summary>The caller is the head named on the Active request and has not signed yet.</summary>
	public bool CanSign { get; init; }

	/// <summary>The EVR is Issued (a team lead cancels Issued EVRs only, R13 (br)).</summary>
	public bool CanCancel { get; init; }
}

public sealed record TeamSignManyEvrRequest
{
	public IReadOnlyList<int>? Ids { get; init; }
	public string? Signature { get; init; }
}

public sealed record TeamCancelManyEvrRequest
{
	public IReadOnlyList<int>? Ids { get; init; }
	public string? Reason { get; init; }
}

// ---- Memo (ruling R6) ----------------------------------------------------------------------------------------------

/// <summary>The memo PDF, rendered on demand (never stored).</summary>
public sealed record EvrMemoFile(byte[] Content, string FileName)
{
	public const string ContentType = "application/pdf";
}

/// <summary>One signature slot of the memo: SIG_HR (Approver, "Prepared by"), SIG_HEAD (Head), SIG_EMP (Trainee).</summary>
public sealed record EvrMemoSignature(string Role, string SignerName, DateTime SignedAt, string Image);

/// <summary>
/// What <c>IPdfRenderer</c> receives for the <see cref="Template"/> memo: the text built by <see cref="EvrMemoContent"/>
/// from the EVR's stored snapshot (R6) and the signatures on it. <see cref="IsDraft"/> prints the draft mark.
/// </summary>
public sealed record EvrMemoDocumentModel(EvrMemoValues Values, IReadOnlyList<EvrMemoSignature> Signatures, bool IsDraft)
{
	/// <summary>The template name the PDF renderer knows.</summary>
	public const string Template = "evr-memo";
}
