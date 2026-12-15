namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.LevelEvents - a level reached by a trainee. One live (not Withdrawn) event per enrolment and level.
/// Not IAuditableRecord (CreatedAt / UpdatedAt only, no By columns).
/// </summary>
public class EvrLevelEvent
{
	public int LevelEventId { get; set; }
	public int EnrolmentId { get; set; }

	// The level
	public int Level { get; set; }
	public int PreviousLevel { get; set; }
	public string? SkippedLevels { get; set; }

	// Counters at the time
	public string TriggerCounters { get; set; } = null!;
	public int AbsenceCount { get; set; }
	public int LateCount { get; set; }
	public int LateMinutesTotal { get; set; }
	public string OccurrenceDatesJson { get; set; } = null!;

	// State
	/// <summary>One of <see cref="EvrLevelEventStatus"/> (CK_LevelEvents_Status).</summary>
	public string Status { get; set; } = null!;
	public int? ConsumedByReportId { get; set; }
	public int DetectedRunId { get; set; }
	public DateTime? AlertSentAt { get; set; }

	// Audit
	public DateTime CreatedAt { get; set; }
	public DateTime? UpdatedAt { get; set; }

	public EvrEnrolment Enrolment { get; set; } = null!;
	public EvrDetectionRun DetectedRun { get; set; } = null!;
	public EvrReport? ConsumedByReport { get; set; }
}
