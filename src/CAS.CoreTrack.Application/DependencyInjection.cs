using System.Reflection;
using CAS.CoreTrack.Application.Features.Dashboard;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace CAS.CoreTrack.Application;

public static class DependencyInjection
{
	public static IServiceCollection AddApplication(this IServiceCollection services)
	{
		var assembly = Assembly.GetExecutingAssembly();

		services.AddValidatorsFromAssembly(assembly);

		// Every I*Service in Features/ is registered by convention, so adding a module
		// never means editing this file.
		var serviceTypes = assembly.GetTypes()
			.Where(t => t is { IsClass: true, IsAbstract: false }
			            && t.Namespace?.StartsWith("CAS.CoreTrack.Application.Features") == true
			            && t.Name.EndsWith("Service"));

		foreach (var implementation in serviceTypes)
		{
			var contract = implementation.GetInterfaces()
				.FirstOrDefault(i => i.Name == $"I{implementation.Name}");
			if (contract is not null)
				services.AddScoped(contract, implementation);
		}

		// Home sources (Plan 01): each module's IAwaitingSignatureSource / IRecentActivitySource is
		// found here; Infrastructure scans its own assembly the same way.
		services.AddDashboardSources(assembly);

		// Summary Report builder shared by Scorecard and Performance Evaluation (name does not end in "Service").
		services.AddScoped<Features.Shared.SummaryReport.ISummaryReportBuilder, Features.Shared.SummaryReport.SummaryReportBuilder>();

		// The record scope's department sets (BR-PEV-011: HR's SFR3 departments); read from the Summary Report setting.
		services.AddScoped<Common.Access.IRecordDepartmentSets, Features.Shared.SummaryReport.RecordDepartmentSets>();

		// Shared signature lifecycle (BR-SIG-005/006); lives in Common, so the scan above misses it.
		services.AddScoped<Common.Records.IRecordLifecycle, Common.Records.RecordLifecycle>();

		// Scope-checked file downloads (Plan 00 task 8); IFileStore itself is Infrastructure's.
		services.AddScoped<Common.Files.IRecordFileReader, Common.Files.RecordFileReader>();

		// Plan 08 ruling R26: one SFR3 import at a time per process; a singleton, so the scan above (scoped) cannot add it.
		services.AddSingleton<Features.Sfr3.Sfr3ImportGate>();

		return services;
	}
}
