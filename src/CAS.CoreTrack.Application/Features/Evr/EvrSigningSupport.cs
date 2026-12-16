using System.Globalization;
using System.Net;
using CAS.CoreTrack.Application.Common.Access;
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

	/// <summary>
	/// R41 (SEC L6): the hidden preview text of every EVR signing e-mail. A constant: the layout inserts the preheader
	/// unencoded, and the subject carries HRIS text (the trainee's name).
	/// </summary>
	public const string Preheader = "An Employee Violation Report in CoreTrack needs your attention.";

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

/// <summary>
/// Ruling R37 (SEC M1; open question (cc)): who may be named head on a send. The default head always may; anyone else
/// only when their own access reaches the trainee under <see cref="ScopePolicies.Evr"/>, so naming a head never opens an
/// EVR to someone outside the module's reach (the head reads it on the sign page, and keeps reading it once Completed).
/// <para>
/// <see cref="IRecordScope"/> answers for the CALLER only, so this evaluates the HEAD's reach from the same two sources
/// the record scope uses: the head's access types (<see cref="IEmployeeDirectory.GetAsync"/>, active grants of active
/// types) read through <see cref="ScopePolicies.Evr"/>, and their Team Roster reach
/// (<see cref="IEmployeeDirectory.TeamMemberIdsAsync"/>, effective lead). Today that means: ADMIN, OM or BPM (reach All),
/// or DL, STL or TL with the trainee on their Team Roster team. Read-only types (HR) never qualify: a head signs.
/// </para>
/// </summary>
internal static class EvrHeadReach
{
	public static async Task<bool> ReachesAsync(IEmployeeDirectory directory, int headId, int traineeId, CancellationToken ct)
	{
		if (headId == traineeId) return false;
		var head = await directory.GetAsync(headId, ct);
		if (head is null || !head.IsActive) return false;
		var policy = ScopePolicies.Evr;
		foreach (var code in head.AccessTypeCodes.Where(c => !policy.ReadOnlyTypes.Contains(c)).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			var reaches = policy.ReachOf(code) switch
			{
				RecordReach.All => true,
				RecordReach.Team => (await directory.TeamMemberIdsAsync(headId, includeSubTeams: false, ct)).Contains(traineeId),
				RecordReach.TeamAndSubTeam => (await directory.TeamMemberIdsAsync(headId, includeSubTeams: true, ct)).Contains(traineeId),
				RecordReach.Department => head.DepartmentId is { } department
					&& (await directory.DepartmentEmployeeIdsAsync(department, ct)).Contains(traineeId),
				// Own reaches the head alone, and the head is never the trainee.
				_ => false
			};
			if (reaches) return true;
		}
		return false;
	}

	/// <summary>The default head, or someone who reaches the trainee (R37).</summary>
	public static async Task<bool> MayBeHeadAsync(IEmployeeDirectory directory, int headId, int? defaultHeadId, int traineeId, CancellationToken ct) =>
		headId == defaultHeadId || await ReachesAsync(directory, headId, traineeId, ct);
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
			await email.SendAsync(new EmailMessage(to, message.Subject, template.Render(EvrSigningEmail.Preheader, heading, message.Body),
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
