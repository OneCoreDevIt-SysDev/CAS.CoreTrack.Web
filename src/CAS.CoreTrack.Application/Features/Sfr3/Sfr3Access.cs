using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;

namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>The permission codes the SFR3 controller gates on (identical strings on the client). BR-SFR3-001.</summary>
public static class Sfr3Permissions
{
	public const string View = "sfr3.view";
	public const string Create = "sfr3.create";
}

/// <summary>
/// BR-SFR3-001 (ruling R1): SFR3 Analytics is for Admin, OM and BPM. <c>[HasPermission("sfr3.*")]</c> gates each action
/// (403 when the code is missing); every service method then calls <see cref="EnsureSfr3AccessAsync"/> FIRST, so a holder
/// of an <c>sfr3.*</c> code whose EFFECTIVE access types are outside <see cref="ScopePolicies.Sfr3"/> is refused with 403
/// as well (defence in depth: a mis-granted permission still opens nothing). Effective types, so an Admin previewing a
/// narrower role is refused as that role would be (ADR 0007); writes are also refused by the preview middleware.
/// </summary>
public static class Sfr3Access
{
	public const string ManagementOnlyMessage =
		"SFR3 Analytics is for Administrators, Operations Managers and Business Process Managers only.";

	/// <summary>ADR 0010: the who-columns (ImportedBy) hold an HRIS id; a login with none changes nothing.</summary>
	public const string NotAnEmployeeMessage =
		"Only HRIS employees can change CoreTrack data, and this login is not linked to one.";

	/// <summary>BR-SFR3-001: 403 unless one of the caller's effective access types reaches SFR3 (Admin, OM, BPM).</summary>
	public static async Task EnsureSfr3AccessAsync(this ICurrentUser currentUser, CancellationToken ct)
	{
		var codes = await currentUser.GetAccessTypeCodesAsync(ct);
		// BR-SFR3-001: ScopePolicies.Sfr3 lists the types that may use the module at all.
		if (!codes.Any(code => ScopePolicies.Sfr3.ReachOf(code) == RecordReach.All))
			throw new ForbiddenException(ManagementOnlyMessage);
	}

	/// <summary>The guard, then the caller's HRIS id for ImportedBy (ADR 0010): a login with none gets 403 first.</summary>
	public static async Task<int> Sfr3ActorAsync(this ICurrentUser currentUser, CancellationToken ct)
	{
		await currentUser.EnsureSfr3AccessAsync(ct);
		return await currentUser.GetEmployeeIdAsync(ct) ?? throw new ForbiddenException(NotAnEmployeeMessage);
	}
}
