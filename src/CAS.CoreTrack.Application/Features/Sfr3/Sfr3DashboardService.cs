using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The dashboard read (ruling R7): the CURRENT rows of both imports (BR-SFR3-005), then <see cref="Sfr3Analytics"/>,
/// which does every calculation without data access. "Today" for the default period comes from
/// <see cref="IDateTimeProvider"/> (Asia/Manila).
/// </summary>
public sealed class Sfr3DashboardService(
	IUnitOfWork unitOfWork,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IDateTimeProvider clock) : ISfr3DashboardService
{
	public async Task<ApiResponse<Sfr3DashboardDto>> GetDashboardAsync(Sfr3DashboardRequest request, CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001

		// The validator answers 400 before the action runs; this repeats it for any other caller of the service.
		if (!Sfr3Periods.TryParseGrain(request.Grain, out var grain))
			throw Invalid(nameof(Sfr3DashboardRequest.Grain), Sfr3Periods.GrainMessage);
		if (!Sfr3Periods.TryNormalizePeriod(request.Period, grain, out var period))
			throw Invalid(nameof(Sfr3DashboardRequest.Period), Sfr3Periods.PeriodMessage(grain));

		// BR-SFR3-005: current copies only.
		var aggregates = await executor.ToListAsync(unitOfWork.Repository<ScorecardAggregate>().Query().Where(a => a.IsCurrent), ct);
		var metrics = await executor.ToListAsync(unitOfWork.Repository<PerformanceMetric>().Query().Where(m => m.IsCurrent), ct);

		return ApiResponses.Ok(Sfr3Analytics.Build(aggregates, metrics, grain, period, DateOnly.FromDateTime(clock.Now)));
	}

	private static ValidationException Invalid(string field, string message) =>
		new(new Dictionary<string, string[]> { [field] = [message] });
}
