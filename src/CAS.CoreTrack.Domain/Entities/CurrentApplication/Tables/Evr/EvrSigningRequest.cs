namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.SigningRequests - the e-signing request sent to the department head. One Active request per report
/// (UX_SigningRequests_Report_Active). Not IAuditableRecord (SentBy / SentAt are the table's own names).
/// </summary>
public class EvrSigningRequest
{
	public int SigningRequestId { get; set; }
	public int ReportId { get; set; }

	// Recipient (frozen copy; HeadEmployeeId has no FK)
	public int HeadEmployeeId { get; set; }
	public string HeadName { get; set; } = null!;
	public string HeadEmail { get; set; } = null!;
	public string? CcEmails { get; set; }

	// State
	/// <summary>One of <see cref="EvrSigningRequestStatus"/> (CK_SigningRequests_Status).</summary>
	public string Status { get; set; } = null!;
	public int SentBy { get; set; }
	public DateTime SentAt { get; set; }
	public DateTime LastSentAt { get; set; }
	public DateTime? CompletedAt { get; set; }
	public int? VoidedBy { get; set; }
	public DateTime? VoidedAt { get; set; }
	public string? VoidReason { get; set; }

	// Concurrency
	public byte[] RowVersion { get; set; } = null!;

	public EvrReport Report { get; set; } = null!;
	public ICollection<EvrReportSignature> Signatures { get; set; } = new List<EvrReportSignature>();
}
