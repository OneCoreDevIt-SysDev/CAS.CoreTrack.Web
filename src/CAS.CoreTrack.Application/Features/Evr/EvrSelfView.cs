using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Ruling R39 (SEC L2; R13 (bt) applied everywhere): what the subject of an EVR sees of it on the OPS pages, in ONE place.
/// The record scope's self-reach (BR-ACC-002) shows a caller every record about themselves; for Trainee Attendance a
/// subject sees their own EVR only once it is Issued or Signed, and then without the internal parts (notes, override
/// reason, cancel reason, Cc, history). A caller who reaches others (a lead who is a trainee) does not see their own
/// enrolment on the Tracker, Trainee Detail or Certification Summary at all. My EVRs and the sign page are the
/// subject's own pages and do not go through here (they already list own Issued/Signed EVRs only). Used by the report
/// and team lists and reads, the team memo, the Home Recent source, the Tracker, Trainee Detail and Certification.
/// </summary>
internal static class EvrSelfView
{
	/// <summary>An EVR's subject sees it once Issued or Signed (BR-EVR-002 states).</summary>
	public static bool ShowsToSubject(string status) => status is EvrReportStatus.Issued or EvrReportStatus.Signed;

	/// <summary>The EVR is about <paramref name="callerEmployeeId"/> and not yet theirs to see: answer as missing (404).</summary>
	public static bool IsHiddenFrom(this EvrReport report, int? callerEmployeeId) =>
		callerEmployeeId is { } me && report.EmployeeId == me && !ShowsToSubject(report.Status);

	/// <summary>The EVR is about the caller (and so shown without its internal parts).</summary>
	public static bool IsAbout(this EvrReport report, int? callerEmployeeId) =>
		callerEmployeeId is { } me && report.EmployeeId == me;

	/// <summary>The list filter (SQL-translatable): EVRs about the caller only when Issued or Signed.</summary>
	public static IQueryable<EvrReport> ShownTo(this IQueryable<EvrReport> query, int? callerEmployeeId)
	{
		if (callerEmployeeId is not { } me) return query;
		return query.Where(r => r.EmployeeId != me || r.Status == EvrReportStatus.Issued || r.Status == EvrReportStatus.Signed);
	}

	/// <summary>The enrolment list filter: never the caller's own enrolment.</summary>
	public static IQueryable<EvrEnrolment> NotAbout(this IQueryable<EvrEnrolment> query, int? callerEmployeeId)
	{
		if (callerEmployeeId is not { } me) return query;
		return query.Where(e => e.EmployeeId != me);
	}

	/// <summary>The caller's own enrolment: answer as missing (404).</summary>
	public static bool IsHiddenFrom(this EvrEnrolment enrolment, int? callerEmployeeId) =>
		callerEmployeeId is { } me && enrolment.EmployeeId == me;
}
