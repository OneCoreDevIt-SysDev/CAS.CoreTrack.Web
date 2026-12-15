using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// The imported rows (Plan 08 Task 3). Every list reads CURRENT rows only (BR-SFR3-005: older copies are history and are
/// never shown); nothing here changes a figure (BR-SFR3-007). The link sets EmployeeId on one unmatched row and nothing
/// else (BR-SFR3-004, ruling R11). Every method checks BR-SFR3-001 first (<see cref="Sfr3Access"/>).
/// </summary>
public sealed class Sfr3RowService(
	IUnitOfWork unitOfWork,
	IDataTableBuilder dataTable,
	ICurrentUser currentUser,
	IRosterPickerService pickers) : ISfr3RowService
{
	public const string AlreadyLinkedMessage = "This row already has an employee. Only an unmatched row can be linked.";
	public const string NotOnRosterMessage = "The employee is not on the active Team Roster.";
	public const string SelfLinkMessage = "You cannot link a row to yourself. Ask another Administrator, Operations Manager or Business Process Manager.";

	// Sorting and searching run on the DTOs' members (BuildProjectedAsync); search names string members only.
	private static readonly DataTableOptions MetricOptions = new()
	{
		DefaultSortColumn = nameof(Sfr3MetricRowDto.StartOfPeriod),
		SortableColumns =
		[
			nameof(Sfr3MetricRowDto.Id), nameof(Sfr3MetricRowDto.EmployeeId), nameof(Sfr3MetricRowDto.SystemName),
			nameof(Sfr3MetricRowDto.StartOfPeriod), nameof(Sfr3MetricRowDto.Cadence), nameof(Sfr3MetricRowDto.PerformanceScore),
			nameof(Sfr3MetricRowDto.Team), nameof(Sfr3MetricRowDto.SubTeam)
		],
		SearchableColumns =
		[
			nameof(Sfr3MetricRowDto.SystemName), nameof(Sfr3MetricRowDto.Team), nameof(Sfr3MetricRowDto.SubTeam),
			nameof(Sfr3MetricRowDto.Cadence)
		]
	};

	private static readonly DataTableOptions AggregateOptions = new()
	{
		DefaultSortColumn = nameof(Sfr3AggregateRowDto.Month),
		SortableColumns =
		[
			nameof(Sfr3AggregateRowDto.Id), nameof(Sfr3AggregateRowDto.EmployeeId), nameof(Sfr3AggregateRowDto.SystemName),
			nameof(Sfr3AggregateRowDto.Month), nameof(Sfr3AggregateRowDto.Team), nameof(Sfr3AggregateRowDto.SubTeam),
			nameof(Sfr3AggregateRowDto.Color), nameof(Sfr3AggregateRowDto.PerformanceScore), nameof(Sfr3AggregateRowDto.ScorecardCadence)
		],
		SearchableColumns =
		[
			nameof(Sfr3AggregateRowDto.SystemName), nameof(Sfr3AggregateRowDto.Team), nameof(Sfr3AggregateRowDto.SubTeam),
			nameof(Sfr3AggregateRowDto.Color), nameof(Sfr3AggregateRowDto.ScorecardCadence)
		]
	};

	private static readonly DataTableOptions UnmatchedOptions = new()
	{
		DefaultSortColumn = nameof(Sfr3UnmatchedRowDto.Period),
		SortableColumns =
		[
			nameof(Sfr3UnmatchedRowDto.Type), nameof(Sfr3UnmatchedRowDto.Id), nameof(Sfr3UnmatchedRowDto.SystemName),
			nameof(Sfr3UnmatchedRowDto.Team), nameof(Sfr3UnmatchedRowDto.SubTeam), nameof(Sfr3UnmatchedRowDto.Period),
			nameof(Sfr3UnmatchedRowDto.Cadence), nameof(Sfr3UnmatchedRowDto.PerformanceScore)
		],
		SearchableColumns =
		[
			nameof(Sfr3UnmatchedRowDto.SystemName), nameof(Sfr3UnmatchedRowDto.Team), nameof(Sfr3UnmatchedRowDto.SubTeam),
			nameof(Sfr3UnmatchedRowDto.Cadence)
		]
	};

	// ---- read-only lists (ruling R6) -----------------------------------------------------------

	public async Task<ApiResponse<DataTableResponse<Sfr3MetricRowDto>>> GetMetricsAsync(Sfr3MetricTableRequest request,
		CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001

		// BR-SFR3-005: current copies only.
		var rows = unitOfWork.Repository<PerformanceMetric>().Query().Where(m => m.IsCurrent);
		if (request.From is { } from) rows = rows.Where(m => m.StartOfPeriod >= from);
		if (request.To is { } to) rows = rows.Where(m => m.StartOfPeriod <= to);
		if (Filter(request.Cadence) is { } cadence) rows = rows.Where(m => m.Cadence == cadence);
		if (Filter(request.Team) is { } team) rows = rows.Where(m => m.Team == team);

		return ApiResponses.Ok(await dataTable.BuildProjectedAsync(rows.Select(m => new Sfr3MetricRowDto
		{
			Id = m.MetricId,
			EmployeeId = m.EmployeeId,
			SystemName = m.SystemName,
			StartOfPeriod = m.StartOfPeriod,
			Cadence = m.Cadence,
			PerformanceScore = m.PerformanceScore,
			Team = m.Team,
			SubTeam = m.SubTeam,
			Notes = m.Notes,
			ImportBatchId = m.ImportBatchId
		}), request, MetricOptions, ct));
	}

	public async Task<ApiResponse<DataTableResponse<Sfr3AggregateRowDto>>> GetAggregatesAsync(Sfr3AggregateTableRequest request,
		CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001

		// BR-SFR3-005: current copies only.
		var rows = unitOfWork.Repository<ScorecardAggregate>().Query().Where(a => a.IsCurrent);
		if (request.From is { } from) rows = rows.Where(a => a.Month >= from);
		if (request.To is { } to) rows = rows.Where(a => a.Month <= to);
		if (Filter(request.Cadence) is { } cadence) rows = rows.Where(a => a.ScorecardCadence == cadence);
		if (Filter(request.Team) is { } team) rows = rows.Where(a => a.Team == team);

		return ApiResponses.Ok(await dataTable.BuildProjectedAsync(rows.Select(a => new Sfr3AggregateRowDto
		{
			Id = a.AggregateId,
			EmployeeId = a.EmployeeId,
			SystemName = a.SystemName,
			Month = a.Month,
			Team = a.Team,
			SubTeam = a.SubTeam,
			Color = a.Color,
			PerformanceScore = a.PerformanceScore,
			ScorecardCadence = a.ScorecardCadence,
			ImportBatchId = a.ImportBatchId
		}), request, AggregateOptions, ct));
	}

	// ---- unmatched (BR-SFR3-004) ---------------------------------------------------------------

	public async Task<ApiResponse<DataTableResponse<Sfr3UnmatchedRowDto>>> GetUnmatchedAsync(Sfr3UnmatchedTableRequest request,
		CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001
		var type = KnownTypeOrNull(request.Type);

		IQueryable<Sfr3UnmatchedRowDto>? rows = null;
		if (type is null or Sfr3RowTypes.Metrics)
			rows = unitOfWork.Repository<PerformanceMetric>().Query()
				.Where(m => m.IsCurrent && m.EmployeeId == null)
				.Select(m => new Sfr3UnmatchedRowDto
				{
					Type = Sfr3RowTypes.Metrics,
					Id = m.MetricId,
					SystemName = m.SystemName,
					Team = m.Team,
					SubTeam = m.SubTeam,
					Period = m.StartOfPeriod,
					Cadence = m.Cadence,
					PerformanceScore = m.PerformanceScore,
					ImportBatchId = m.ImportBatchId
				});
		if (type is null or Sfr3RowTypes.Aggregates)
		{
			var aggregates = unitOfWork.Repository<ScorecardAggregate>().Query()
				.Where(a => a.IsCurrent && a.EmployeeId == null)
				.Select(a => new Sfr3UnmatchedRowDto
				{
					Type = Sfr3RowTypes.Aggregates,
					Id = a.AggregateId,
					SystemName = a.SystemName,
					Team = a.Team,
					SubTeam = a.SubTeam,
					Period = a.Month,
					Cadence = a.ScorecardCadence,
					PerformanceScore = a.PerformanceScore,
					ImportBatchId = a.ImportBatchId
				});
			// UNION ALL of the two tables; the DataTable sorts, searches and pages over both.
			rows = rows is null ? aggregates : rows.Concat(aggregates);
		}

		return ApiResponses.Ok(await dataTable.BuildProjectedAsync(rows!, request, UnmatchedOptions, ct));
	}

	/// <summary>
	/// BR-SFR3-004 / ruling R11: sets EmployeeId on that one CURRENT row of the named table. The row must still be unmatched
	/// (409 otherwise: a matched row's employee is not edited by hand, BR-SFR3-007) and the employee must have an ACTIVE
	/// Team Roster row (409: a missing or inactive reference) other than the caller (409, ruling R25). Two links of the same
	/// row at the same moment both pass the check and the later save wins (accepted, ruling R26; module doc gotcha). Other
	/// rows with the same name and the roster are untouched,
	/// so the name stays unmatched on the next upload of ANOTHER period until the roster holds it; a re-upload of the same
	/// row keeps the link (ruling R23).
	/// </summary>
	public async Task<ApiResponse> LinkAsync(int id, LinkSfr3RowRequest request, CancellationToken ct = default)
	{
		var actor = await currentUser.Sfr3ActorAsync(ct); // BR-SFR3-001; ADR 0010: a write needs an HRIS id
		var type = KnownTypeOrNull(request.Type)
			?? throw new ValidationException(new Dictionary<string, string[]>
			{
				[nameof(LinkSfr3RowRequest.Type)] = [$"Type must be '{Sfr3RowTypes.Metrics}' or '{Sfr3RowTypes.Aggregates}'."]
			});

		if (type == Sfr3RowTypes.Metrics)
		{
			var row = await unitOfWork.Repository<PerformanceMetric>().GetTrackedAsync(m => m.MetricId == id && m.IsCurrent, ct)
				?? throw NotFoundException.For("Sfr3PerformanceMetric", id);
			await EnsureLinkableAsync(row.EmployeeId, request.EmployeeId, actor, ct);
			row.EmployeeId = request.EmployeeId;
		}
		else
		{
			var row = await unitOfWork.Repository<ScorecardAggregate>().GetTrackedAsync(a => a.AggregateId == id && a.IsCurrent, ct)
				?? throw NotFoundException.For("Sfr3ScorecardAggregate", id);
			await EnsureLinkableAsync(row.EmployeeId, request.EmployeeId, actor, ct);
			row.EmployeeId = request.EmployeeId;
		}

		await unitOfWork.SaveChangesAsync(ct);
		return ApiResponses.Ok("Linked.");
	}

	private async Task EnsureLinkableAsync(int? current, int employeeId, int actor, CancellationToken ct)
	{
		if (current is not null) throw new ConflictException(AlreadyLinkedMessage);
		// BR-SFR3-004, in the spirit of BR-ACC-004 (ruling R25): nobody links an SFR3 row to themselves; the picker never
		// offers the caller, and the endpoint refuses it too.
		if (employeeId == actor) throw new ConflictException(SelfLinkMessage);
		// BR-SFR3-004: the same source as the import's match, an ACTIVE app.EmployeeRosters row (read only).
		if (!await unitOfWork.Repository<EmployeeRoster>().ExistsAsync(r => r.EmployeeId == employeeId && r.IsActive, ct))
			throw new ConflictException(NotOnRosterMessage);
	}

	// ---- the link's employee picker (ruling R18) ------------------------------------------------

	// The Team Roster pickers (ADR 0011) as the record modules use them, under ScopePolicies.Sfr3: Admin, OM and BPM reach
	// every active roster row on an active team (the link itself accepts any active roster row), everyone else none.
	// BR-SFR3-001 first, so a caller outside Admin, OM and BPM gets 403 rather than an empty list. The picker never offers
	// the caller (BR-ACC-004), and the link endpoint refuses a self-link with 409 (ruling R25).

	public async Task<ApiResponse<List<DropDownDto>>> GetLinkDepartmentsAsync(CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001
		return await pickers.GetDepartmentsAsync(ScopePolicies.Sfr3, ct);
	}

	public async Task<ApiResponse<List<DropDownDto>>> GetLinkBusinessUnitsAsync(int departmentId, CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001
		return await pickers.GetBusinessUnitsAsync(ScopePolicies.Sfr3, departmentId, ct);
	}

	public async Task<ApiResponse<List<DropDownDto>>> GetLinkEmployeesAsync(int departmentId, int businessUnitId,
		CancellationToken ct = default)
	{
		await currentUser.EnsureSfr3AccessAsync(ct); // BR-SFR3-001
		return await pickers.GetEmployeesAsync(ScopePolicies.Sfr3, departmentId, businessUnitId, ct);
	}

	// ---- helpers -------------------------------------------------------------------------------

	private static string? Filter(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

	private static string? KnownTypeOrNull(string? type)
	{
		var trimmed = Filter(type)?.ToLowerInvariant();
		return Sfr3RowTypes.IsKnown(trimmed) ? trimmed : null;
	}
}
