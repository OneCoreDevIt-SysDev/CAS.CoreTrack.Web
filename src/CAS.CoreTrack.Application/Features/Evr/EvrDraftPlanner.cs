using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

// Inputs and outputs of EvrDraftPlanner. Ported from the old portal's Core/Helpers/EvrAttendance/EvrDraftPlanner.cs:3-21,
// with DeleteReportIds replaced by CancelDrafts (ruling R11, BR-EVR-008: no evr.Reports row is ever removed).

/// <summary>A level event. <see cref="Ref"/> is its id, or <see cref="EvrTraineePlanner.NewEventRef"/> for one created this run.</summary>
public sealed record PlannerEvent(int Ref, int Level, string Status);

/// <summary>
/// One of the trainee's non-manual EVRs (every status, Cancelled included). <see cref="EventRef"/> is the linked
/// level event's id (<c>Reports.LevelEventId</c>).
/// </summary>
public sealed record PlannerReport(int Id, int? EventRef, string Status, bool NeedsReview, string? SupersededLevels, string ReferenceCode);

/// <summary>
/// A replaceable DRAFT- draft that detection cancels as the system actor (ruling R11): Status Cancelled,
/// <c>CancelReason</c> = <see cref="Reason"/>, <c>CancelledBy</c> NULL, history action DraftCancelled, counted in
/// <c>DetectionRuns.DraftsRemoved</c>; its notes stay.
/// </summary>
public sealed record DraftCancellation(int ReportId, string Reason);

/// <summary>
/// What one run changes for one trainee's EVR drafts (all ids, applied in the same save).
/// </summary>
/// <param name="CreateForEventRefs">Pending events that get a new <c>Draft Ready</c> DRAFT- EVR.</param>
/// <param name="CancelDrafts">Drafts detection cancels (superseded by a higher level, or their event withdrawn).</param>
/// <param name="WithdrawEventRefs">Lower Pending events a higher level supersedes: they become Withdrawn.</param>
/// <param name="FlagReportIds">EVRs to flag <c>NeedsReview = 1</c> (subject to <see cref="EvrReviewRules.ShouldReflag"/>).</param>
/// <param name="UpdateReportIds">Existing drafts whose <c>SupersededLevels</c> changes to <see cref="SupersededLevelsByEventRef"/>.</param>
/// <param name="SupersededLevelsByEventRef">Final superseded-levels text for every created or updated draft, keyed by event ref.</param>
/// <param name="RefreshEventRefs">
/// Surviving Pending events whose snapshot follows the current counts: those with no EVR yet or a replaceable DRAFT-
/// draft, not those with a reverted (EVR-) EVR. The old service refreshed only an event at the trainee's current
/// level and not one created this run (Persistence/Applications/EvrDetectionService.cs:381-386).
/// </param>
/// <param name="RefreshReportIds">The replaceable drafts of those events: their snapshot is re-copied from the event.</param>
public sealed record DraftPlan(
	IReadOnlyList<int> CreateForEventRefs,
	IReadOnlyList<DraftCancellation> CancelDrafts,
	IReadOnlyList<int> WithdrawEventRefs,
	IReadOnlyList<int> FlagReportIds,
	IReadOnlyList<int> UpdateReportIds,
	IReadOnlyDictionary<int, string> SupersededLevelsByEventRef,
	IReadOnlyList<int> RefreshEventRefs,
	IReadOnlyList<int> RefreshReportIds);

/// <summary>
/// BR-EVR-003: keeps one EVR per live level event. Pure: the detection service loads the trainee's events (statuses
/// after the reconciler's withdraw / flag) and EVRs, calls this, and applies the result in the same save. Ported from
/// the old portal's Core/Helpers/EvrAttendance/EvrDraftPlanner.cs:23-138. CHANGED (ruling R11): where the old planner
/// listed drafts to delete, this lists drafts to cancel with the reason; the decisions are otherwise the old ones.
/// </summary>
public static class EvrDraftPlanner
{
	/// <summary>R11: the cancel reason of a draft whose level event a correction withdrew.</summary>
	public const string WithdrawnReason = "Withdrawn by detection";

	/// <summary>R11: the cancel reason of a draft a higher level superseded, "Superseded by Level {N}".</summary>
	public static string SupersededReason(int level) => $"Superseded by Level {level}";

