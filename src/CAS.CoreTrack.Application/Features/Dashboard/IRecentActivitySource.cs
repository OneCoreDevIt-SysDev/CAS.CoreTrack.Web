using System.Linq.Expressions;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Interfaces;

namespace CAS.CoreTrack.Application.Features.Dashboard;

/// <summary>One recent record as a module projects it. Home adds the module key and title.</summary>
public sealed record RecentActivityRow
{
	public int RecordId { get; init; }
	public string SubjectName { get; init; } = string.Empty;

	/// <summary>
	/// What happened, as a past-tense verb the client lower-cases into the sentence: "created",
	/// "signed", "acknowledged", "submitted".
	/// </summary>
	public string Action { get; init; } = string.Empty;

	/// <summary>
	/// Who performed <see cref="Action"/>: an HRIS employee name, projected in SQL like
	/// <see cref="SubjectName"/>. Null when the subject performed it or the actor is unknown. The
	/// client reads "{subject} {action} {module} #{id}" when null, otherwise
	/// "{actor} {action} {module} #{id} for {subject}" (open question (n)).
	/// </summary>
	public string? ActorName { get; init; }

	/// <summary>Manila time (ADR 0009). The source orders by this value, newest first.</summary>
	public DateTime At { get; init; }
}

/// <summary>
/// A module's Recent activity rows (BR-ACC-008). One per module; found by the assembly scan
/// (<see cref="DashboardSourceRegistration"/>). Subclass <see cref="RecentActivitySource{T}"/>
/// rather than implementing this directly: the base is where the record scope is applied.
/// The one exception is <c>EvrRecentSource</c> (Trainee Attendance): it needs the caller's employee id, which the
/// base class's synchronous <c>Query()</c> cannot await, so it repeats the base's scope-then-order flow itself and
/// must be changed together with <see cref="RecentActivitySource{T}"/>.
/// </summary>
public interface IRecentActivitySource
{
	/// <summary>One of <see cref="DashboardModuleKeys"/>.</summary>
	string ModuleKey { get; }

	/// <summary>The caller's <paramref name="take"/> most recent in-scope rows, newest first.</summary>
	Task<IReadOnlyList<RecentActivityRow>> GetRecentAsync(int take, CancellationToken ct = default);
}

/// <summary>
/// BR-ACC-008 for one module: the module's query passes through <see cref="IRecordScope.ApplyAsync{T}"/>
/// under the module's <see cref="ScopePolicy"/> BEFORE it is ordered and limited, so no
/// out-of-scope record is ever listed and hidden rows never take one of the slots.
/// </summary>
/// <typeparam name="T">The module's entity (or projection) the query is over.</typeparam>
public abstract class RecentActivitySource<T>(IRecordScope scope, IQueryExecutor executor) : IRecentActivitySource
{
	public abstract string ModuleKey { get; }

	/// <summary>The module's policy from <see cref="ScopePolicies"/>.</summary>
	protected abstract ScopePolicy Policy { get; }

	/// <summary>The module's AVAILABLE records (ADR 0002: <c>!IsDeleted</c>).</summary>
	protected abstract IQueryable<T> Query();

	/// <summary>The mapped column holding the subject's HRIS EmployeeId.</summary>
	protected abstract Expression<Func<T, int>> SubjectEmployeeId { get; }

	/// <summary>
	/// The mapped column holding the record's STORED department. Required when <see cref="Policy"/> has
	/// <see cref="ScopePolicy.DepartmentLimits"/> (e.g. <see cref="ScopePolicies.PerformanceEvaluation"/>,
	/// BR-PEV-011); null (the default) for a policy without them.
	/// </summary>
	protected virtual Expression<Func<T, int?>>? RecordDepartmentId => null;

	/// <summary>
	/// Translatable member-init projection to the row, e.g.
	/// <c>e =&gt; new RecentActivityRow { RecordId = e.ScorecardId, ..., At = e.UpdatedAt ?? e.CreatedAt }</c>.
	/// Its <see cref="RecentActivityRow.At"/> is the ONLY timestamp: the rows are ordered by it,
	/// so what is shown and what is sorted can never disagree.
	/// </summary>
	protected abstract Expression<Func<T, RecentActivityRow>> Project { get; }

	public async Task<IReadOnlyList<RecentActivityRow>> GetRecentAsync(int take, CancellationToken ct = default)
	{
		if (take <= 0)
			return [];

		// BR-ACC-008: scope first (ADR 0006), then order and limit, so hidden rows take no slot.
		// Ordering on the projected At stays in SQL: EF maps r.At back to the column it was set from.
		var scoped = RecordDepartmentId is { } department
			? await scope.ApplyAsync(Query(), Policy, SubjectEmployeeId, department, ct)
			: await scope.ApplyAsync(Query(), Policy, SubjectEmployeeId, ct);
		// RecordId breaks ties on At, so equal timestamps list in the same order on every load.
		var ordered = scoped.Select(Project).OrderByDescending(r => r.At).ThenByDescending(r => r.RecordId);
		return await executor.ToListAsync(ordered.Take(take), ct);
	}
}
