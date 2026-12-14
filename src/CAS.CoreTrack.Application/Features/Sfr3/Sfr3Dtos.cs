using CAS.CoreTrack.Application.Common.Models;
using FluentValidation;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// Which table an imported row is in, as the API names it: the import routes (<c>imports/metrics</c>,
/// <c>imports/aggregates</c>), the unmatched list's <c>type</c> and the link request's <c>type</c> (ruling R11: the
/// plan route <c>unmatched/{id}/link</c> carries the table in the body, so the id is never ambiguous).
/// </summary>
public static class Sfr3RowTypes
{
	public const string Metrics = "metrics";
	public const string Aggregates = "aggregates";

	public static bool IsKnown(string? type) => type is Metrics or Aggregates;
}

/// <summary>A Performance Metrics row as the read-only list shows it (old PerformanceMetricSection columns).</summary>
public sealed record Sfr3MetricRowDto
{
	public int Id { get; init; }
	public int? EmployeeId { get; init; }
	public string SystemName { get; init; } = string.Empty;
	public DateOnly StartOfPeriod { get; init; }
	public string Cadence { get; init; } = string.Empty;
	public decimal? PerformanceScore { get; init; }
	public string Team { get; init; } = string.Empty;
	public string? SubTeam { get; init; }
	public string? Notes { get; init; }
	public int? ImportBatchId { get; init; }
}

/// <summary>A Scorecard Aggregate row as the read-only list shows it (old ScorecardAggregateSection columns, Color included).</summary>
public sealed record Sfr3AggregateRowDto
{
	public int Id { get; init; }
	public int? EmployeeId { get; init; }
	public string SystemName { get; init; } = string.Empty;
	public DateOnly Month { get; init; }
	public string Team { get; init; } = string.Empty;
	public string? SubTeam { get; init; }

	/// <summary>As imported; shown in this table only, never a band (ruling R9, BR-SFR3-002).</summary>
	public string? Color { get; init; }
	public decimal? PerformanceScore { get; init; }
	public string ScorecardCadence { get; init; } = string.Empty;
	public int? ImportBatchId { get; init; }
}

/// <summary>A current imported row with no employee id (BR-SFR3-004), from either table.</summary>
public sealed record Sfr3UnmatchedRowDto
{
	/// <summary><see cref="Sfr3RowTypes"/>: which table <see cref="Id"/> is in (MetricId or AggregateId).</summary>
	public string Type { get; init; } = string.Empty;
	public int Id { get; init; }
	public string SystemName { get; init; } = string.Empty;
	public string Team { get; init; } = string.Empty;
	public string? SubTeam { get; init; }

	/// <summary>StartOfPeriod (metrics) or Month (aggregates).</summary>
	public DateOnly Period { get; init; }

	/// <summary>Cadence (metrics) or ScorecardCadence (aggregates).</summary>
	public string Cadence { get; init; } = string.Empty;
	public decimal? PerformanceScore { get; init; }
	public int? ImportBatchId { get; init; }
}

/// <summary>
/// The two read-only lists' filters (ruling R6): current rows only (BR-SFR3-005), period range inclusive, exact cadence
/// and team, and the DataTable search over the text columns.
/// </summary>
public class Sfr3RowTableRequest : DataTableRequest
{
	public DateOnly? From { get; set; }
	public DateOnly? To { get; set; }
	public string? Cadence { get; set; }
	public string? Team { get; set; }
}

/// <summary><c>GET api/sfr3/metrics</c>; newest period first by default.</summary>
public sealed class Sfr3MetricTableRequest : Sfr3RowTableRequest
{
	public Sfr3MetricTableRequest()
	{
		SortColumn = nameof(Sfr3MetricRowDto.StartOfPeriod);
		SortDirection = "desc";
	}
}

/// <summary><c>GET api/sfr3/aggregates</c>; newest month first by default.</summary>
public sealed class Sfr3AggregateTableRequest : Sfr3RowTableRequest
{
	public Sfr3AggregateTableRequest()
	{
		SortColumn = nameof(Sfr3AggregateRowDto.Month);
		SortDirection = "desc";
	}
}

/// <summary><c>GET api/sfr3/unmatched</c>: <see cref="Type"/> narrows to one table (null = both).</summary>
public sealed class Sfr3UnmatchedTableRequest : DataTableRequest
{
	public Sfr3UnmatchedTableRequest()
	{
		SortColumn = nameof(Sfr3UnmatchedRowDto.Period);
		SortDirection = "desc";
	}

	/// <summary><see cref="Sfr3RowTypes"/>, or null for both tables.</summary>
	public string? Type { get; set; }
}

/// <summary>
/// <c>POST api/sfr3/unmatched/{id}/link</c> (BR-SFR3-004, ruling R11): which table the id is in, and the employee to set
/// on that row only.
/// </summary>
public sealed class LinkSfr3RowRequest
{
	/// <summary><see cref="Sfr3RowTypes.Metrics"/> or <see cref="Sfr3RowTypes.Aggregates"/>.</summary>
	public string Type { get; set; } = string.Empty;
	public int EmployeeId { get; set; }
}

public sealed class LinkSfr3RowRequestValidator : AbstractValidator<LinkSfr3RowRequest>
{
	public LinkSfr3RowRequestValidator()
	{
		RuleFor(r => r.Type).Must(Sfr3RowTypes.IsKnown)
			.WithMessage($"Type must be '{Sfr3RowTypes.Metrics}' or '{Sfr3RowTypes.Aggregates}'.");
		RuleFor(r => r.EmployeeId).GreaterThan(0);
	}
}

public sealed class Sfr3UnmatchedTableRequestValidator : AbstractValidator<Sfr3UnmatchedTableRequest>
{
	public Sfr3UnmatchedTableRequestValidator()
	{
		RuleFor(r => r.Type).Must(t => t is null || Sfr3RowTypes.IsKnown(t))
			.WithMessage($"Type must be '{Sfr3RowTypes.Metrics}', '{Sfr3RowTypes.Aggregates}' or empty.");
	}
}
