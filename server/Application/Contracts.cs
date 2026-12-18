using System.Security.Claims;
using FluentValidation;
using Portal.Domain;

namespace Portal.Application;

public sealed record Actor(string Id, string Role)
{
    public static Actor From(ClaimsPrincipal user) =>
        new(user.FindFirstValue(ClaimTypes.NameIdentifier)!, user.FindFirstValue(ClaimTypes.Role)!);

    public IQueryable<ApplicationCase> Scope(IQueryable<ApplicationCase> cases) => Role switch
    {
        Roles.Applicant => cases.Where(x => x.ApplicantId == Id),
        Roles.HR => cases,
        Roles.Manager => cases.Where(x => x.Opening.ManagerId == Id),
        Roles.Panel => cases.Where(x =>
            (x.Stage == Stage.Scheduling && x.Opening.PanelId == Id) ||
            (x.Stage == Stage.Assessment && (x.Opening.PanelId == Id || x.Opening.SecondaryPanelId == Id))),
        Roles.Authority => cases.Where(x => x.Opening.AuthorityId == Id &&
            (x.Stage == Stage.Approval || x.Stage == Stage.Offer || x.Stage == Stage.Outcome ||
             x.Stage == Stage.Close || x.Stage == Stage.Closed)),
        _ => cases.Where(x => false)
    };
}

public sealed record Command(string Version, string? Choice, string? Notes, int? SlotId, DateTimeOffset? At, Dictionary<string, string>? Findings = null, string? OverrideReason = null, Dictionary<string, int>? Ratings = null);
public sealed record Credentials(string Email, string Password);
public sealed class CredentialsValidator : AbstractValidator<Credentials>
{
    public CredentialsValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254).EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed record OpeningInput(string Title, string Description, string Degree, int MinimumSemester,
    string Skills, string Documents, string ScreeningCriteria, string AssessmentCriteria, bool RequiresAssessment,
    bool AllowLate, bool AllowClarification, DateTimeOffset Deadline, string AuthorityId, string? PanelId, string? SecondaryPanelId = null);

public sealed class OpeningValidator : AbstractValidator<OpeningInput>
{
    public OpeningValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.Degree).NotEmpty().MaximumLength(120);
        RuleFor(x => x.MinimumSemester).InclusiveBetween(1, 16);
        RuleFor(x => x.Skills).MaximumLength(2000);
        RuleFor(x => x.ScreeningCriteria).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.AssessmentCriteria).NotEmpty().When(x => x.RequiresAssessment);
        RuleFor(x => x.AssessmentCriteria).MaximumLength(2000);
        RuleFor(x => x.Documents).NotEmpty().MaximumLength(300).Must(value =>
            value is not null && Parts(value).Length is >= 1 and <= 5 &&
            Parts(value).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Parts(value).Length)
            .WithMessage("Enter up to five distinct document names, separated by commas.");
        RuleFor(x => x.Deadline).GreaterThan(_ => DateTimeOffset.UtcNow);
        RuleFor(x => x.AuthorityId).NotEmpty();
        RuleFor(x => x.PanelId).NotEmpty().When(x => x.RequiresAssessment);
        RuleFor(x => x.SecondaryPanelId).Must((opening, reviewer) => reviewer != opening.PanelId)
            .When(x => x.RequiresAssessment && !string.IsNullOrWhiteSpace(x.SecondaryPanelId))
            .WithMessage("Choose a different secondary panel reviewer.");
    }

    public static string[] Criteria(string text) => text.Split([';', '\n'], StringSplitOptions.TrimEntries |
        StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    public static string[] Parts(string input) =>
        input.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

public sealed class WorkflowError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
    public static WorkflowError Invalid(string message) => new(400, message);
    public static WorkflowError Missing() => new(404, "This record is unavailable.");
    public static WorkflowError Conflict(string message) => new(409, message);
}



