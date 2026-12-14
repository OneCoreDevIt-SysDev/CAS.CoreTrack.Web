using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The two SFR3 imports and their batches (BR-SFR3-004 to BR-SFR3-006). Every method checks BR-SFR3-001 first
/// (<see cref="Sfr3Access"/>).
/// </summary>
public interface ISfr3ImportService
{
	/// <summary>Imports a Performance Metrics .xlsx; answers the batch with its counts and row issues.</summary>
	Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportMetricsAsync(FileUpload? file, CancellationToken ct = default);

	/// <summary>Imports a Scorecard Aggregate .xlsx; answers the batch with its counts and row issues.</summary>
	Task<ApiResponse<Sfr3ImportBatchDetailDto>> ImportAggregatesAsync(FileUpload? file, CancellationToken ct = default);

	/// <summary>The batches, newest first by default.</summary>
	Task<ApiResponse<DataTableResponse<Sfr3ImportBatchDto>>> GetBatchesAsync(Sfr3ImportBatchTableRequest request,
		CancellationToken ct = default);

	/// <summary>One batch with its row issues; 404 when there is none.</summary>
	Task<ApiResponse<Sfr3ImportBatchDetailDto>> GetBatchAsync(int id, CancellationToken ct = default);
}
