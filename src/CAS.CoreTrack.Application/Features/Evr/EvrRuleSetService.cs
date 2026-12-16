using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-006: rule set versions are listed by anyone with <c>evr.view</c> and created (never edited) by
/// <c>evr.settings</c> (Admin). Port of the old portal's EvrRuleSetService; the validation is 2a's
/// <see cref="EvrRuleSetValidator"/> (it reads "today", so it runs here, not in a FluentValidation validator).
/// </summary>
public sealed class EvrRuleSetService(
	IUnitOfWork uow,
	IQueryExecutor executor,
	ICurrentUser currentUser,
	IDateTimeProvider clock) : IEvrRuleSetService
{
	public const string NoActiveMessage = "No rule set is effective today.";
	public const string VersionRaceMessage = "Another rule set version was created at the same time. Reload and try again.";

	public async Task<ApiResponse<List<EvrRuleSetDto>>> GetAllAsync(CancellationToken ct = default)
	{
		var catalogue = await EvrRuleCatalogue.LoadAsync(uow, executor, ct);
		return ApiResponses.Ok(catalogue.All.OrderByDescending(s => s.Version).Select(ToDto).ToList());
	}

	/// <summary>The global set effective today (R12: a set with no department map row).</summary>
	public async Task<ApiResponse<EvrRuleSetDto>> GetActiveAsync(CancellationToken ct = default)
	{
		var catalogue = await EvrRuleCatalogue.LoadAsync(uow, executor, ct);
		var active = catalogue.Resolve(null, DateOnly.FromDateTime(clock.Now)) ?? throw new NotFoundException(NoActiveMessage);
		return ApiResponses.Ok(ToDto(active));
	}

	public async Task<ApiResponse<EvrRuleSetDto>> CreateAsync(CreateEvrRuleSetRequest request, CancellationToken ct = default)
	{
		// Rule sets bind every future enrolment: only an All-reach type, whatever the grant (evr.settings is Admin only).
		await currentUser.EnsureReachesAllAsync(ct);
		var actor = await currentUser.ActorAsync(ct);
		var now = clock.Now;

		// BR-EVR-006: every error at once, the old messages.
		var errors = EvrRuleSetValidator.Validate(new EvrRuleSetInput(
			request.EffectiveDate, request.GraceMinutes, request.SettlementDays, request.ScoreWeightPercent,
			request.Levels?.Select(l => new EvrRuleLevelInput(
				l.Level, l.MinAbsences, l.MinLateCount, l.MinLateMinutesExclusive, l.ScorePercent, l.SanctionName)).ToList()),
			DateOnly.FromDateTime(now));
		if (errors.Count > 0)
			throw new ValidationException(new Dictionary<string, string[]> { ["RuleSet"] = [.. errors] });

		var versions = await executor.ToListAsync(uow.Repository<EvrRuleSet>().Query().Select(s => s.Version), ct);
		var ruleSet = new EvrRuleSet
		{
			Version = versions.Count == 0 ? 1 : versions.Max() + 1,
			EffectiveDate = request.EffectiveDate,
			GraceMinutes = request.GraceMinutes,
			SettlementDays = request.SettlementDays,
			ScoreWeightPercent = request.ScoreWeightPercent,
			// Stored, never read (open question (bp)).
			DraftOnSameLevelOccurrence = request.DraftOnSameLevelOccurrence,
			IsActive = true,
			// R16: not stamped by the interceptor (CreatedBy is).
			CreatedAt = now,
			Levels = request.Levels!.OrderBy(l => l.Level).Select(l => new EvrRuleLevel
			{
				Level = l.Level,
				MinAbsences = l.MinAbsences,
				MinLateCount = l.MinLateCount,
				MinLateMinutesExclusive = l.MinLateMinutesExclusive,
				ScorePercent = l.ScorePercent,
				SanctionName = l.SanctionName!.Trim(),
				CertificationEffectText = string.IsNullOrWhiteSpace(l.CertificationEffectText) ? null : l.CertificationEffectText.Trim()
			}).ToList()
		};

		try
		{
			await uow.ExecuteInTransactionAsync(async () =>
			{
				await uow.Repository<EvrRuleSet>().AddAsync(ruleSet, ct);
				await uow.SaveChangesAsync(ct);
				await uow.Repository<EvrHistory>().AddAsync(EvrHistories.Create(EvrHistoryEntity.RuleSet, ruleSet.RuleSetId, "Created",
					new { ruleSet.Version, ruleSet.EffectiveDate }, actor, now), ct);
				await uow.SaveChangesAsync(ct);
			}, ct);
		}
		catch (UniqueConstraintException e) when (e.Is("UQ_RuleSets_Version") || e.ConstraintName is null)
		{
			uow.DiscardChanges();
			throw new ConflictException(VersionRaceMessage);
		}

		return ApiResponses.Ok(ToDto(ruleSet), $"Rule set version {ruleSet.Version} created.");
	}

	internal static EvrRuleSetDto ToDto(EvrRuleSet set) => new()
	{
		RuleSetId = set.RuleSetId,
		Version = set.Version,
		EffectiveDate = set.EffectiveDate,
		GraceMinutes = set.GraceMinutes,
		SettlementDays = set.SettlementDays,
		ScoreWeightPercent = set.ScoreWeightPercent,
		DraftOnSameLevelOccurrence = set.DraftOnSameLevelOccurrence,
		IsActive = set.IsActive,
		CreatedAt = set.CreatedAt,
		DepartmentIds = set.DepartmentMaps.Select(m => m.DepartmentId).Order().ToList(),
		Levels = set.Levels.OrderBy(l => l.Level).Select(ToDto).ToList()
	};

	internal static EvrRuleLevelDto ToDto(EvrRuleLevel level) => new()
	{
		Level = level.Level,
		MinAbsences = level.MinAbsences,
		MinLateCount = level.MinLateCount,
		MinLateMinutesExclusive = level.MinLateMinutesExclusive,
		ScorePercent = level.ScorePercent,
		SanctionName = level.SanctionName,
		CertificationEffectText = level.CertificationEffectText
	};
}
