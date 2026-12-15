using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Infrastructure.Files;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace CAS.CoreTrack.Application.Tests.Files;

public sealed class FileStoreTests : IDisposable
{
	private static readonly byte[] PdfBytes = [.. "%PDF-1.7\nbody"u8.ToArray()];
	private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

	private readonly string _root = Path.Combine(Path.GetTempPath(), "ct-files-" + Guid.NewGuid().ToString("N"));
	private readonly string _content = Path.Combine(Path.GetTempPath(), "ct-content-" + Guid.NewGuid().ToString("N"));

	public void Dispose()
	{
		foreach (var dir in new[] { _root, _content })
			if (Directory.Exists(dir)) Directory.Delete(dir, true);
	}

	private LocalFileStore CreateSut(Dictionary<string, string?>? extra = null, IFileTypePolicySource? policy = null,
		string? root = null, string? webRoot = null)
	{
		var settings = new Dictionary<string, string?> { ["Files:Root"] = root ?? _root };
		if (extra is not null) foreach (var kv in extra) settings[kv.Key] = kv.Value;
		var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		var env = Substitute.For<IWebHostEnvironment>();
		env.ContentRootPath.Returns(_content);
		env.WebRootPath.Returns(webRoot ?? Path.Combine(_content, "wwwroot"));
		return new LocalFileStore(config, env, policy ?? new DenyAllFileTypePolicySource());
	}

	/// <summary>The reader is a separate class (audit L4) over the same root and path rules.</summary>
	private LocalFileReader CreateReader(string? root = null)
	{
		var config = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Files:Root"] = root ?? _root }).Build();
		var env = Substitute.For<IWebHostEnvironment>();
		env.ContentRootPath.Returns(_content);
		env.WebRootPath.Returns(Path.Combine(_content, "wwwroot"));
		return new LocalFileReader(config, env);
	}

	private static MemoryStream Ms(byte[] b) => new(b);

	private static string[] AllFiles(string root) =>
		Directory.Exists(root) ? Directory.GetFiles(root, "*", SearchOption.AllDirectories) : [];

	/// <summary>Lies about its length and cannot seek.</summary>
	private sealed class LyingStream(byte[] data, long claimed) : Stream
	{
		private readonly MemoryStream _inner = new(data);
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => claimed;
		public override long Position { get => _inner.Position; set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	[Fact]
	public async Task Save_AllowedPdf_StoresUnderGuidNameWithHashAndContentType()
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, "My Report.PDF");

