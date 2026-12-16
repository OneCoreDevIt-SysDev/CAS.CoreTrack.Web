namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.ReportSignatures - one row per signer role per report (UQ_ReportSignatures_Report_Role). The table has no
/// IsDeleted: rows are removed when a report is reverted or voided, after a Histories row records the signer
/// (R11). SignedBy has no FK (cross-schema pass).
/// </summary>
public class EvrReportSignature
{
	public int ReportSignatureId { get; set; }
	public int ReportId { get; set; }
	public int? SigningRequestId { get; set; }

	// Signer
	/// <summary>One of <see cref="EvrSignatureRole"/> (CK_ReportSignatures_Role).</summary>
	public string Role { get; set; } = null!;
	public int? SignedBy { get; set; }
	public string SignerName { get; set; } = null!;
	public string Signature { get; set; } = null!;
	public DateTime SignedAt { get; set; }
	public string? Comment { get; set; }

	public EvrReport Report { get; set; } = null!;
	public EvrSigningRequest? SigningRequest { get; set; }
}
