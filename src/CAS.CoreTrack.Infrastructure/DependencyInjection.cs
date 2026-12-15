using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Common.Text;
using CAS.CoreTrack.Application.Features.Dashboard;
using CAS.CoreTrack.Application.Features.FileManager;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Infrastructure.Documents;
using CAS.CoreTrack.Infrastructure.Documents.Pdf;
using CAS.CoreTrack.Infrastructure.Files;
using CAS.CoreTrack.Infrastructure.Identity;
using CAS.CoreTrack.Infrastructure.Persistence;
using CAS.CoreTrack.Infrastructure.Persistence.DbContexts;
using CAS.CoreTrack.Infrastructure.Persistence.Interceptors;
using CAS.CoreTrack.Infrastructure.Persistence.Repositories;
using CAS.CoreTrack.Infrastructure.Persistence.UnitOfWork;
using CAS.CoreTrack.Infrastructure.Records;
using CAS.CoreTrack.Infrastructure.Services;
using CAS.CoreTrack.Infrastructure.Sfr3;
using CAS.CoreTrack.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CAS.CoreTrack.Infrastructure;

public static class DependencyInjection
{
	public static IServiceCollection AddInfrastructure(
		this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
	{
		// The only secret in configuration. Everything else is resolved from the
		// super application database at runtime.
		// Empty string, not just null: both appsettings files ship the key present and
		// blank, so a null check alone would let "" reach UseSqlServer, which reports
		// an opaque argument error instead of the message written for this moment.
		var superConnectionString = configuration.GetConnectionString("DefaultConnection");
		if (string.IsNullOrWhiteSpace(superConnectionString))
			throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

		services.AddHttpContextAccessor();

		services.AddDbContext<SuperApplicationDbContext>(options =>
			options.UseSqlServer(superConnectionString));

		// In Development an explicit ConnectionStrings:CoreTrack wins, so a
		// developer can point at a local database without a seeded
		// database_connections row. Outside Development this returns null and the
		// encrypted lookup below is the only path.
		var currentConnectionString =
			CurrentApplicationConnectionStringResolver.ResolveDevelopmentOverride(
				configuration, environment.EnvironmentName)
			?? CurrentApplicationConnectionStringResolver.Resolve(superConnectionString);

		services.AddScoped<AuditableEntityInterceptor>();

		services.AddDbContext<CurrentApplicationDbContext>((provider, options) =>
			options
				.UseSqlServer(currentConnectionString, sql => sql.EnableRetryOnFailure())
				.AddInterceptors(provider.GetRequiredService<AuditableEntityInterceptor>()));

		// The only reader of the X-CoreTrack-Preview header; CurrentUser asks it once per request.
		services.AddScoped<PreviewContext>();
		services.AddScoped<ICurrentUser, CurrentUser>();
		services.AddSingleton<IDateTimeProvider, DateTimeProvider>();

		services.AddScoped<DbManagerCryptoService>();
		services.AddScoped<IApplicationSettingsService, ApplicationSettingsService>();

		services.AddScoped<IQueryExecutor, QueryExecutor>();
		services.AddScoped<IDataTableBuilder, DataTableBuilder>();
		services.AddScoped<IUserAccessRepository, UserAccessRepository>();
		services.AddScoped<IUnitOfWork, UnitOfWork>();
		services.AddScoped<IEmployeeDirectorySource, EmployeeDirectorySource>();
		services.AddScoped<IEmployeeDirectory, EmployeeDirectory>();
		services.AddScoped<IRecordScope, RecordScope>();

		// Home sources a module keeps in Infrastructure (Plan 01); Application scans its own assembly.
		services.AddDashboardSources(typeof(DependencyInjection).Assembly);

		// Plan 06 R14: the File Manager allow-list is fmg.AllowedFileTypes (active rows), in place of the deny-all
		// default; the store still admits only what FileContentCheck can verify. Scoped: it reads the database.
		// Files:Root is validated when the store is resolved.
		services.AddScoped<IFileTypePolicySource, FileManagerFileTypePolicySource>();
		// Two classes, two objects, interfaces only (security audit L4): the store cannot be cast to a
		// reader, and no concrete file class is registered to be injected and cast instead.
		services.AddScoped<IFileStore, LocalFileStore>();
		// Reading is a separate seam: only RecordFileReader (Application) may take it (reflection test).
		services.AddScoped<IFileReader, LocalFileReader>();

		// Documents (Plan 02): the shared email layout, the QuestPDF renderer (D3) and the MailKit SMTP sender (D9:
		// an unconfigured Email section skips the send). Settings come from the Email section; no credentials committed.
		// D3: QuestPDF Community licence, confirmed for CoreTrack by Ralph on 2026-11-24. Set once at startup.
		QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
		services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
		services.AddSingleton<IEmailTemplate, HtmlEmailTemplate>();
		services.AddSingleton<IEmailLinks, ConfigurationEmailLinks>();
		services.AddScoped<IPdfRenderer, QuestPdfRenderer>();
		services.AddScoped<IEmailSender, SmtpEmailSender>();
		// Plan 06 R7: the policy .docx stamper (in memory; 3a stub, OpenXML body in 3b).
		services.AddScoped<IPolicyDocumentStamper, OpenXmlPolicyDocumentStamper>();
		// Final fix wave (security audit H1/H2/M1/L1): the package check run at upload and before every stamp.
		services.AddSingleton<IPolicyDocumentInspector, PolicyPackageInspector>();

		// Plan 08 R5: the SFR3 .xlsx reader (ClosedXML, the old portal's package). Stateless, so one shared instance.
		services.AddSingleton<ISfr3FileParser, Sfr3FileParser>();

		// Rich text (Scorecard Supervisor Comments): HtmlSanitizer, configured once, so one shared instance.
		services.AddSingleton<IRichTextSanitizer, HtmlRichTextSanitizer>();

		return services;
	}
}
