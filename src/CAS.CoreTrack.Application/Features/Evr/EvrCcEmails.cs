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

	[GeneratedRegex(@"^[^@\s;,]+@[^@\s;,]+\.[^@\s;,]+$")]
	private static partial Regex EmailPattern();

	/// <summary>The cleaned list, or an empty list and the 400 message (EvrCcEmails.cs:14-27).</summary>
	public static (List<string> Emails, string? Error) Parse(IEnumerable<string>? raw)
	{
		var emails = new List<string>();
		foreach (var item in raw ?? [])
		{
			var email = item?.Trim();
			if (string.IsNullOrEmpty(email)) continue;
			if (!EmailPattern().IsMatch(email)) return ([], $"'{email}' is not a valid email address.");
			if (!emails.Contains(email, StringComparer.OrdinalIgnoreCase)) emails.Add(email);
		}
		if (emails.Count > Max) return ([], $"Add at most {Max} Cc addresses.");
		if ((Join(emails)?.Length ?? 0) > MaxStoredLength) return ([], "The Cc list is too long.");
		return (emails, null);
	}

	/// <summary>The stored form, or null for none (EvrCcEmails.cs:29).</summary>
	public static string? Join(IReadOnlyCollection<string> emails) => emails.Count == 0 ? null : string.Join(";", emails);

	/// <summary>The stored form read back (EvrCcEmails.cs:31-32).</summary>
	public static List<string> Split(string? stored) =>
		(stored ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
