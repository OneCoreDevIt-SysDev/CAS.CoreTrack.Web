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
/// Home "Recent activity" for Trainee Attendance (key <c>evr</c>; ruling R30a): every EVR status within the caller's
/// reach (ScopePolicies.Evr), as the other modules' sources, except that an EVR about the caller shows only once it is
/// Issued or Signed (R13 (bt): a subject never learns of their own draft, approval in progress or cancelled EVR here).
/// BR-ACC-009 already withholds Recent activity from agent-only callers (HomeService).
/// <para>
/// It implements <see cref="IRecentActivitySource"/> directly rather than <see cref="RecentActivitySource{T}"/>: the
/// subject exception needs the caller's EmployeeId, which the base class's synchronous <c>Query()</c> cannot await. The
/// order of operations is the base class's (BR-ACC-008): scope first, then project, order on At then RecordId, take.
/// </para>
/// </summary>
public sealed class EvrRecentSource(IRecordScope scope, IQueryExecutor executor, IUnitOfWork unitOfWork, ICurrentUser currentUser)
	: IRecentActivitySource
{
	public string ModuleKey => DashboardModuleKeys.Evr;

	public async Task<IReadOnlyList<RecentActivityRow>> GetRecentAsync(int take, CancellationToken ct = default)
	{
		if (take <= 0) return [];
		var me = await currentUser.GetEmployeeIdAsync(ct) ?? 0;

		// R30a: about me only when Issued or Signed; everything else as the record scope allows.
		var query = unitOfWork.Repository<EvrReport>().Query().Where(r =>
			r.EmployeeId != me || r.Status == EvrReportStatus.Issued || r.Status == EvrReportStatus.Signed);
		var scoped = await scope.ApplyAsync(query, ScopePolicies.Evr, r => r.EmployeeId, ct);
		var ordered = scoped.Select(Project()).OrderByDescending(r => r.At).ThenByDescending(r => r.RecordId);
		return await executor.ToListAsync(ordered.Take(take), ct);
	}

	private Expression<Func<EvrReport, RecentActivityRow>> Project()
	{
		// Names by correlated subquery, in SQL (the view may repeat an employee, so no join).
		var employees = unitOfWork.Repository<VwOperationEmployee>().Query();
		return r => new RecentActivityRow
		{
			RecordId = r.ReportId,
			SubjectName = employees.Where(x => x.EmployeeId == r.EmployeeId)
				.OrderByDescending(x => x.IsActive).Select(x => x.FirstName + " " + x.LastName).FirstOrDefault() ?? string.Empty,
			// The status the EVR is in now names what last happened to it (a reverted EVR is Draft Ready again: "updated").
			Action = r.Status == EvrReportStatus.Signed ? (r.UpdatedBy == r.EmployeeId ? "signed" : "updated")
				: r.Status == EvrReportStatus.Issued ? "issued"
				: r.Status == EvrReportStatus.Approved ? "approved"
				: r.Status == EvrReportStatus.Cancelled ? "cancelled"
				: r.UpdatedAt != null ? "updated" : "created",
			// The trainee signed it: no actor. Otherwise the last writer (ADR 0010: *By is the EmployeeId).
			ActorName = r.Status == EvrReportStatus.Signed && r.UpdatedBy == r.EmployeeId
				? null
				: employees.Where(x => x.EmployeeId == (r.UpdatedBy ?? r.CreatedBy))
					.OrderByDescending(x => x.IsActive).Select(x => x.FirstName + " " + x.LastName).FirstOrDefault(),
			At = r.UpdatedAt ?? r.CreatedAt
		};
	}
}
