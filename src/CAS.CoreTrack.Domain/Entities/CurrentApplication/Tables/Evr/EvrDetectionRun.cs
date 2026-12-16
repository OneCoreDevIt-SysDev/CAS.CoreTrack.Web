namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.DetectionRuns - one row per detection run, with its counters. Not IAuditableRecord (StartedBy / StartedAt
/// are the table's own names). At most one run may be Running (UX_DetectionRuns_SingleRunning).
/// </summary>
public class EvrDetectionRun
{
	public int DetectionRunId { get; set; }

	// What was run
	/// <summary>One of <see cref="EvrTriggerType"/> (CK_DetectionRuns_TriggerType).</summary>
	public string TriggerType { get; set; } = null!;
	public DateOnly RangeStart { get; set; }
	public DateOnly RangeEnd { get; set; }
	public int? DepartmentId { get; set; }
	public int? TeamId { get; set; }

	// State
	/// <summary>One of <see cref="EvrDetectionRunStatus"/> (CK_DetectionRuns_Status).</summary>
	public string Status { get; set; } = null!;
	/// <summary>HRIS employee id; NULL = system.</summary>
	public int? StartedBy { get; set; }
	public DateTime StartedAt { get; set; }
	public DateTime? FinishedAt { get; set; }

	// Results
	public int TraineesProcessed { get; set; }
	public int TraineesFinalised { get; set; }
	public int EventsCreated { get; set; }
	public int EventsFlagged { get; set; }
	public int EventsWithdrawn { get; set; }
	public int DraftsCreated { get; set; }
	public int DraftsUpdated { get; set; }
	public int DraftsRemoved { get; set; }
	public int DraftsSuperseded { get; set; }
	public string? ErrorsJson { get; set; }
}
