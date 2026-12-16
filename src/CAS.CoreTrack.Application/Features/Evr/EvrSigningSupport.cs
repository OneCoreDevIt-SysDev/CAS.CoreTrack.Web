using System.Globalization;
using System.Net;
using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The signing e-mails of BR-EVR-004 (old portal EvrSigningEmail.cs), CoreTrack-branded: the request to the head, the
/// request to the trainee once the head signed, and the Signed notice to the sender. The memo is never attached (old
/// portal parity): the link opens the sign page, which streams it to the head or trainee only.
/// </summary>
public static class EvrSigningEmail
{
	/// <summary>The sign page (frontend route).</summary>
	public const string SignPagePath = "/trainee-attendance/sign/{0}";

	/// <summary>The Violation Reports page (frontend route).</summary>
	public const string ReportsPath = "/trainee-attendance/violation-reports";

	public static string? Url(string? appUrl, string path) =>
		string.IsNullOrWhiteSpace(appUrl) ? null : $"{appUrl.Trim().TrimEnd('/')}{path}";

	public static string? SignPageUrl(string? appUrl, int reportId) =>
		Url(appUrl, string.Format(CultureInfo.InvariantCulture, SignPagePath, reportId));

	public static (string Subject, string Body) HeadRequest(string referenceCode, string traineeName, string sanction, int reportId, string? appUrl) =>
		($"EVR {referenceCode} for {traineeName} needs your signature",
		 Body($"<p>The Employee Violation Report <strong>{E(referenceCode)}</strong> for <strong>{E(traineeName)}</strong> " +
			  $"({E(sanction)}) was issued and names you as the immediate head.</p>" +
			  "<p>Please review and sign it. The trainee is asked to acknowledge it after you sign.</p>",
			  SignPageUrl(appUrl, reportId), "Open the EVR in CoreTrack"));

	public static (string Subject, string Body) TraineeRequest(string referenceCode, string sanction, int reportId, string? appUrl) =>
		($"Please acknowledge EVR {referenceCode}",
		 Body($"<p>An Employee Violation Report, <strong>{E(referenceCode)}</strong> ({E(sanction)}), was issued to you and " +
			  "signed by your immediate head.</p><p>Please read it and sign to acknowledge receipt. You may add your explanation.</p>",
			  SignPageUrl(appUrl, reportId), "Open the EVR in CoreTrack"));

	public static (string Subject, string Body) SignedNotice(string referenceCode, string traineeName, string? appUrl) =>
		($"EVR {referenceCode} has been signed",
		 Body($"<p>The Employee Violation Report <strong>{E(referenceCode)}</strong> for <strong>{E(traineeName)}</strong> " +
			  "has been signed by the immediate head and acknowledged by the trainee.</p>",
			  Url(appUrl, ReportsPath), "Open Violation Reports in CoreTrack"));

	private static string Body(string text, string? url, string linkText) =>
		url is null ? text : $"{text}<p><a href=\"{E(url)}\">{E(linkText)}</a></p>";

	private static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
}

/// <summary>Who can be a signer: the default head, CoreTrack logins and their e-mail addresses.</summary>
internal static class EvrSigners
{
	/// <summary>An employee login (app.CombinedUserInformationView.user_type; LoginUserTypes.Employee lives in Infrastructure).</summary>
	public const int EmployeeLoginType = 1;

	/// <summary>
	/// The default head: the trainee's current Team Roster lead (the row's lead, else the team's default lead), else the
	/// HRIS immediate superior (old EvrSigningService.cs ResolveDefaultHead).
	/// </summary>
	public static async Task<int?> DefaultHeadAsync(IUnitOfWork uow, IQueryExecutor executor, int traineeId, int? hrisHeadId, CancellationToken ct)
	{
		var rows = await executor.ToListAsync(
			from member in uow.Repository<EmployeeRoster>().Query()
			join team in uow.Repository<RosterTeam>().Query() on member.TeamId equals team.TeamId
			where member.IsActive && team.IsActive && member.EmployeeId == traineeId
			select new { member.EmployeeRosterId, At = member.UpdatedAt ?? member.CreatedAt, Lead = member.TeamLeadId ?? team.DefaultTeamLeadId }, ct);
		var lead = rows.OrderByDescending(r => r.At).ThenByDescending(r => r.EmployeeRosterId).FirstOrDefault()?.Lead;
		return lead is > 0 ? lead : hrisHeadId;
	}

	/// <summary>
	/// The employees among <paramref name="employeeIds"/> with a CoreTrack login: an active employee login holding at
	/// least one active grant of an active access type. Value = the login's e-mail address.
	/// </summary>
	public static async Task<Dictionary<int, string>> LoginsAsync(IUnitOfWork uow, IQueryExecutor executor, IReadOnlyCollection<int> employeeIds, CancellationToken ct)
	{
		var ids = employeeIds.Distinct().ToList();
		if (ids.Count == 0) return [];
		var rows = await executor.ToListAsync(
			from user in uow.Repository<VwCombinedUserInformation>().Query()
			join access in uow.Repository<UserAccess>().Query() on user.UserId equals access.UserId
			join type in uow.Repository<UserAccessType>().Query() on access.UserAccessTypeId equals type.UserAccessTypeId
			where user.UserType == EmployeeLoginType && user.IsActive && access.IsActive && type.IsActive && ids.Contains(user.UserReferenceId)
			select new { user.UserReferenceId, user.UserEmail }, ct);
		return rows.GroupBy(r => r.UserReferenceId).ToDictionary(g => g.Key, g => g.First().UserEmail);
	}

	/// <summary>The HRIS company e-mail, else the login's.</summary>
	public static string? EmailOf(string? companyEmail, string? loginEmail) =>
		!string.IsNullOrWhiteSpace(companyEmail) ? companyEmail.Trim() : string.IsNullOrWhiteSpace(loginEmail) ? null : loginEmail.Trim();
}

/// <summary>Sends a signing e-mail; a failure is logged (type and SMTP status only, SEC L6) and reported as false.</summary>
internal sealed class EvrSigningMailer(IEmailSender email, IEmailTemplate template, ILogger logger)
{
	public async Task<bool> TrySendAsync(int reportId, IReadOnlyList<string> to, IReadOnlyList<string>? cc,
		(string Subject, string Body) message, string heading, CancellationToken ct)
	{
		if (to.Count == 0) return false;
		try
		{
			await email.SendAsync(new EmailMessage(to, message.Subject, template.Render(message.Subject, heading, message.Body),
				cc is { Count: > 0 } ? cc : null), ct);
			return true;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogError("The EVR signing email failed for report {ReportId} ({ExceptionType}, SMTP status {SmtpStatusCode}).",
				reportId, ex.GetType().Name, (ex as EmailDeliveryException)?.SmtpStatusCode);
			return false;
		}
	}
}
