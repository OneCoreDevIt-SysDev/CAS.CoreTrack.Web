using System.Text.RegularExpressions;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-004: the Cc list on a signing request: at most 10 valid addresses, de-duplicated (any case), stored
/// ';'-separated in <c>evr.SigningRequests.CcEmails</c> (NVARCHAR(1000)). Pure. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrCcEmails.cs:5-33.
/// </summary>
public static partial class EvrCcEmails
{
	public const int Max = 10;
	public const int MaxStoredLength = 1000;
	public const string TooLongMessage = "A Cc address is limited to 254 characters.";

	[GeneratedRegex(@"^[^@\s;,]+@[^@\s;,]+\.[^@\s;,]+$")]
	private static partial Regex EmailPattern();

	/// <summary>R38 (SEC M2): more raw entries than this (blanks and duplicates included) are refused before any is read.</summary>
	public const int MaxRawEntries = 50;

	/// <summary>R38: the longest address accepted (RFC 5321 path limit).</summary>
	public const int MaxAddressLength = 254;

	public static readonly string TooManyMessage = $"Add at most {Max} Cc addresses.";

	/// <summary>
	/// The cleaned list, or an empty list and the 400 message (EvrCcEmails.cs:14-27). R38 (SEC M2): linear and bounded -
	/// the raw count is checked first (a list longer than <see cref="MaxRawEntries"/> is refused without reading an
	/// entry), the loop stops as soon as the list is over a limit, each entry is at most <see cref="MaxAddressLength"/>
	/// characters before the pattern runs, and duplicates (any case) are found through a hash set.
	/// </summary>
	public static (List<string> Emails, string? Error) Parse(IEnumerable<string>? raw)
	{
		if (raw is null) return ([], null);
		if (raw.TryGetNonEnumeratedCount(out var count) && count > MaxRawEntries) return ([], TooManyMessage);

		var emails = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var read = 0;
		foreach (var item in raw)
		{
			if (++read > MaxRawEntries) return ([], TooManyMessage);
			var email = item?.Trim();
			if (string.IsNullOrEmpty(email)) continue;
			// Checked before the pattern, and never echoed: the message would carry the whole entry.
			if (email.Length > MaxAddressLength) return ([], TooLongMessage);
			if (!EmailPattern().IsMatch(email)) return ([], $"'{email}' is not a valid email address.");
			// The first spelling of an address is kept; an eleventh distinct address stops the loop.
			if (!seen.Add(email)) continue;
			if (emails.Count == Max) return ([], TooManyMessage);
			emails.Add(email);
		}
		if ((Join(emails)?.Length ?? 0) > MaxStoredLength) return ([], "The Cc list is too long.");
		return (emails, null);
	}

	/// <summary>The stored form, or null for none (EvrCcEmails.cs:29).</summary>
	public static string? Join(IReadOnlyCollection<string> emails) => emails.Count == 0 ? null : string.Join(";", emails);

	/// <summary>The stored form read back (EvrCcEmails.cs:31-32).</summary>
	public static List<string> Split(string? stored) =>
		(stored ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
