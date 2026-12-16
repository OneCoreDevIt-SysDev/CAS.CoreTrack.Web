using CAS.CoreTrack.Application.Common.Models;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The Tracker, Trainee Detail and the enrolment writes (old EvrTraineeQueryService and EvrEnrolmentService).
/// Every read and write goes through <c>ScopePolicies.Evr</c> (BR-EVR-001): a trainee outside the caller's reach is 404.
/// </summary>
public interface IEvrTraineeService
{
	/// <summary>The Tracker rows in the caller's reach, with the level tiles. An Agent gets no rows (open question (bt)).</summary>
	Task<ApiResponse<EvrTrackerDto>> GetTrackerAsync(EvrTrackerFilter filter, CancellationToken ct = default);

	/// <summary>The caller's <c>evr.*</c> capabilities, for button state.</summary>
	Task<ApiResponse<EvrCapabilitiesDto>> GetCapabilitiesAsync(CancellationToken ct = default);

	Task<ApiResponse<EvrTraineeDetailDto>> GetDetailAsync(int enrolmentId, CancellationToken ct = default);

	/// <summary>Day by day: every shift date of the window up to today, classified (BR-EVR-003).</summary>
	Task<ApiResponse<List<EvrTraineeDayDto>>> GetDaysAsync(int enrolmentId, CancellationToken ct = default);

	/// <summary>Add a trainee, or reinstate an Excluded enrolment of the same start date (BR-EVR-008).</summary>
	Task<ApiResponse<EvrEnrolmentResultDto>> EnrolAsync(EnrolEvrTraineeRequest request, CancellationToken ct = default);

	/// <summary>Remove from the Tracker: Status Excluded, Pending level events Withdrawn, nothing deleted (BR-EVR-008).</summary>
	Task<ApiResponse> ExcludeAsync(int enrolmentId, ExcludeEvrTraineeRequest request, CancellationToken ct = default);

	/// <summary>Move the window end out by 1 to 90 days.</summary>
	Task<ApiResponse> ExtendAsync(int enrolmentId, ExtendEvrTraineeRequest request, CancellationToken ct = default);

	/// <summary>Add a trainee remark (any enrolment status).</summary>
	Task<ApiResponse<EvrTraineeRemarkDto>> AddRemarkAsync(int enrolmentId, AddEvrRemarkRequest request, CancellationToken ct = default);
}

/// <summary>Detection runs (BR-EVR-003, BR-EVR-005; ruling R5: on demand only).</summary>
public interface IEvrDetectionService
{
	/// <summary>
	/// One run: auto-enrolment, then one atomic save per active enrolment in scope, then the run row, then the Level 4
	/// alerts (never failing the run). 409 while another run is Running.
	/// </summary>
	Task<ApiResponse<EvrDetectionRunDto>> RunAsync(RunEvrDetectionRequest request, CancellationToken ct = default);

	/// <summary>The 50 most recent runs, newest first.</summary>
	Task<ApiResponse<List<EvrDetectionRunDto>>> GetRunsAsync(CancellationToken ct = default);

	Task<ApiResponse<EvrDetectionRunDto>> GetRunAsync(int detectionRunId, CancellationToken ct = default);
}

/// <summary>Rule set versions (BR-EVR-006): read, and a new version per change. No endpoint edits a version or the map.</summary>
public interface IEvrRuleSetService
{
	/// <summary>Every version, newest first, with its levels and mapped departments.</summary>
	Task<ApiResponse<List<EvrRuleSetDto>>> GetAllAsync(CancellationToken ct = default);

	/// <summary>The global set in effect today (R12 without a department).</summary>
	Task<ApiResponse<EvrRuleSetDto>> GetActiveAsync(CancellationToken ct = default);

	/// <summary>A new version: highest + 1, active, never changing an existing enrolment, EVR or summary.</summary>
	Task<ApiResponse<EvrRuleSetDto>> CreateAsync(CreateEvrRuleSetRequest request, CancellationToken ct = default);
}

/// <summary>The Certification Summary report and the Admin recompute (old EvrCertificationService).</summary>
public interface IEvrCertificationService
{
	/// <summary>Frozen summaries plus live rows for trainees still in their period, in the caller's reach.</summary>
	Task<ApiResponse<List<EvrCertificationRowDto>>> ListAsync(EvrCertificationFilter filter, CancellationToken ct = default);

	Task<ApiResponse<EvrCertificationDetailDto>> GetAsync(int enrolmentId, CancellationToken ct = default);

	/// <summary>Re-evaluates a frozen summary from attendance; RecomputeCount + 1, LastRecomputed* set, history kept.</summary>
	Task<ApiResponse<EvrCertificationDetailDto>> RecomputeAsync(int enrolmentId, RecomputeEvrCertificationRequest request,
		CancellationToken ct = default);
}
