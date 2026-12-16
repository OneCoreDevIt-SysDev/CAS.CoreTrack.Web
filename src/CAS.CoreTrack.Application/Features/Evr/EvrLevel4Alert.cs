using System.Globalization;
using System.Net;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Level 4 email's content (old EvrLevel4Alert.cs:5-8). <see cref="TriggerCounters"/> is the stored flag-name text
/// ("Absence, LateCount"); <see cref="DetectedDate"/> is the event's Manila CreatedAt.
/// </summary>
public sealed record Level4AlertModel(
	int EnrolmentId, string TraineeName, string? Eid, string DepartmentName, string? TeamName,
	int AbsenceCount, int LateCount, int LateMinutesTotal, string TriggerCounters,
	DateOnly WindowStart, DateOnly WindowEnd, DateTime DetectedDate);

/// <summary>
/// BR-EVR-005 (ruling R4): the same-day Level 4 email, a recommendation for formal review only. Pure: the service reads
/// the setting <c>EvrLevel4AlertRecipients</c> and the app URL (IEmailLinks.AppUrl) and sends through IEmailSender.
/// Ported from the old portal's Core/Helpers/EvrAttendance/EvrLevel4Alert.cs:10-52. CHANGED (R4, branding only): no
/// "[OpsPortal]" subject prefix, "CoreTrack" for "the OPS Portal", the CoreTrack client route; dates are formatted in
/// en-US (the old code used the server's culture).
/// </summary>
public static class EvrLevel4Alert
{
	private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

	/// <summary>
	/// The Trainee Detail client route, "{0}" the enrolment id. CoreTrack's frontend sets this route (module doc: "the
	/// old portal used /evr-attendance/trainee/{enrolmentId}"); keep the two in step.
	/// </summary>
	public const string TraineeDetailPath = "/trainee-attendance/trainee/{0}";

	/// <summary>Addresses separated by commas or semicolons, trimmed; entries without an at sign and duplicates (any case) dropped (EvrLevel4Alert.cs:13-18).</summary>
	public static List<string> ParseRecipients(string? raw) =>
		(raw ?? string.Empty)
			.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Where(a => a.Contains('@'))
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();

	/// <summary>The Trainee Detail page's URL, or null when no app URL is configured (EvrLevel4Alert.cs:20-22).</summary>
	public static string? TraineeDetailUrl(string? appUrl, int enrolmentId) =>
		string.IsNullOrWhiteSpace(appUrl)
			? null
			: $"{appUrl.Trim().TrimEnd('/')}{string.Format(CultureInfo.InvariantCulture, TraineeDetailPath, enrolmentId)}";

	/// <summary>Subject "Trainee reached Level 4 — {name} ({EID})" on one line, and the HTML body (EvrLevel4Alert.cs:24-51).</summary>
	public static (string Subject, string Body) Compose(Level4AlertModel m, string? appUrl = null)
	{
		static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
		static string OneLine(string s) => string.Join(" ", s.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		var triggers = string.Join(", ", m.TriggerCounters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(t => t switch { nameof(TriggerCounter.Absence) => "Absences", nameof(TriggerCounter.LateCount) => "Tardiness count", nameof(TriggerCounter.LateMinutes) => "Late minutes", _ => t }));

		var who = string.IsNullOrWhiteSpace(m.Eid) ? m.TraineeName : $"{m.TraineeName} ({m.Eid.Trim()})";
		var subject = OneLine($"Trainee reached Level 4 — {who}");
		var url = TraineeDetailUrl(appUrl, m.EnrolmentId);
		var link = url is null ? string.Empty : $@"
<p><a href=""{E(url)}"">Open the trainee's attendance record in CoreTrack</a></p>";
		var period = $"{m.WindowStart.ToString("d MMM yyyy", En)} – {m.WindowEnd.ToString("d MMM yyyy", En)}";
		var detected = m.DetectedDate.ToString("d MMM yyyy HH:mm", En);
		var body = $@"<p>A trainee has reached <strong>Level 4 — End of Probationary Employment / Non-Certification</strong> under the OPS Training EVR Policy.</p>
<table border=""1"" cellpadding=""6"" cellspacing=""0"">
  <tr><td><strong>Trainee</strong></td><td>{E(m.TraineeName)}</td></tr>
  <tr><td><strong>Employee ID</strong></td><td>{E(m.Eid)}</td></tr>
  <tr><td><strong>Department / Team</strong></td><td>{E(m.DepartmentName)} / {E(m.TeamName)}</td></tr>
  <tr><td><strong>Certification period</strong></td><td>{period}</td></tr>
  <tr><td><strong>Absences</strong></td><td>{m.AbsenceCount}</td></tr>
  <tr><td><strong>Tardiness</strong></td><td>{m.LateCount}</td></tr>
  <tr><td><strong>Late minutes</strong></td><td>{m.LateMinutesTotal}</td></tr>
  <tr><td><strong>Triggered by</strong></td><td>{E(triggers)}</td></tr>
  <tr><td><strong>Detected</strong></td><td>{detected} (Manila)</td></tr>
</table>
<p>This is a recommendation for formal review. The employee's status has not been changed. Review the trainee's EVRs in CoreTrack.</p>{link}
<p>This is an automated notification. Please do not reply to this email.</p>";
		return (subject, body);
	}
}
