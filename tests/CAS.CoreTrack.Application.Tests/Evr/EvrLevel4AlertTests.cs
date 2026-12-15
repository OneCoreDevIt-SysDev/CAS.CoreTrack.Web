using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-005 pure part (ruling R4): recipients and the Level 4 email, branded CoreTrack. Ported from the old
/// portal's EvrLevel4AlertTests.cs (CHANGED: no "[OpsPortal]", "in CoreTrack", the CoreTrack route).
/// </summary>
public class EvrLevel4AlertTests
{
	private static Level4AlertModel Model(string name = "Ana <Cruz>", string? eid = "2026-0123") => new(
		42, name, eid, "SFR3", "Team A", 5, 2, 30, "Absence, LateMinutes",
		new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 29), new DateTime(2026, 10, 20, 2, 0, 0));

	[Fact]
	public void BR_EVR_005_ParseRecipients_SplitsTrimsAndDedupes() =>
		Assert.Equal(new[] { "hr@x.com", "ops@x.com" },
			EvrLevel4Alert.ParseRecipients(" hr@x.com; ops@x.com , HR@x.com ,, not-an-address "));

	// Module doc BR-EVR-005: "hr1@x.com; hr2@x.com, bad" mails hr1 and hr2.
	[Fact]
	public void BR_EVR_005_ParseRecipients_DropsEntriesWithoutAnAtSign() =>
		Assert.Equal(new[] { "hr1@x.com", "hr2@x.com" }, EvrLevel4Alert.ParseRecipients("hr1@x.com; hr2@x.com, bad"));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ; , ")]
	public void BR_EVR_005_ParseRecipients_Empty_IsEmpty(string? raw) => Assert.Empty(EvrLevel4Alert.ParseRecipients(raw));

	[Fact]
	public void BR_EVR_005_Subject_IsCoreTrackBranded()
	{
		var (subject, _) = EvrLevel4Alert.Compose(Model());
		Assert.Equal("Trainee reached Level 4 — Ana <Cruz> (2026-0123)", subject);
		Assert.DoesNotContain("OpsPortal", subject);
	}

	[Fact]
	public void BR_EVR_005_Compose_IncludesTraineeCountsAndTrigger_AndEncodesHtml()
	{
		var (_, body) = EvrLevel4Alert.Compose(Model());
		Assert.Contains("Ana &lt;Cruz&gt;", body);
		Assert.Contains(">5<", body);
		Assert.Contains(">2<", body);
		Assert.Contains(">30<", body);
		Assert.Contains("Absences, Late minutes", body);
		Assert.Contains("SFR3 / Team A", body);
		Assert.Contains("1 Oct 2026 – 29 Dec 2026", body);
		Assert.Contains("20 Oct 2026 02:00 (Manila)", body);
		Assert.Contains("recommendation", body, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void BR_EVR_005_Compose_DoesNotClaimADraftIsWaiting_AndNamesCoreTrack()
	{
		var (_, body) = EvrLevel4Alert.Compose(Model());
		Assert.DoesNotContain("draft", body, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("OPS Portal", body);
		Assert.Contains("Review the trainee's EVRs in CoreTrack.", body);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void BR_EVR_005_Compose_BlankEid_OmitsParentheses(string? eid)
	{
		var (subject, _) = EvrLevel4Alert.Compose(Model(eid: eid));
		Assert.EndsWith("— Ana <Cruz>", subject);
		Assert.DoesNotContain("(", subject);
	}

	[Fact]
	public void BR_EVR_005_Compose_StripsLineBreaksFromSubject()
	{
		var (subject, _) = EvrLevel4Alert.Compose(Model(name: "Ana\r\nBcc: x@y.com"));
		Assert.DoesNotContain("\r", subject);
		Assert.DoesNotContain("\n", subject);
		Assert.Contains("Ana Bcc: x@y.com", subject);
	}

	[Fact]
	public void BR_EVR_005_Compose_WithAppUrl_LinksToTraineeDetail()
	{
		var (_, body) = EvrLevel4Alert.Compose(Model(), "https://portal.example.com/cas/coretrack/");
		Assert.Contains(@"href=""https://portal.example.com/cas/coretrack/trainee-attendance/trainee/42""", body);
		Assert.Contains("Open the trainee's attendance record in CoreTrack", body);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void BR_EVR_005_Compose_WithoutAppUrl_OmitsLink(string? appUrl)
	{
		var (_, body) = EvrLevel4Alert.Compose(Model(), appUrl);
		Assert.DoesNotContain("href", body);
		Assert.Null(EvrLevel4Alert.TraineeDetailUrl(appUrl, 42));
	}
}
