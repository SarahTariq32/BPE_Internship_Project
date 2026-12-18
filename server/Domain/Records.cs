using System.ComponentModel.DataAnnotations;

namespace Portal.Domain;

public static class Roles
{
    public const string Applicant = "Applicant", HR = "HR", Manager = "HiringManager",
        Panel = "EvaluationPanel", Authority = "ApprovingAuthority";
    public static readonly string[] All = [Applicant, HR, Manager, Panel, Authority];
}

public enum Stage
{
    Permission, Completeness, Correction, Eligibility, Screening, Shortlist, Scheduling,
    Assessment, Recommendation, Approval, Offer, Policy, PendingReview, Outcome, Close, Closed
}

public sealed class Opening
{
    public int Id { get; set; }
    public string ManagerId { get; set; } = "";
    public string AuthorityId { get; set; } = "";
    public string? PanelId { get; set; }
    public string? SecondaryPanelId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Degree { get; set; } = "";
    public int MinimumSemester { get; set; }
    public string Skills { get; set; } = "";
    public string Documents { get; set; } = "";
    public string ScreeningCriteria { get; set; } = "";
    public string AssessmentCriteria { get; set; } = "";
    public bool RequiresAssessment { get; set; }
    public bool AllowLate { get; set; }
    public bool AllowClarification { get; set; }
    public DateTimeOffset Deadline { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}

public sealed class ApplicationCase
{
    public int Id { get; set; }
    public int OpeningId { get; set; }
    public Opening Opening { get; set; } = null!;
    public string ApplicantId { get; set; } = "";
    public Guid SubmissionId { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Degree { get; set; } = "";
    public int Semester { get; set; }
    public string Skills { get; set; } = "";
    public bool Late { get; set; }
    public Stage Stage { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset StageAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset? DelayReviewedAt { get; set; }
    public DateTimeOffset? EligibilityCheckedAt { get; set; }
    public bool? DegreeRulePassed { get; set; }
    public bool? SemesterRulePassed { get; set; }
    public string? Outcome { get; set; }
    public string? Offer { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    [Timestamp] public byte[] Version { get; set; } = [];
}

public sealed class CaseEvent
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public string Action { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string? Notes { get; set; }
    public string? PublicText { get; set; }
    public Stage FromStage { get; set; }
    public Stage ToStage { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed class Document
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public string Kind { get; set; } = "";
    public DateTimeOffset UploadedAt { get; set; }
    public byte[] Content { get; set; } = [];
}

public sealed class Message
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public string RecipientId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    [MaxLength(100)] public string? ReminderKey { get; set; }
}

public sealed class Slot
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public string PanelId { get; set; } = "";
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset? ProposedAt { get; set; }
    public string Place { get; set; } = "";
    public bool? ApplicantAvailable { get; set; }
    public bool? PanelAvailable { get; set; }
    public bool Confirmed { get; set; }
}

