using CAS.CoreTrack.Domain.Common;

namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.Enrolments - a trainee's attendance-certification window. Never deleted: removing a trainee from the tracker
/// is Status = Excluded (BR-EVR-008). CreatedBy is INT NOT NULL (required in the mapping); the property is int? only
/// because IAuditableRecord declares it so.
/// </summary>
public class EvrEnrolment : IAuditableRecord
{
	public int EnrolmentId { get; set; }

	// Trainee and window (EmployeeId has no FK: cross-schema pass)
	public int EmployeeId { get; set; }
	public DateOnly WindowStart { get; set; }
	public DateOnly WindowEnd { get; set; }
	public DateOnly? PeriodEndDate { get; set; }
	public string? EndReason { get; set; }

	// Rules and origin
	public int RuleSetId { get; set; }
	/// <summary>One of <see cref="EvrEnrolmentSource"/> (CK_Enrolments_Source).</summary>
	public string Source { get; set; } = null!;
	/// <summary>One of <see cref="EvrEnrolmentStatus"/> (CK_Enrolments_Status).</summary>
	public string Status { get; set; } = null!;
	public string? Reason { get; set; }

	// Audit
	public int? CreatedBy { get; set; }
	public DateTime CreatedAt { get; set; }
	public int? UpdatedBy { get; set; }
	public DateTime? UpdatedAt { get; set; }

	public EvrRuleSet RuleSet { get; set; } = null!;
	public EvrTraineeStatus? TraineeStatus { get; set; }
	public EvrCertificationSummary? CertificationSummary { get; set; }
	public ICollection<EvrTraineeRemark> Remarks { get; set; } = new List<EvrTraineeRemark>();
	public ICollection<EvrOccurrence> Occurrences { get; set; } = new List<EvrOccurrence>();
	public ICollection<EvrLevelEvent> LevelEvents { get; set; } = new List<EvrLevelEvent>();
	public ICollection<EvrReport> Reports { get; set; } = new List<EvrReport>();
}
