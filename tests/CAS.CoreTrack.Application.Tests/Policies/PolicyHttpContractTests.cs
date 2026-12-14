using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>
/// The REAL host (Program.cs, filters, model binding, the validation filter) with the Policies services and the caller
/// substituted: the multipart contract the client posts (field names, the id lists, the <c>file</c> part), the
/// either-permission gate on the file routes, and the file response headers (ruling R7).
/// </summary>
public sealed class PolicyHttpContractTests : IClassFixture<PolicyHttpContractTests.App>
{
	private readonly App _app;

	public PolicyHttpContractTests(App app)
	{
		_app = app;
		_app.Service.ClearReceivedCalls();
		_app.Pickers.ClearReceivedCalls();
		_app.Granted = null;
	}

	// ---- ISS-010 / BR-ACC-010: the pickers are the Team Roster's, under the Policies scope ------------

	private void PickersAnswerEmpty()
	{
		var empty = ApiResponses.Ok(new List<DropDownDto>());
		_app.Pickers.GetDepartmentsAsync(Arg.Any<ScopePolicy>(), Arg.Any<CancellationToken>()).Returns(empty);
		_app.Pickers.GetBusinessUnitsAsync(Arg.Any<ScopePolicy>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(empty);
		_app.Pickers.GetEmployeesAsync(Arg.Any<ScopePolicy>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(empty);
	}

	[Fact]
	public async Task BR_ACC_010_policy_pickers_call_the_roster_pickers_with_the_policy_scope()
	{
		PickersAnswerEmpty();

		Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/policies/dropdowns/departments")).StatusCode);
		Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/policies/dropdowns/business-units?departmentId=19")).StatusCode);
		Assert.Equal(HttpStatusCode.OK,
			(await SendAsync(HttpMethod.Get, "/api/policies/dropdowns/employees?departmentId=19&businessUnitId=500")).StatusCode);

		await _app.Pickers.Received(1).GetDepartmentsAsync(ScopePolicies.Policy, Arg.Any<CancellationToken>());
		await _app.Pickers.Received(1).GetBusinessUnitsAsync(ScopePolicies.Policy, 19, Arg.Any<CancellationToken>());
		await _app.Pickers.Received(1).GetEmployeesAsync(ScopePolicies.Policy, 19, 500, Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task BR_ACC_010_policy_employees_picker_without_a_business_unit_is_400()
	{
		PickersAnswerEmpty();

		using var response = await SendAsync(HttpMethod.Get, "/api/policies/dropdowns/employees?departmentId=19");

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("businessUnitId", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
		await _app.Pickers.DidNotReceiveWithAnyArgs().GetEmployeesAsync(default!, default, default, default);
	}

	private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null)
	{
		using var client = _app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
		var message = new HttpRequestMessage(method, path) { Content = content };
		message.Headers.Add(TestAuth.UserHeader, "1");
		return await client.SendAsync(message);
	}

	[Fact]
	public async Task Create_binds_the_fields_the_id_lists_and_the_file()
	{
		CreatePolicyRequest? seen = null;
		(string Name, int Length)? file = null;
		_app.Service.CreateAsync(Arg.Any<CreatePolicyRequest>(), Arg.Any<FileUpload?>(), Arg.Any<CancellationToken>())
			.Returns(call =>
			{
				seen = call.Arg<CreatePolicyRequest>();
				var upload = call.Arg<FileUpload?>()!;
				using var stream = upload.Open();
				using var copy = new MemoryStream();
				stream.CopyTo(copy);
				file = (upload.FileName, (int)copy.Length);
				return ApiResponses.Ok(new PolicyListItemDto { Id = 7 });
			});

		using var form = new MultipartFormDataContent
		{
			{ new StringContent("Code of Conduct"), "DocumentName" },
			{ new StringContent("12"), "BusinessUnitIds" },
			{ new StringContent("13"), "BusinessUnitIds" },
			{ new StringContent("2"), "ManagementRoleIds" }
		};
		var docx = new ByteArrayContent(PolicyDb.DocxBytes);
		docx.Headers.ContentType = new MediaTypeHeaderValue(PolicyFile.ContentType);
		form.Add(docx, "file", "Code.docx");

		var response = await SendAsync(HttpMethod.Post, "/api/policies", form);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("Code of Conduct", seen!.DocumentName);
		Assert.Equal([12, 13], seen.BusinessUnitIds!);
		Assert.Equal([2], seen.ManagementRoleIds!);
		Assert.Null(seen.DepartmentIds);
		Assert.Equal(("Code.docx", PolicyDb.DocxBytes.Length), file);
	}

	[Fact]
	public async Task BR_POL_002_create_with_two_levels_is_400_before_the_service()
	{
		using var form = new MultipartFormDataContent
		{
			{ new StringContent("Code"), "DocumentName" },
			{ new StringContent("5"), "DepartmentIds" },
			{ new StringContent("101"), "EmployeeIds" }
		};

		var response = await SendAsync(HttpMethod.Post, "/api/policies", form);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains(PolicyMessages.ChooseOneLevel, await response.Content.ReadAsStringAsync());
		await _app.Service.DidNotReceiveWithAnyArgs().CreateAsync(default!, default, default);
	}

	[Theory]
	[InlineData("policy.view", HttpStatusCode.OK)]
	[InlineData("policy.acknowledge", HttpStatusCode.OK)]
	[InlineData("policy.create", HttpStatusCode.Forbidden)]
	public async Task R7_preview_is_an_attachment_for_a_manager_or_an_assignee(string permission, HttpStatusCode expected)
	{
		_app.Granted = [permission];
		_app.Documents.PreviewAsync(7, Arg.Any<CancellationToken>())
			.Returns(new PolicyFile(PolicyDb.DocxBytes, "Code of Conduct.docx"));

		using var response = await SendAsync(HttpMethod.Get, "/api/policies/7/preview");

		Assert.Equal(expected, response.StatusCode);
		if (expected != HttpStatusCode.OK) return;
		Assert.StartsWith("attachment; filename=", response.Content.Headers.ContentDisposition!.ToString());
		Assert.Equal(PolicyFile.ContentType, response.Content.Headers.ContentType!.MediaType);
		Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
		Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
		Assert.Equal(PolicyDb.DocxBytes, await response.Content.ReadAsByteArrayAsync());
	}

	[Fact]
	public async Task R7_download_passes_the_employee_id()
	{
		_app.Documents.DownloadAsync(7, 10, Arg.Any<CancellationToken>())
			.Returns(new PolicyFile(PolicyDb.DocxBytes, "Code_First10_Last10.docx"));

		using var response = await SendAsync(HttpMethod.Get, "/api/policies/7/download?employeeId=10");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var disposition = response.Content.Headers.ContentDisposition!;
		Assert.Equal("Code_First10_Last10.docx", disposition.FileNameStar ?? disposition.FileName?.Trim('"'));
	}

	/// <summary>The production host with the Policies services and the caller swapped.</summary>
	public sealed class App : WebApplicationFactory<Program>
	{
		private readonly string _contentRoot = Directory.CreateTempSubdirectory("coretrack-pol-binding-").FullName;

		public IPolicyService Service { get; } = Substitute.For<IPolicyService>();

		public IPolicyDocumentService Documents { get; } = Substitute.For<IPolicyDocumentService>();

		public IRosterPickerService Pickers { get; } = Substitute.For<IRosterPickerService>();

		/// <summary>Null = every permission.</summary>
		public string[]? Granted { get; set; }

		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			// As CoachingMultipartBindingTests: no appsettings files are read and no database is ever connected to.
			builder.UseContentRoot(_contentRoot);
			builder.UseEnvironment("Development");
			builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=unused.invalid;Database=unused");
			builder.UseSetting("ConnectionStrings:CoreTrack", "Server=unused.invalid;Database=unused");

			builder.ConfigureTestServices(services =>
			{
				var user = Substitute.For<ICurrentUser>();
				user.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
					.Returns(c => ValueTask.FromResult(Granted is null || Granted.Contains(c.Arg<string>())));
				services.RemoveAll<ICurrentUser>();
				services.AddScoped(_ => user);
				services.RemoveAll<IPolicyService>();
				services.AddScoped(_ => Service);
				services.RemoveAll<IPolicyDocumentService>();
				services.AddScoped(_ => Documents);
				services.RemoveAll<IRosterPickerService>();
				services.AddScoped(_ => Pickers);

				services.AddAuthentication(TestAuth.SchemeName)
					.AddScheme<AuthenticationSchemeOptions, TestAuth>(TestAuth.SchemeName, _ => { });
			});
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (!disposing) return;
			try { Directory.Delete(_contentRoot, recursive: true); } catch (IOException) { }
		}
	}

	/// <summary>Signs the request in as the user id in <see cref="UserHeader"/>; no header = anonymous.</summary>
	private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		public const string SchemeName = "Test";
		public const string UserHeader = "X-Test-User";

		protected override Task<AuthenticateResult> HandleAuthenticateAsync()
		{
			if (!Request.Headers.TryGetValue(UserHeader, out var id)) return Task.FromResult(AuthenticateResult.NoResult());

			var identity = new ClaimsIdentity([new Claim("user_id", id.ToString())], SchemeName);
			return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
		}
	}
}
