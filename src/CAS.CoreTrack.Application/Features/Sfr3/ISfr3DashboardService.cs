using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The SFR3 Analytic Dashboard (Plan 08 Task 4, ruling R7): reads the current imported rows and hands them to the pure
/// <see cref="Sfr3Analytics"/>. Checks BR-SFR3-001 first (<see cref="Sfr3Access"/>).
/// </summary>
public interface ISfr3DashboardService
{
	/// <summary>The dashboard at the request's grain and period (BR-SFR3-002, BR-SFR3-003).</summary>
	Task<ApiResponse<Sfr3DashboardDto>> GetDashboardAsync(Sfr3DashboardRequest request, CancellationToken ct = default);
}