		Assert.Matches(new Regex("^[0-9a-f]{32}\\.pdf$"), stored.StoredFileName);
		Assert.Equal("application/pdf", stored.ContentType);
		Assert.Equal(PdfBytes.Length, stored.Size);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(PdfBytes)).ToLowerInvariant(), stored.Hash);
		var onDisk = Path.Combine(_root, "coaching-attachments", stored.StoredFileName);
		Assert.Equal(PdfBytes, await File.ReadAllBytesAsync(onDisk));
	}

	[Fact]
	public async Task Save_StoredNameNeverContainsOriginalName()
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, "Juan Dela Cruz PIP.pdf");

		Assert.DoesNotContain("Juan", stored.StoredFileName, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("PIP", stored.StoredFileName, StringComparison.OrdinalIgnoreCase);
		Assert.All(AllFiles(_root), f => Assert.DoesNotContain("Juan", f, StringComparison.OrdinalIgnoreCase));
	}

	[Theory]
	[InlineData("virus.exe")]
	[InlineData("x.pdf.exe")]
	[InlineData("noextension")]
	[InlineData("a.pdf/../b")]
	[InlineData("report.docx")]
	[InlineData("")]
	public async Task Save_ExtensionOutsideAllowList_IsRefused(string name)
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, name));
		Assert.Empty(AllFiles(_root));
	}

	[Fact]
	public async Task Save_RefusalMessage_DoesNotEchoThePath()
	{
		var sut = CreateSut();
		var ex = await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, @"C:\secret\payroll\x.exe"));
		var text = string.Join(" ", ex.Errors.SelectMany(e => e.Value));
		Assert.DoesNotContain("secret", text);
		Assert.DoesNotContain("payroll", text);
	}

	[Fact]
	public async Task Save_Oversized_IsRefusedWhileStreaming_WhenLengthLiesAndNoPartialFileRemains()
	{
		var sut = CreateSut(new() { ["Files:Purposes:CoachingAttachment:MaxBytes"] = "100" });
		var big = new byte[500];
		PdfBytes.CopyTo(big, 0);

		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(new LyingStream(big, 10), FilePurpose.CoachingAttachment, "big.pdf"));
		Assert.Empty(AllFiles(_root));
	}

	[Fact]
	public async Task Save_UnderTheLimit_IsAcceptedAtExactlyTheLimit()
	{
		var sut = CreateSut(new() { ["Files:Purposes:CoachingAttachment:MaxBytes"] = PdfBytes.Length.ToString() });
		var stored = await sut.SaveAsync(new LyingStream(PdfBytes, 1), FilePurpose.CoachingAttachment, "ok.pdf");
		Assert.Equal(PdfBytes.Length, stored.Size);
	}

	[Fact]
	public async Task Save_PdfNameWithPngBytes_IsRefused()
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(PngBytes), FilePurpose.CoachingAttachment, "photo.pdf"));
		Assert.Empty(AllFiles(_root));
	}

	[Fact]
	public async Task Save_EmptyFile_IsRefused()
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms([]), FilePurpose.CoachingAttachment, "empty.pdf"));
	}

	[Fact]
	public async Task Save_SvgForAnnouncementAsset_IsRefused()
	{
		var sut = CreateSut();
		var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(svg), FilePurpose.AnnouncementAsset, "logo.svg"));
	}

	[Fact]
	public async Task Save_CsvWithNulBytes_IsRefused_AndTextCsvAccepted()
	{
		// The File Manager is the purpose that can allow csv (from its policy source); Sfr3Import is xlsx only.
		var policy = Substitute.For<IFileTypePolicySource>();
		policy.GetFileManagerTypesAsync(Arg.Any<CancellationToken>()).Returns([new AllowedFileType("csv")]);
		var sut = CreateSut(policy: policy);
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms([0x41, 0x00, 0x42]), FilePurpose.FileManager, "scores.csv"));
		var stored = await sut.SaveAsync(Ms("a,b\n1,2\n"u8.ToArray()), FilePurpose.FileManager, "scores.CSV");
		Assert.Equal("text/csv", stored.ContentType);
	}

	[Fact]
	public async Task BR_SFR3_006_the_Sfr3Import_purpose_takes_xlsx_only()
	{
		// Plan 08 ruling R5: the import refuses .csv, so the purpose does too (final security pass).
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms("a,b\n1,2\n"u8.ToArray()), FilePurpose.Sfr3Import, "scores.csv"));
		Assert.Equal(["xlsx"], FilePurposes.Extensions(FilePurpose.Sfr3Import));
	}

	[Theory]
	[InlineData(FilePurpose.PolicyDocument, "p.docx", new byte[] { 0x50, 0x4B, 0x03, 0x04, 9 })]
	[InlineData(FilePurpose.Sfr3Import, "s.xlsx", new byte[] { 0x50, 0x4B, 0x03, 0x04, 9 })]
	[InlineData(FilePurpose.AnnouncementAsset, "a.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })]
	[InlineData(FilePurpose.AnnouncementAsset, "a.jpg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 })]
	[InlineData(FilePurpose.AnnouncementAsset, "a.jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 })]
	[InlineData(FilePurpose.AnnouncementAsset, "a.gif", new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0 })]
	[InlineData(FilePurpose.AnnouncementAsset, "a.webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 })]
	public async Task Save_ValidSignaturesPerPurpose_AreAccepted(FilePurpose purpose, string name, byte[] bytes)
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(bytes), purpose, name);
		Assert.EndsWith(Path.GetExtension(name).ToLowerInvariant(), stored.StoredFileName);
	}

	[Fact]
	public async Task BR_POL_003_PolicyDocument_RefusesABinaryDoc()
	{
		// Plan 06 R7: a binary .doc (valid OLE signature) cannot be stamped, so the purpose takes .docx only.
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() => sut.SaveAsync(
			Ms([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 9]), FilePurpose.PolicyDocument, "p.doc"));
		Assert.Equal(["docx"], FilePurposes.Extensions(FilePurpose.PolicyDocument));
	}

	[Fact]
	public async Task Save_FileManager_IsRefusedByDefault()
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(PdfBytes), FilePurpose.FileManager, "doc.pdf"));
	}

	[Fact]
	public async Task Save_FileManager_AllowsTypesFromTheSource_ButNeverAnUnverifiableOne()
	{
		var policy = Substitute.For<IFileTypePolicySource>();
		policy.GetFileManagerTypesAsync(Arg.Any<CancellationToken>())
			.Returns([new AllowedFileType("pdf"), new AllowedFileType("exe")]);
		var sut = CreateSut(policy: policy);

		await sut.SaveAsync(Ms(PdfBytes), FilePurpose.FileManager, "doc.pdf");
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms([0x4D, 0x5A, 1]), FilePurpose.FileManager, "tool.exe"));
	}

	[Fact]
	public async Task Save_FailureWhileCopying_LeavesNoPartialFile()
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<IOException>(() =>
			sut.SaveAsync(new ThrowingStream(PdfBytes), FilePurpose.CoachingAttachment, "x.pdf"));
		Assert.Empty(AllFiles(_root));
	}

	private sealed class ThrowingStream(byte[] first) : Stream
	{
		private bool _gave;
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => 0;
		public override long Position { get => 0; set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count)
		{
			if (_gave) throw new IOException("disk gone");
			_gave = true;
			first.CopyTo(buffer, offset);
			return first.Length;
		}
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	[Theory]
	[InlineData("x.pdf:evil")]
	[InlineData("x.pdf.")]
	[InlineData("x.pdf ")]
	public async Task Save_StreamAndTrailingDotOrSpaceNames_AreRefused(string name)
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, name));
		Assert.Empty(AllFiles(_root));
	}

	[Fact]
	public async Task Save_ReservedDeviceName_IsStoredUnderAGuid()
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, "CON.pdf");
		Assert.Matches(new Regex("^[0-9a-f]{32}\\.pdf$"), stored.StoredFileName);
	}

	[Fact]
	public async Task Save_Success_LeavesOnlyTheFinalFile_NoPartFile()
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, "a.pdf");
		var files = AllFiles(_root);
		Assert.Single(files);
		Assert.EndsWith(stored.StoredFileName, files[0]);
	}

	private sealed class CancellingStream(CancellationTokenSource cts) : Stream
	{
		private int _reads;
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => 0;
		public override long Position { get => 0; set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count)
		{
			_reads++;
			if (_reads == 2) cts.Cancel();
			var n = Math.Min(count, 4096);
			if (_reads == 1) PdfBytes.CopyTo(buffer, offset);
			return n;
		}
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	[Fact]
	public async Task Save_CancelledMidStream_LeavesNeitherPartNorFinalFile()
	{
		var sut = CreateSut();
		using var cts = new CancellationTokenSource();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
			sut.SaveAsync(new CancellingStream(cts), FilePurpose.CoachingAttachment, "a.pdf", cts.Token));
		Assert.Empty(AllFiles(_root));
	}

	[Fact]
	public async Task Save_FileManagerLimit_IsTheSmallerOfTypeAndPurposeLimit()
	{
		var policy = Substitute.For<IFileTypePolicySource>();
		policy.GetFileManagerTypesAsync(Arg.Any<CancellationToken>()).Returns([new AllowedFileType("pdf", 1_000_000)]);

		// Configured purpose limit smaller than the type's: the purpose limit wins.
		var small = CreateSut(new() { ["Files:Purposes:FileManager:MaxBytes"] = "5" }, policy);
		await Assert.ThrowsAsync<ValidationException>(() =>
			small.SaveAsync(Ms(PdfBytes), FilePurpose.FileManager, "a.pdf"));

		// Type limit smaller than the (default) purpose limit: the type limit wins.
		policy.GetFileManagerTypesAsync(Arg.Any<CancellationToken>()).Returns([new AllowedFileType("pdf", 5)]);
		var sut = CreateSut(policy: policy);
		await Assert.ThrowsAsync<ValidationException>(() =>
			sut.SaveAsync(Ms(PdfBytes), FilePurpose.FileManager, "a.pdf"));

		// A type limit above the default purpose limit cannot raise it.
		policy.GetFileManagerTypesAsync(Arg.Any<CancellationToken>())
			.Returns([new AllowedFileType("pdf", FilePurposes.DocumentMaxBytes * 10)]);
		var big = new byte[FilePurposes.DocumentMaxBytes + 1];
		PdfBytes.CopyTo(big, 0);
		await Assert.ThrowsAsync<ValidationException>(() =>
			CreateSut(policy: policy).SaveAsync(Ms(big), FilePurpose.FileManager, "a.pdf"));
	}

	[Fact]
	public async Task OpenRead_PartFileName_IsNeverServed()
	{
		var sut = CreateSut();
		var folder = Path.Combine(_root, "coaching-attachments");
		Directory.CreateDirectory(folder);
		var part = "00000000000000000000000000000000.pdf.part";
		await File.WriteAllBytesAsync(Path.Combine(folder, part), PdfBytes);
		await Assert.ThrowsAsync<NotFoundException>(() => CreateReader().OpenReadAsync(part, FilePurpose.CoachingAttachment));
	}

	[Fact]
	public async Task OpenRead_RoundTripsAndPurgeDeletesPhysically()
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, "a.pdf");

		await using (var s = await CreateReader().OpenReadAsync(stored.StoredFileName, FilePurpose.CoachingAttachment))
		{
			using var copy = new MemoryStream();
			await s.CopyToAsync(copy);
			Assert.Equal(PdfBytes, copy.ToArray());
		}

		await sut.PurgeAsync(stored.StoredFileName, FilePurpose.CoachingAttachment);
		Assert.Empty(AllFiles(_root));
		await Assert.ThrowsAsync<NotFoundException>(() =>
			CreateReader().OpenReadAsync(stored.StoredFileName, FilePurpose.CoachingAttachment));
		await sut.PurgeAsync(stored.StoredFileName, FilePurpose.CoachingAttachment); // already gone: no error
	}

	[Fact]
	public async Task OpenRead_WrongPurposeFolder_IsNotFound()
	{
		var sut = CreateSut();
		var stored = await sut.SaveAsync(Ms(PdfBytes), FilePurpose.CoachingAttachment, "a.pdf");
		await Assert.ThrowsAsync<NotFoundException>(() =>
			CreateReader().OpenReadAsync(stored.StoredFileName, FilePurpose.PolicyDocument));
	}

	[Theory]
	[InlineData(@"..\..\x")]
	[InlineData("/etc/passwd")]
	[InlineData("a.pdf/../b")]
	[InlineData("../00000000000000000000000000000000.pdf")]
	[InlineData("00000000000000000000000000000000.pdf/")]
	[InlineData("00000000000000000000000000000000.PDF")]
	[InlineData("0000000000000000000000000000000.pdf")]
	[InlineData("00000000000000000000000000000000")]
	[InlineData("00000000000000000000000000000000.pdf\n")]
	[InlineData("")]
	public async Task OpenReadAndPurge_RejectMalformedNamesBeforeAnyPathJoin(string name)
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<NotFoundException>(() => CreateReader().OpenReadAsync(name, FilePurpose.CoachingAttachment));
		await Assert.ThrowsAsync<NotFoundException>(() => sut.PurgeAsync(name, FilePurpose.CoachingAttachment));
	}

	[Fact]
	public async Task OpenRead_NullName_IsNotFound()
	{
		var sut = CreateSut();
		await Assert.ThrowsAsync<NotFoundException>(() => CreateReader().OpenReadAsync(null!, FilePurpose.CoachingAttachment));
	}

	[Fact]
	public void Startup_RootUnderWebRoot_IsRefused()
	{
		var web = Path.Combine(_content, "wwwroot");
		var ex = Assert.Throws<InvalidOperationException>(() => CreateSut(root: Path.Combine(web, "uploads"), webRoot: web));
		Assert.Contains("Files:Root", ex.Message);
	}

	[Fact]
	public void Startup_RootUnderContentRootWwwroot_IsRefusedEvenWithoutAWebRootPath()
	{
		var ex = Assert.Throws<InvalidOperationException>(() =>
			CreateSut(root: Path.Combine(_content, "wwwroot", "uploads"), webRoot: Path.Combine(_content, "elsewhere")));
		Assert.Contains("Files:Root", ex.Message);
	}

	[Fact]
	public void Startup_RootTraversingIntoWebRoot_IsRefused()
	{
		var web = Path.Combine(_content, "wwwroot");
		Assert.Throws<InvalidOperationException>(() =>
			CreateSut(root: Path.Combine(_content, "data", "..", "wwwroot", "x"), webRoot: web));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("relative/files")]
	[InlineData("C:files")]
	[InlineData(@"\files")]
	[InlineData(@"\\?\C:\files")]
	[InlineData(@"\\.\C:\files")]
	[InlineData(@"//?/C:/files")]
	public void Startup_RootMissingOrRelative_IsRefused(string? root)
	{
		var config = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Files:Root"] = root }).Build();
		var env = Substitute.For<IHostEnvironment>();
		env.ContentRootPath.Returns(_content);
		var ex = Assert.Throws<InvalidOperationException>(() =>
			new LocalFileStore(config, env, new DenyAllFileTypePolicySource()));
		Assert.Contains("Files:Root", ex.Message);
		var readerEx = Assert.Throws<InvalidOperationException>(() => new LocalFileReader(config, env));
		Assert.Contains("Files:Root", readerEx.Message);
	}

	[Fact]
	public void Startup_ReaderRootUnderWebRoot_IsRefused()
	{
		var ex = Assert.Throws<InvalidOperationException>(() => CreateReader(Path.Combine(_content, "wwwroot", "uploads")));
		Assert.Contains("Files:Root", ex.Message);
	}
}
