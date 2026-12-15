using CAS.CoreTrack.Domain.Common;

namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.Reports - an Employee Violation Report (EVR). Never deleted (BR-EVR-008): Status Cancelled. CreatedBy is
/// INT NOT NULL (required in the mapping); the property is int? only because IAuditableRecord declares it so.
/// RowVersion is the optimistic-concurrency token.
/// </summary>
public class EvrReport : IAuditableRecord
{
	public int ReportId { get; set; }
	public int EnrolmentId { get; set; }
	public int? LevelEventId { get; set; }
	/// <summary>DRAFT-YYYY-NNNN until the first approval, then EVR-YYYY-NNNN (R8). Unique.</summary>
	public string ReferenceCode { get; set; } = null!;

	// Trainee snapshot (frozen at creation; EmployeeId has no FK)
	public int EmployeeId { get; set; }
	public string? EmployeePosition { get; set; }
	public string? DepartmentName { get; set; }
	public string? TeamName { get; set; }

	// Level and counters
	public int Level { get; set; }
	public int PreviousLevel { get; set; }
	public string? SkippedLevels { get; set; }
	public string? SupersededLevels { get; set; }
	public string TriggerCounters { get; set; } = null!;
	public int AbsenceCount { get; set; }
	public int LateCount { get; set; }
	public int LateMinutesTotal { get; set; }
	public decimal? ScorePercent { get; set; }
	public decimal? ScorePoints { get; set; }
	public string OccurrenceDatesJson { get; set; } = null!;

	// Sanction (from the rule level) and optional override
	public string SanctionName { get; set; } = null!;
	public string PolicyBasis { get; set; } = null!;
	public string? SanctionOverride { get; set; }
	public string? PolicyBasisOverride { get; set; }
	public string? OverrideReason { get; set; }

	// Manual EVR
	public bool IsManual { get; set; }
	public string? ManualJustification { get; set; }

	// State
	/// <summary>One of <see cref="EvrReportStatus"/> (CK_Reports_Status).</summary>
	public string Status { get; set; } = null!;
	public bool NeedsReview { get; set; }
	public DateTime? ReviewedAt { get; set; }
	public DateOnly? IssuedDate { get; set; }
	public int? ApprovedBy { get; set; }
	public DateTime? ApprovedAt { get; set; }
	public int? CancelledBy { get; set; }
	public DateTime? CancelledAt { get; set; }
	public string? CancelReason { get; set; }

	// Memo
	/// <summary>One of <see cref="EvrMemoStatus"/> (CK_Reports_MemoStatus).</summary>
	public string MemoStatus { get; set; } = EvrMemoStatus.None;
	public string? MemoPdfPath { get; set; }
	public string? MemoDocxPath { get; set; }
	public string? MemoError { get; set; }

	// Audit
	public int? CreatedBy { get; set; }
	public DateTime CreatedAt { get; set; }
	public int? UpdatedBy { get; set; }
	public DateTime? UpdatedAt { get; set; }

	// Concurrency
	public byte[] RowVersion { get; set; } = null!;

	public EvrEnrolment Enrolment { get; set; } = null!;
	/// <summary>The level event this report was raised from (Reports.LevelEventId).</summary>
	public EvrLevelEvent? LevelEvent { get; set; }
	public ICollection<EvrReportNote> Notes { get; set; } = new List<EvrReportNote>();
	public ICollection<EvrReportSignature> Signatures { get; set; } = new List<EvrReportSignature>();
	public ICollection<EvrSigningRequest> SigningRequests { get; set; } = new List<EvrSigningRequest>();
}
