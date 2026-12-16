using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-005 / ruling R4: after a detection run, one e-mail per new Level 4 event to the recipients in the shared
/// setting <see cref="RecipientsSetting"/>, then <c>AlertSentAt</c> is stamped. Port of the old portal's
/// EvrLevel4AlertService: only events of the last <see cref="LookbackDays"/> days (configuring recipients later must not
/// mail every historical Level 4), never a Withdrawn event or an Excluded enrolment. Never throws: an unsent alert stays
/// NULL and the next run retries it.
/// </summary>
internal sealed class EvrLevel4AlertSender(
	IUnitOfWork uow,
	IQueryExecutor executor,
	IDateTimeProvider clock,
	IApplicationSettingsService settings,
	IEmailSender email,
	IEmailTemplate emailTemplate,
	IEmailLinks links,
	ILogger logger)
{
	public const string RecipientsSetting = "EvrLevel4AlertRecipients";
	public const int LookbackDays = 7;
	public const int AlertLevel = 4;

	public async Task<int> SendPendingAsync(CancellationToken ct)
	{
		try
		{
			var since = DateOnly.FromDateTime(clock.Now).AddDays(-LookbackDays).ToDateTime(TimeOnly.MinValue);
			var pending = await executor.ToListAsync(
				from e in uow.Repository<EvrLevelEvent>().Query()
				join n in uow.Repository<EvrEnrolment>().Query() on e.EnrolmentId equals n.EnrolmentId
				where e.Level == AlertLevel && e.AlertSentAt == null && e.Status != EvrLevelEventStatus.Withdrawn
					&& e.CreatedAt >= since && n.Status != EvrEnrolmentStatus.Excluded
				orderby e.LevelEventId
				select new { e.LevelEventId, n.EnrolmentId, n.EmployeeId, n.WindowStart, n.WindowEnd, e.AbsenceCount, e.LateCount, e.LateMinutesTotal, e.TriggerCounters, e.CreatedAt },
				ct);
			if (pending.Count == 0) return 0;

			var recipients = EvrLevel4Alert.ParseRecipients(settings.GetValue(RecipientsSetting));
			if (recipients.Count == 0)
			{
				logger.LogWarning("{Setting} is missing or has no valid address; {Count} Level 4 alert(s) were not sent",
					RecipientsSetting, pending.Count);
				return 0;
			}

			var people = await EvrPeople.EmployeesAsync(uow, executor, pending.Select(p => p.EmployeeId).ToList(), ct);
			var sent = 0;
			foreach (var alert in pending)
			{
				try
				{
					people.TryGetValue(alert.EmployeeId, out var employee);
					var team = await EvrPeople.RosterTeamAsync(uow, executor, alert.EmployeeId, ct);
					var (subject, body) = EvrLevel4Alert.Compose(new Level4AlertModel(
						alert.EnrolmentId, EvrPeople.NameOf(employee, alert.EmployeeId), employee?.Eid,
						employee?.DepartmentName ?? string.Empty, team?.TeamName,
						alert.AbsenceCount, alert.LateCount, alert.LateMinutesTotal, alert.TriggerCounters,
						alert.WindowStart, alert.WindowEnd, alert.CreatedAt), links.AppUrl);
					await email.SendAsync(new EmailMessage(recipients, subject,
						emailTemplate.Render("A trainee reached Level 4", "TRAINEE LEVEL 4 ALERT", body)), ct);

					var levelEvent = await uow.Repository<EvrLevelEvent>().GetByIdAsync(alert.LevelEventId, ct);
					if (levelEvent is null) continue;
					// R16: AlertSentAt is the service's to set.
					levelEvent.AlertSentAt = clock.Now;
					await uow.SaveChangesAsync(ct);
					sent++;
				}
				catch (Exception e) when (e is not OperationCanceledException)
				{
					// Left unalerted: the next detection run retries. R41 (SEC L4): the exception type and SMTP status
					// only, as the signing mailer (EvrSigningMailer) - an SMTP error's text can echo the recipients.
					logger.LogError("Level 4 alert failed for level event {LevelEventId} ({ExceptionType}, SMTP status {SmtpStatusCode}).",
						alert.LevelEventId, e.GetType().Name, (e as EmailDeliveryException)?.SmtpStatusCode);
					uow.DiscardChanges();
				}
			}
			return sent;
		}
		catch (Exception e) when (e is not OperationCanceledException)
		{
			logger.LogError("Level 4 alerts failed ({ExceptionType}, SMTP status {SmtpStatusCode}).",
				e.GetType().Name, (e as EmailDeliveryException)?.SmtpStatusCode);
			return 0;
		}
	}
}
