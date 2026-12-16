namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.ReportNotes - notes on a report. Not IAuditableRecord (CreatedBy / CreatedAt only); the interceptor stamps
/// CreatedBy, the service sets CreatedAt.
/// </summary>
public class EvrReportNote
{
	public int ReportNoteId { get; set; }
	public int ReportId { get; set; }
	public string Note { get; set; } = null!;
	public int CreatedBy { get; set; }
	public DateTime CreatedAt { get; set; }

	public EvrReport Report { get; set; } = null!;
}
