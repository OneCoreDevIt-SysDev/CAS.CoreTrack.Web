using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>BR-EVR-004: the Cc list on a signing request. Ported from the old portal's EvrCcEmailsTests.cs.</summary>
public class EvrCcEmailsTests
{
	[Fact]
	public void BR_EVR_004_Parse_TrimsDropsBlanksAndDedupes()
	{
		var (emails, error) = EvrCcEmails.Parse([" a@x.com ", "", "A@x.com", "b@y.org"]);
		Assert.Null(error);
		Assert.Equal(new[] { "a@x.com", "b@y.org" }, emails);
	}

	[Fact]
	public void BR_EVR_004_Parse_Null_IsEmpty()
	{
		var (emails, error) = EvrCcEmails.Parse(null);
		Assert.Null(error);
		Assert.Empty(emails);
	}

	[Theory]
	[InlineData("not-an-email")]
	[InlineData("a@b")]
	[InlineData("a;b@x.com")]
	[InlineData("a b@x.com")]
	public void BR_EVR_004_Parse_Invalid_ReportsTheAddress(string bad)
	{
		var (emails, error) = EvrCcEmails.Parse([bad]);
		Assert.Empty(emails);
		Assert.Equal($"'{bad}' is not a valid email address.", error);
	}

	[Fact]
	public void BR_EVR_004_Parse_MoreThanTen_Errors()
	{
		var (_, error) = EvrCcEmails.Parse(Enumerable.Range(1, 11).Select(i => $"u{i}@x.com"));
		Assert.Equal("Add at most 10 Cc addresses.", error);
	}

	[Fact]
	public void BR_EVR_004_Parse_Ten_IsFine() => Assert.Null(EvrCcEmails.Parse(Enumerable.Range(1, 10).Select(i => $"u{i}@x.com")).Error);

	[Fact]
	public void BR_EVR_004_Parse_TooLongJoined_Errors()
	{
		var (_, error) = EvrCcEmails.Parse(Enumerable.Range(1, 10).Select(i => new string('a', 100) + i + "@x.com"));
		Assert.Equal("The Cc list is too long.", error);
	}

	// R38 (SEC M2): the count is checked before any entry is read, so a huge list costs nothing.
	[Fact]
	public void BR_EVR_004_R38_AHugeList_IsRefusedOnItsCount_BeforeAnyEntryIsRead()
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var (same, sameError) = EvrCcEmails.Parse(Enumerable.Repeat("a@x.com", 100_000).ToList());
		var (invalid, invalidError) = EvrCcEmails.Parse(Enumerable.Repeat("not-an-email", 100_000).ToList());
		var (_, distinctError) = EvrCcEmails.Parse(Enumerable.Range(1, 30_000).Select(i => $"u{i}@x.com").ToList());
		clock.Stop();

		Assert.Equal("Add at most 10 Cc addresses.", sameError);
		// The count message, not the first entry's: no entry was looked at.
		Assert.Equal("Add at most 10 Cc addresses.", invalidError);
		Assert.Equal("Add at most 10 Cc addresses.", distinctError);
		Assert.Empty(same);
		Assert.Empty(invalid);
		// Loose bound: the old list Contains made a long distinct list quadratic.
		Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), clock.Elapsed.ToString());
	}

	[Fact]
	public void BR_EVR_004_R38_AnEntryOver254Characters_IsRefused_WithoutEchoingIt()
	{
		var tooLong = new string('a', 250) + "@x.com";

		var (emails, error) = EvrCcEmails.Parse([tooLong]);

		Assert.Empty(emails);
		Assert.Equal(EvrCcEmails.TooLongMessage, error);
		Assert.Null(EvrCcEmails.Parse([new string('a', 248) + "@x.com"]).Error);
	}

	[Fact]
	public void BR_EVR_004_R38_ADuplicateInAnotherCase_IsDeduplicated_KeepingTheFirst()
	{
		var (emails, error) = EvrCcEmails.Parse(["Lead@Corp.test", "lead@corp.test", "LEAD@CORP.TEST", "hr@corp.test"]);

		Assert.Null(error);
		Assert.Equal(["Lead@Corp.test", "hr@corp.test"], emails);
	}

	[Fact]
	public void BR_EVR_004_R38_TheValidatorParsesOnce_AndKeysTheErrorOnCcEmails()
	{
		var result = new SendEvrForSigningRequestValidator().Validate(new SendEvrForSigningRequest { CcEmails = ["bad"] });

		var failure = Assert.Single(result.Errors);
		Assert.Equal(nameof(SendEvrForSigningRequest.CcEmails), failure.PropertyName);
		Assert.Equal("'bad' is not a valid email address.", failure.ErrorMessage);
	}

	[Fact]
	public void BR_EVR_004_JoinAndSplit_RoundTrip()
	{
		Assert.Null(EvrCcEmails.Join([]));
		Assert.Equal("a@x.com;b@y.org", EvrCcEmails.Join(["a@x.com", "b@y.org"]));
		Assert.Equal(new[] { "a@x.com", "b@y.org" }, EvrCcEmails.Split("a@x.com;b@y.org"));
		Assert.Empty(EvrCcEmails.Split(null));
	}
}
