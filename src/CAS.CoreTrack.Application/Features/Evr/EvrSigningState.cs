using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>The derived signing state shown on screens, never stored (old Core/Helpers/EvrAttendance/EvrSigningConstants.cs:11-18).</summary>
public static class EvrSigningStateName
{
	public const string NotSent = "Not sent";
	public const string AwaitingHead = "Awaiting head";
	public const string AwaitingTrainee = "Awaiting trainee";
	public const string Signed = "Signed";
}

/// <summary>BR-EVR-004: an EVR's signing state. Ported from the old portal's Core/Helpers/EvrAttendance/EvrSigningState.cs:3-17.</summary>
public static class EvrSigningState
{
	/// <summary>
	/// Null when signing does not apply (Draft Ready, Approved, or Cancelled before both signatures). The flags are the
	/// signatures present on the EVR: a void removes the ones it covered (EvrSigningState.cs:5-14).
	/// </summary>
	public static string? For(string? reportStatus, bool hasActiveRequest, bool headSigned, bool traineeSigned)
	{
		if (Is(reportStatus, EvrReportStatus.Signed)) return EvrSigningStateName.Signed;
		if (Is(reportStatus, EvrReportStatus.Cancelled)) return headSigned && traineeSigned ? EvrSigningStateName.Signed : null;
		if (!Is(reportStatus, EvrReportStatus.Issued)) return null;
		if (!hasActiveRequest) return EvrSigningStateName.NotSent;
		return headSigned ? EvrSigningStateName.AwaitingTrainee : EvrSigningStateName.AwaitingHead;
	}

	private static bool Is(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
