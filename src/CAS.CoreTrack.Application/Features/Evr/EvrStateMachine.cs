using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-002 (ruling R1): the EVR state machine, a closed table of the nine permitted moves. Anything not listed is
/// refused (409). Cancelled is terminal; Signed cannot revert (cancel and re-raise instead). Ported from the old
/// portal's Core/Helpers/EvrAttendance/EvrStatusMachine.cs:3-46, Training policy only (ruling R2: the CWD overload
/// :48-63 and CwdOffenseStatusOnCancel :65-81 are not ported). Pure: services ask it, or call an Ensure* to get the 409.
/// </summary>
public static class EvrStateMachine
{
	// EvrStatusMachine.cs:7-21.
	private static readonly (string From, string To)[] Permitted =
	[
		(EvrReportStatus.DraftReady, EvrReportStatus.Approved),
		(EvrReportStatus.DraftReady, EvrReportStatus.Cancelled),

		(EvrReportStatus.Approved, EvrReportStatus.Issued),
		(EvrReportStatus.Approved, EvrReportStatus.Cancelled),
		(EvrReportStatus.Approved, EvrReportStatus.DraftReady),   // explicit revert only

		(EvrReportStatus.Issued, EvrReportStatus.Signed),         // the trainee's signature (BR-EVR-004)
		(EvrReportStatus.Issued, EvrReportStatus.Cancelled),
		(EvrReportStatus.Issued, EvrReportStatus.DraftReady),     // explicit revert only

		(EvrReportStatus.Signed, EvrReportStatus.Cancelled),
	];

	/// <summary>BR-EVR-002: the approval blocker's 409 text (EvrStatusMachine.cs:37).</summary>
	public const string NeedsReviewMessage = "This EVR needs review. Cancel it or ask an admin before approving.";

	/// <summary>The nine permitted (from, to) moves.</summary>
	public static IReadOnlyList<(string From, string To)> Moves => Permitted;

	/// <summary>BR-EVR-002: whether <paramref name="from"/> may move to <paramref name="to"/>. Case-insensitive; blank is refused (EvrStatusMachine.cs:23-31).</summary>
	public static bool CanTransition(string? from, string? to)
	{
		if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
			return false;

		return Permitted.Any(p =>
			string.Equals(p.From, from, StringComparison.OrdinalIgnoreCase) &&
			string.Equals(p.To, to, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>BR-EVR-002: a permitted move back to Draft Ready, i.e. Approved or Issued reverted (EvrStatusMachine.cs:33-35).</summary>
	public static bool IsRevert(string? from, string? to) =>
		CanTransition(from, to) &&
		string.Equals(to, EvrReportStatus.DraftReady, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// BR-EVR-002: why an EVR that may otherwise move to Approved must not be approved yet, or null. A flagged EVR, or
	/// one whose level event a correction withdrew or flagged, needs review first (EvrStatusMachine.cs:39-46).
	/// </summary>
	public static string? ApprovalBlocker(bool needsReview, string? levelEventStatus) =>
		needsReview
		|| string.Equals(levelEventStatus, EvrLevelEventStatus.Withdrawn, StringComparison.OrdinalIgnoreCase)
		|| string.Equals(levelEventStatus, EvrLevelEventStatus.NeedsReview, StringComparison.OrdinalIgnoreCase)
			? NeedsReviewMessage
			: null;

	/// <summary>
	/// BR-EVR-002: the 409 text for a refused move, "An EVR in status '{from}' cannot be {approved, issued, reverted,
	/// cancelled}." (the old service's wording, Persistence/Applications/EvrReportService.cs:208, :294, :341, :414).
	/// A refused move to Signed reads "cannot be signed." (the old sign path said "This EVR can no longer be signed.",
	/// EvrSigningService.Employee.cs:229; <see cref="EvrSigningRules.TraineeSignBlocker"/> keeps that text and runs first).
	/// </summary>
	public static string RefusalMessage(string? from, string to) => $"An EVR in status '{from}' cannot be {Verb(to)}.";

	/// <summary>BR-EVR-002: throws <see cref="ConflictException"/> (409) with <see cref="RefusalMessage"/> unless the move is permitted.</summary>
	public static void EnsureCanTransition(string? from, string to)
	{
		if (!CanTransition(from, to)) throw new ConflictException(RefusalMessage(from, to));
	}

	/// <summary>BR-EVR-002: throws <see cref="ConflictException"/> (409) with <see cref="NeedsReviewMessage"/> when <see cref="ApprovalBlocker"/> blocks.</summary>
	public static void EnsureCanApprove(bool needsReview, string? levelEventStatus)
	{
		if (ApprovalBlocker(needsReview, levelEventStatus) is { } blocker) throw new ConflictException(blocker);
	}

	private static string Verb(string to) =>
		string.Equals(to, EvrReportStatus.Approved, StringComparison.OrdinalIgnoreCase) ? "approved"
		: string.Equals(to, EvrReportStatus.Issued, StringComparison.OrdinalIgnoreCase) ? "issued"
		: string.Equals(to, EvrReportStatus.DraftReady, StringComparison.OrdinalIgnoreCase) ? "reverted"
		: string.Equals(to, EvrReportStatus.Cancelled, StringComparison.OrdinalIgnoreCase) ? "cancelled"
		: string.Equals(to, EvrReportStatus.Signed, StringComparison.OrdinalIgnoreCase) ? "signed"
		: $"moved to '{to}'";
}
