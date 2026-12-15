using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// One detection run's decisions for one trainee: <see cref="Detection"/> (occurrences, counters, level, events) and
/// <see cref="Drafts"/> (EVR drafts). In <see cref="Drafts"/>, <see cref="EvrTraineePlanner.NewEventRef"/> stands for
/// <see cref="ReconcileResult.NewEvent"/>, which has no id until the save.
/// </summary>
public sealed record TraineePlan(ReconcileResult Detection, DraftPlan Drafts);

/// <summary>
/// BR-EVR-003: composes <see cref="EvrReconciler"/> and <see cref="EvrDraftPlanner"/> exactly as the old
/// Persistence/Applications/EvrDetectionService.cs did between the two calls: the reconciler's withdraw and flag lists
/// are applied to the events' statuses (:271-281), the new event joins as Pending under <see cref="NewEventRef"/>
/// (:283-302, :331, :337), and the draft planner sees every event with its updated status (:342-344). Pure: the
/// service applies both results in one save.
/// </summary>
public static class EvrTraineePlanner
{
	/// <summary>The planner ref of the level event this run creates (EvrDetectionService.cs:331).</summary>
	public const int NewEventRef = -1;

	/// <param name="daily">The trainee's days up to the cutoff (<see cref="EvrDetection.ClassifyDays"/>); empty when the cutoff is before the window starts.</param>
	/// <param name="existingOccurrences">The enrolment's occurrences.</param>
	/// <param name="existingEvents">The enrolment's level events, every status.</param>
	/// <param name="reports">The enrolment's non-manual EVRs, every status (Cancelled included).</param>
	/// <param name="rules">The enrolment's rule set.</param>
	public static TraineePlan Plan(
		IReadOnlyList<DayResult> daily,
		IReadOnlyList<ExistingOccurrence> existingOccurrences,
		IReadOnlyList<ExistingEvent> existingEvents,
		IReadOnlyList<PlannerReport> reports,
		RuleSetSnapshot rules)
	{
		var detection = EvrReconciler.Reconcile(daily, existingOccurrences, existingEvents, rules);

		var events = existingEvents
			.Select(e => new PlannerEvent(e.Id, e.Level, StatusAfter(e, detection)))
			.ToList();
		if (detection.NewEvent is { } created)
			events.Add(new PlannerEvent(NewEventRef, created.Level, EvrLevelEventStatus.Pending));

		var drafts = EvrDraftPlanner.Plan(events, reports);

		// EvrDetectionService.cs:390-391: only an event at the trainee's current level takes the current counts; the
		// event created this run already has them. Filtered here so the service applies RefreshEventRefs as given.
		var levelOf = events.ToDictionary(e => e.Ref, e => e.Level);
		var refresh = drafts.RefreshEventRefs
			.Where(r => r != NewEventRef && levelOf.TryGetValue(r, out var level) && level == detection.Level.Level)
			.ToList();

		return new TraineePlan(detection, drafts with { RefreshEventRefs = refresh });
	}

	private static string StatusAfter(ExistingEvent e, ReconcileResult detection) =>
		detection.EventIdsToWithdraw.Contains(e.Id) ? EvrLevelEventStatus.Withdrawn
		: detection.EventIdsToFlag.Contains(e.Id) ? EvrLevelEventStatus.NeedsReview
		: e.Status;
}