	public static DraftPlan Plan(IReadOnlyList<PlannerEvent> events, IReadOnlyList<PlannerReport> reports)
	{
		// EvrDraftPlanner.cs:29-32 (UX_Reports_LevelEventId: at most one EVR per event).
		var reportByEvent = reports
			.Where(r => r.EventRef is not null)
			.GroupBy(r => r.EventRef!.Value)
			.ToDictionary(g => g.Key, g => g.First());

		var create = new List<int>();
		var cancel = new List<DraftCancellation>();
		var withdraw = new List<int>();
		var flag = new List<int>();
		var update = new List<int>();
		var refreshEvents = new List<int>();
		var refreshReports = new List<int>();
		var supersededSets = new Dictionary<int, SortedSet<int>>();
		var supersededText = new Dictionary<int, string>();

		var pending = events.Where(e => e.Status == EvrLevelEventStatus.Pending).OrderBy(e => e.Level).ToList();
		var top = pending.LastOrDefault();

		// EvrDraftPlanner.cs:47-65: a higher level supersedes every lower level whose EVR is still a draft (or not yet
		// drafted). An approved/issued lower EVR stays on record: its event is Consumed, not Pending.
		if (top is not null)
		{
			foreach (var lower in pending.Where(e => e.Level < top.Level))
			{
				reportByEvent.TryGetValue(lower.Ref, out var lowerReport);
				if (lowerReport is not null && !IsDraft(lowerReport)) continue;

				withdraw.Add(lower.Ref);
				var set = SetFor(supersededSets, top.Ref);
				set.Add(lower.Level);
				if (lowerReport is not null)
				{
					cancel.Add(new DraftCancellation(lowerReport.Id, SupersededReason(top.Level)));
					foreach (var level in Parse(lowerReport.SupersededLevels)) set.Add(level);
				}
			}
		}

		// EvrDraftPlanner.cs:67-78: a withdrawn event takes its draft with it.
		foreach (var withdrawn in events.Where(e => e.Status == EvrLevelEventStatus.Withdrawn))
		{
			if (!reportByEvent.TryGetValue(withdrawn.Ref, out var report)) continue;
			if (IsDraft(report))
			{
				if (cancel.All(c => c.ReportId != report.Id)) cancel.Add(new DraftCancellation(report.Id, WithdrawnReason));
			}
			// A reverted EVR keeps its permanent number: OPS cancels it, detection never does.
			else if (string.Equals(report.Status, EvrReportStatus.DraftReady, StringComparison.OrdinalIgnoreCase) && !report.NeedsReview)
				flag.Add(report.Id);
		}

		// EvrDraftPlanner.cs:80-86: a correction lowered the level below an EVR that was already acted on: flag it.
		foreach (var review in events.Where(e => e.Status == EvrLevelEventStatus.NeedsReview))
		{
			if (reportByEvent.TryGetValue(review.Ref, out var report) && !report.NeedsReview
				&& !string.Equals(report.Status, EvrReportStatus.Cancelled, StringComparison.OrdinalIgnoreCase))
				flag.Add(report.Id);
		}

		// EvrDraftPlanner.cs:88-117: surviving pending events: draft the ones without an EVR; refresh replaceable drafts;
		// carry superseded levels onto drafts.
		foreach (var live in pending.Where(e => !withdraw.Contains(e.Ref)))
		{
			supersededSets.TryGetValue(live.Ref, out var set);

			if (!reportByEvent.TryGetValue(live.Ref, out var report))
			{
				create.Add(live.Ref);
				refreshEvents.Add(live.Ref);
				if (set is { Count: > 0 }) supersededText[live.Ref] = Format(set);
				continue;
			}

			if (IsDraft(report))
			{
				refreshEvents.Add(live.Ref);
				refreshReports.Add(report.Id);
			}

			if (set is null || !IsDraft(report)) continue;

			foreach (var level in Parse(report.SupersededLevels)) set.Add(level);
			var merged = Format(set);
			if (merged != report.SupersededLevels)
			{
				update.Add(report.Id);
				supersededText[live.Ref] = merged;
			}
		}

		return new DraftPlan(create, cancel, withdraw, flag, update, supersededText, refreshEvents, refreshReports);
	}

	/// <summary>A replaceable draft: Draft Ready and still holding a DRAFT- code (EvrDraftPlanner.cs:122-123).</summary>
	public static bool IsReplaceableDraft(string? status, string? referenceCode) =>
		string.Equals(status, EvrReportStatus.DraftReady, StringComparison.OrdinalIgnoreCase) && EvrReferenceCode.IsDraft(referenceCode);

	private static bool IsDraft(PlannerReport r) => IsReplaceableDraft(r.Status, r.ReferenceCode);

	// EvrDraftPlanner.cs:125-129.
	private static SortedSet<int> SetFor(Dictionary<int, SortedSet<int>> sets, int key)
	{
		if (!sets.TryGetValue(key, out var set)) sets[key] = set = new SortedSet<int>();
		return set;
	}

	// EvrDraftPlanner.cs:131-135.
	private static IEnumerable<int> Parse(string? levels) =>
		(levels ?? string.Empty)
			.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(s => int.TryParse(s, out var n) ? n : 0)
			.Where(n => n > 0);

	// EvrDraftPlanner.cs:137.
	private static string Format(IEnumerable<int> levels) => string.Join(",", levels.OrderBy(l => l));
}
