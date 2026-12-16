using System.Linq.Expressions;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Features.Dashboard;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Home "Awaiting your signature" for Trainee Attendance (key <c>evr</c>, docs/ADDING-A-MODULE.md "Home sources"): the
/// caller's own Issued EVRs without their trainee signature (R13 (bs)). SQL-translatable: the signature test is an
/// EXISTS on evr.ReportSignatures.
/// </summary>
public sealed class EvrAwaitingSource(ICurrentUser currentUser, IQueryExecutor executor, IUnitOfWork unitOfWork)
	: AwaitingSignatureSource<EvrReport>(currentUser, executor)
{
	public override string ModuleKey => DashboardModuleKeys.Evr;

	protected override IQueryable<EvrReport> Query() => unitOfWork.Repository<EvrReport>().Query();

	protected override Expression<Func<EvrReport, int>> SubjectEmployeeId => r => r.EmployeeId;

	protected override Expression<Func<EvrReport, bool>> AwaitingEmployeeSignature =>
		r => r.Status == EvrReportStatus.Issued && !r.Signatures.Any(s => s.Role == EvrSignatureRole.Trainee);
}

/// <summary>
/// Home "Recent activity" for Trainee Attendance (key <c>evr</c>): Issued and Signed EVRs within the caller's reach
/// (ScopePolicies.Evr). Only Issued and Signed rows feed it: an Agent's reach is their own EVRs, and BR-EVR-001 (R13 (bt))
/// shows an Agent their Issued and Signed EVRs only - the source cannot tell an Agent from a lead, so it never lists a
/// draft, an approval in progress or a cancelled EVR to anyone.
/// </summary>
public sealed class EvrRecentSource(IRecordScope scope, IQueryExecutor executor, IUnitOfWork unitOfWork)
	: RecentActivitySource<EvrReport>(scope, executor)
{
	public override string ModuleKey => DashboardModuleKeys.Evr;

	protected override ScopePolicy Policy => ScopePolicies.Evr;

	protected override IQueryable<EvrReport> Query() =>
		unitOfWork.Repository<EvrReport>().Query()
			.Where(r => r.Status == EvrReportStatus.Issued || r.Status == EvrReportStatus.Signed);

	protected override Expression<Func<EvrReport, int>> SubjectEmployeeId => r => r.EmployeeId;

	protected override Expression<Func<EvrReport, RecentActivityRow>> Project
	{
		get
		{
			// Names by correlated subquery, in SQL (the view may repeat an employee, so no join).
			var employees = unitOfWork.Repository<VwOperationEmployee>().Query();
			return r => new RecentActivityRow
			{
				RecordId = r.ReportId,
				SubjectName = employees.Where(x => x.EmployeeId == r.EmployeeId)
					.OrderByDescending(x => x.IsActive).Select(x => x.FirstName + " " + x.LastName).FirstOrDefault() ?? string.Empty,
				Action = r.Status == EvrReportStatus.Signed
					? (r.UpdatedBy == r.EmployeeId ? "signed" : "updated")
					: "issued",
				// The trainee signed it: no actor. Otherwise the last writer (ADR 0010: *By is the EmployeeId).
				ActorName = r.Status == EvrReportStatus.Signed && r.UpdatedBy == r.EmployeeId
					? null
					: employees.Where(x => x.EmployeeId == (r.UpdatedBy ?? r.CreatedBy))
						.OrderByDescending(x => x.IsActive).Select(x => x.FirstName + " " + x.LastName).FirstOrDefault(),
				At = r.UpdatedAt ?? r.CreatedAt
			};
		}
	}
}
