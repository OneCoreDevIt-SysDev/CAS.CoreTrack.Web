using FluentValidation;

namespace CAS.CoreTrack.Application.Features.Evr;

// Request shape of the Team Roster writes (BR-EVR-007; old TeamRosterRules.cs:10-32): 400. Anything that needs the
// database (an inactive team, a duplicate, an inactive lead) is the service's 409.

public sealed class SaveEvrRosterTeamRequestValidator : AbstractValidator<SaveEvrRosterTeamRequest>
{
	public SaveEvrRosterTeamRequestValidator()
	{
		// BR-EVR-007: the trimmed name is required and at most 100 characters.
		RuleFor(x => x.TeamName).Must(n => EvrRosterRules.NormalizeName(n).Length > 0)
			.WithMessage(EvrRosterRules.TeamNameRequired);
		RuleFor(x => x.TeamName).Must(n => EvrRosterRules.NormalizeName(n).Length <= EvrRosterRules.MaxTeamNameLength)
			.WithMessage(EvrRosterRules.TeamNameTooLong);
	}
}

public sealed class AssignEvrEmployeeRosterRequestValidator : AbstractValidator<AssignEvrEmployeeRosterRequest>
{
	public AssignEvrEmployeeRosterRequestValidator()
	{
		// BR-EVR-007: employee and team are required; nobody is their own team lead.
		RuleFor(x => x.EmployeeId).GreaterThan(0).WithMessage(EvrRosterRules.EmployeeRequired);
		RuleFor(x => x.TeamId).GreaterThan(0).WithMessage(EvrRosterRules.TeamRequired);
		RuleFor(x => x.TeamLeadId).Must((x, lead) => lead is null || lead != x.EmployeeId)
			.WithMessage(EvrRosterRules.OwnTeamLead);
	}
}

public sealed class UpdateEvrEmployeeRosterRequestValidator : AbstractValidator<UpdateEvrEmployeeRosterRequest>
{
	public UpdateEvrEmployeeRosterRequestValidator()
	{
		// BR-EVR-007: the team is required. The own-lead check needs the stored employee, so the service makes it.
		RuleFor(x => x.TeamId).GreaterThan(0).WithMessage(EvrRosterRules.TeamRequired);
	}
}
