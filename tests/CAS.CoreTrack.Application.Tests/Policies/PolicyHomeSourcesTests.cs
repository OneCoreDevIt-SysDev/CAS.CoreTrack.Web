using CAS.CoreTrack.Application.Features.Dashboard;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Tests.Scorecard;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Tests.Policies.PolicyDb;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>
/// Policies' Home pieces on SQLite (relational, so a projection or the required set that does not translate fails
/// here): awaiting signature (BR-ACC-007, ruling R11), recent activity (BR-ACC-008) and the Policy acknowledgement tile
/// (BR-ACC-009, ruling R12), all through the real RecordScope under ScopePolicies.Policy.
/// </summary>
public sealed class PolicyHomeSourcesTests : PolicyTestBase
{
	private async Task<TResult> HomeAsync<TSource, TResult>(int? employeeId, Func<TSource, Task<TResult>> call)
		where TSource : class
	{
		await using var request = Pol.Request(employeeId);
		var source = request.ServiceProvider.GetServices<TSource>()
			.Single(s => s is PolicyAwaitingSource or PolicyRecentSource or PolicyAcknowledgementTileSource);
		return await call(source);
	}

	private Task<HomeTileValue> TileAsync(int employeeId) => HomeAsync<IHomeTileSource, HomeTileValue>(employeeId, s => s.GetAsync());

	private Task<int> AwaitingAsync(int? employeeId) => HomeAsync<IAwaitingSignatureSource, int>(employeeId, s => s.CountAsync());

	private Task<IReadOnlyList<RecentActivityRow>> RecentAsync(int employeeId) =>
		HomeAsync<IRecentActivitySource, IReadOnlyList<RecentActivityRow>>(employeeId, s => s.GetRecentAsync(8));

	[Fact]
	public async Task BR_ACC_007_policy_awaiting_counts_only_my_unacknowledged_assigned_live_documents()
	{
		var department = await CreateIdAsync(ToDepartments(Department19));
		var team = await CreateIdAsync(ToBusinessUnits(RosterAlpha));
		await CreateIdAsync(ToDepartments(Department7));                // not mine
		var deleted = await CreateIdAsync(ToEmployees(Agent10));
		await As(PolicyDb.Admin, s => s.DeleteAsync(deleted));          // deleted: nothing

		Assert.Equal(2, await AwaitingAsync(Agent10));
		await AcknowledgeAsync(Agent10, department);
		Assert.Equal(1, await AwaitingAsync(Agent10));
		await AcknowledgeAsync(Agent10, team);
		Assert.Equal(0, await AwaitingAsync(Agent10));

		Assert.Equal(1, await AwaitingAsync(Dl19));  // the department document only (Dl19 is not on roster team 500)
		Assert.Equal(0, await AwaitingAsync(null));  // a login with no employee id
	}

	[Fact]
	public async Task BR_ACC_008_policy_recent_activity_out_of_scope_absent()
	{
		var id = await CreateIdAsync(ToDepartments(Department19, Department7));
		await AcknowledgeAsync(Agent10, id);
		Pol.Db.SetNow(ScorecardDb.Now.AddMinutes(1));
		await AcknowledgeAsync(Agent20, id);

		// TlB's team is Agent20 only.
		var row = Assert.Single(await RecentAsync(TlB));
		Assert.Equal((id, "First20 Last20", "acknowledged", (string?)null, ScorecardDb.Now.AddMinutes(1)),
			(row.RecordId, row.SubjectName, row.Action, row.ActorName, row.At));

		// Admin reaches both, newest first; HR reaches none (D2) but itself.
		Assert.Equal(["First20 Last20", "First10 Last10"], (await RecentAsync(PolicyDb.Admin)).Select(r => r.SubjectName));
		Assert.Empty(await RecentAsync(Hr));

		// A deleted document's acknowledgements leave the feed.
		await As(PolicyDb.Admin, s => s.DeleteAsync(id));
		Assert.Empty(await RecentAsync(PolicyDb.Admin));
	}

	[Fact]
	public async Task BR_ACC_009_policy_acknowledgement_counts_only_in_scope_employees()
	{
		var id = await CreateIdAsync(ToDepartments(Department19, Department7));
		await AcknowledgeAsync(Agent10, id);
		await AcknowledgeAsync(Agent20, id);

		// TlA's scope: Agent10, Agent11 (team) and TlA (self): 1 of 3.
		Assert.Equal(new HomeTileValue(33, "1 of 3 signatures"), await TileAsync(TlA));
		// TlB's: Agent20 and TlB: 1 of 2.
		Assert.Equal(new HomeTileValue(50, "1 of 2 signatures"), await TileAsync(TlB));
		// STL: team + sub-team (TlA, Agent10, Agent11) and self: 1 of 4.
		Assert.Equal(new HomeTileValue(25, "1 of 4 signatures"), await TileAsync(Stl));
		// Dl19: department 19 (5 people): 1 of 5.
		Assert.Equal(new HomeTileValue(20, "1 of 5 signatures"), await TileAsync(Dl19));
		// Admin: departments 19 and 7, active (TlA, Agent10, Agent11, Dl19, Stl; Admin, TlB, Hr, Agent20, Dl7, Om): 2 of 11.
		Assert.Equal(new HomeTileValue(18, "2 of 11 signatures"), await TileAsync(PolicyDb.Admin));
	}

	[Fact]
	public async Task BR_ACC_009_policy_acknowledgement_percent_and_hint_agree()
	{
		var id = await CreateIdAsync(ToEmployees(Agent10, Agent11, Agent20, TlA));
		await AcknowledgeAsync(Agent10, id);
		await AcknowledgeAsync(Agent11, id);
		await AcknowledgeAsync(Agent20, id);

		// 3 of 4 = 75; both figures from the one scoped query.
		Assert.Equal(new HomeTileValue(75, "3 of 4 signatures"), await TileAsync(PolicyDb.Admin));

		// 2 of 3 = 66.67 rounds to 67 (away from zero); 1 of 8 = 12.5 rounds to 13.
		Assert.Equal(67, PolicyRules.Progress(2, 3));
		Assert.Equal(13, PolicyRules.Progress(1, 8));
		Assert.Equal(33, PolicyRules.Progress(1, 3));
	}

	[Fact]
	public async Task BR_ACC_009_policy_acknowledgement_nothing_required_is_zero_without_hint()
	{
		Assert.Equal(new HomeTileValue(0, null), await TileAsync(PolicyDb.Admin));

		// Required only outside the caller's scope: still nothing.
		await CreateIdAsync(ToEmployees(Agent20));
		Assert.Equal(new HomeTileValue(0, null), await TileAsync(TlA));
	}
}
