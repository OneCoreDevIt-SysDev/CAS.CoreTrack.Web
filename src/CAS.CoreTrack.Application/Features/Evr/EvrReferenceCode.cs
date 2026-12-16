using System.Globalization;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-004 (ruling R8, R11): the two code series, so re-running detection never burns permanent EVR numbers:
/// drafts carry DRAFT-YYYY-NNNN, the first approval assigns EVR-YYYY-NNNN, and an EVR- code is kept for good (a
/// reverted EVR keeps it). Ported from the old portal's Core/Helpers/EvrAttendance/EvrReferenceCode.cs:5-31, plus the
/// in-memory half of EvrReportRepository.GetMaxSequenceAsync (Persistence/Repositories/EvrReportRepository.cs:12-20).
/// </summary>
public static class EvrReferenceCode
{
	public const string DraftPrefix = "DRAFT";
	public const string IssuedPrefix = "EVR";

	/// <summary>"{series}-{year}-" (EvrReferenceCode.cs:12).</summary>
	public static string PrefixFor(string series, int year) => $"{series}-{year}-";

	/// <summary>"{series}-{year}-{sequence:D4}"; grows past four digits (EvrReferenceCode.cs:14).</summary>
	public static string Format(string series, int year, int sequence) => $"{PrefixFor(series, year)}{sequence:D4}";

	/// <summary>The sequence of <paramref name="code"/> under <paramref name="prefix"/>, or 0 for a code of another series, year or shape (EvrReferenceCode.cs:16-24).</summary>
	public static int SequenceOf(string prefix, string? code)
	{
		if (string.IsNullOrWhiteSpace(code) || !code.StartsWith(prefix, StringComparison.Ordinal))
			return 0;

		return int.TryParse(code[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
			? sequence
			: 0;
	}

	/// <summary>
	/// The highest sequence under <paramref name="prefix"/>, 0 when none (EvrReportRepository.cs:19). The caller passes
	/// EVERY row's code that starts with the prefix, Cancelled rows included, so no code is ever reissued (ruling R11).
	/// </summary>
	public static int MaxSequence(string prefix, IEnumerable<string?> codes) =>
		codes.Select(c => SequenceOf(prefix, c)).DefaultIfEmpty(0).Max();

	/// <summary>The next code of <paramref name="series"/> for <paramref name="year"/> (Manila): highest existing + 1 (EvrDraftSequence.cs:13-17).</summary>
	public static string Next(string series, int year, IEnumerable<string?> existingCodes) =>
		Format(series, year, MaxSequence(PrefixFor(series, year), existingCodes) + 1);

	/// <summary>A DRAFT- code (EvrReferenceCode.cs:26-27).</summary>
	public static bool IsDraft(string? code) =>
		code is not null && code.StartsWith($"{DraftPrefix}-", StringComparison.Ordinal);

	/// <summary>Approving needs a new EVR- number only when the EVR holds none yet: re-approving keeps it (EvrReferenceCode.cs:29-30).</summary>
	public static bool NeedsIssuedCode(string? code) => string.IsNullOrWhiteSpace(code) || IsDraft(code);
}
