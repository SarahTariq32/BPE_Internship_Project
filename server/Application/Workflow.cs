using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Portal.Domain;
using Portal.Infrastructure;

namespace Portal.Application;

public sealed class WorkflowOptions
{
    public int SchedulingFollowUpWorkingDays { get; set; } = 1;
    public int PolicyReviewWorkingDays { get; set; } = 2;
    public int ClarificationWorkingDays { get; set; } = 2;
    public int SchedulingReminderWorkingHours { get; set; } = 4;
    public int ApprovalReminderWorkingHours { get; set; } = 8;
    public int OutcomeNotificationWorkingDays { get; set; } = 1;
    public int ReminderPollSeconds { get; set; } = 15;
}

public sealed class Workflow(PortalDb db, TimeProvider clock, IOptions<WorkflowOptions> options)
{
    public static string[] Actions(ApplicationCase item, Actor actor) => (item.Stage, actor.Role) switch
    {
        (Stage.Permission, Roles.HR) => ["permission"],
        (Stage.Completeness, Roles.HR) => ["completeness"],
        (Stage.Correction, Roles.Applicant) => ["correction"],
        (Stage.Correction, Roles.HR) => ["extend-clarification"],
        (Stage.Eligibility, Roles.HR) => ["eligibility"],
        (Stage.Screening, Roles.HR) => ["screening"],
        (Stage.Shortlist, Roles.Manager) => ["shortlist"],
        (Stage.Scheduling, Roles.HR) => ["propose-slot", "confirm-slot", "delay-followup"],
        (Stage.Scheduling, Roles.Applicant or Roles.Panel) => ["slot-response"],
        (Stage.Assessment, Roles.Panel) when item.Opening.SecondaryPanelId != null && item.Opening.PanelId == actor.Id
            => ["panel-rating", "panel-feedback"],
        (Stage.Assessment, Roles.Panel) when item.Opening.SecondaryPanelId == actor.Id => ["panel-rating"],
        (Stage.Assessment, Roles.Panel) when item.Opening.PanelId == actor.Id => ["panel-feedback"],
        (Stage.Recommendation, Roles.Manager) => ["recommendation"],
        (Stage.Approval, Roles.Authority) => ["approval"],
        (Stage.Offer, Roles.HR) => ["offer"],
        (Stage.Policy or Stage.PendingReview, Roles.HR) => ["policy"],
        (Stage.Outcome, Roles.HR) => ["notify"],
        (Stage.Close, Roles.HR) => ["close"],
        _ => []
    };

    public async Task<ApplicationCase> GetCase(Actor actor, int id, CancellationToken ct) =>
        await actor.Scope(db.Cases.Include(x => x.Opening)).SingleOrDefaultAsync(x => x.Id == id, ct)
        ?? throw WorkflowError.Missing();

    public static void Check(ApplicationCase item, Actor actor, string action, string version)
    {
        if (!Actions(item, actor).Contains(action))
            throw new WorkflowError(403, "This action is unavailable for your role or the current stage.");
        if (Convert.ToBase64String(item.Version) != version)
            throw WorkflowError.Conflict("This application changed. Review the latest details.");
    }

    public async Task Execute(Actor actor, int id, string action, Command cmd, CancellationToken ct)
    {
        var item = await GetCase(actor, id, ct);
        Check(item, actor, action, cmd.Version);
        var now = clock.GetUtcNow();
        var from = item.Stage;
        string? publicText = null;
        string? findings = null;
        if (cmd.OverrideReason?.Length > 1000)
            throw WorkflowError.Invalid("Keep the override justification under 1000 characters.");
        if (cmd.Notes?.Length > 4000)
            throw WorkflowError.Invalid("Enter at most 4000 characters.");

        switch (action)
        {
            case "permission":
                item.Stage = Choice(cmd, "permit", "deny") == "permit" ? Stage.Completeness : Stage.Policy;
                if (item.Stage == Stage.Policy) RequireNotes(cmd);
                if (item.Stage == Stage.Completeness && item.Late && !item.Opening.AllowLate)
                    throw WorkflowError.Invalid("The published policy disallows processing late applications.");
                break;
            case "completeness":
                switch (Choice(cmd, "complete", "clarify", "decline-clarification"))
                {
                    case "complete":
                        var provided = await db.Documents.Where(x => x.CaseId == id).Select(x => x.Kind).ToListAsync(ct);
                        if (OpeningValidator.Parts(item.Opening.Documents).Except(provided).Any())
                            throw WorkflowError.Invalid("Request the outstanding required documents before marking complete.");
                        item.Stage = Stage.Eligibility;
                        EligibilityRules.Record(item, now);
                        break;
                    case "clarify":
                        if (!item.Opening.AllowClarification)
                            throw WorkflowError.Invalid("The published policy disallows clarification.");
                        item.Stage = Stage.Correction;
                        item.DueAt = ClarificationDeadline(cmd, now);
                        publicText = "Please correct the application items listed in your inbox.";
                        AddMessage(item, "clarification", $"{RequireNotes(cmd)}\nSubmit your correction by {DeadlineText(item.DueAt.Value)}.", now);
                        break;
                    default:
                        RequireNotes(cmd);
                        item.Stage = Stage.Policy;
                        break;
                }
                break;
            case "extend-clarification":
                var previousDeadline = item.DueAt;
                if (previousDeadline <= now)
                    throw WorkflowError.Conflict("The response deadline passed. HR will review this case under policy.");
                var extension = ClarificationDeadline(cmd, now);
                if (previousDeadline.HasValue && extension <= previousDeadline.Value)
                    throw WorkflowError.Invalid("Choose a new deadline later than the current deadline.");
                item.DueAt = extension;
                AddMessage(item, "clarification-extension", $"{RequireNotes(cmd)}\nNew deadline: {DeadlineText(extension)}.", now);
                break;
            case "eligibility":
                RequireNotes(cmd);
                var decision = Choice(cmd, "eligible", "ineligible");
                if (!item.EligibilityCheckedAt.HasValue) EligibilityRules.Record(item, now);
                findings = EligibilityRules.Summary(item);
                if (decision == "eligible" && (item.DegreeRulePassed == false || item.SemesterRulePassed == false))
                {
                    if (string.IsNullOrWhiteSpace(cmd.OverrideReason))
                        throw WorkflowError.Invalid("Explain the policy exception before overriding a flagged eligibility rule.");
                    findings += $"\nHR override: {cmd.OverrideReason.Trim()}";
                }
                item.Stage = decision == "eligible" ? Stage.Screening : Stage.Policy;
                break;
            case "screening":
                RequireNotes(cmd);
                findings = Scorecard(cmd, item.Opening.ScreeningCriteria);
                item.Stage = Stage.Shortlist;
                break;
            case "shortlist":
                RequireNotes(cmd);
                if (Choice(cmd, "shortlist", "decline") == "decline")
                    item.Stage = Stage.Policy;
                else
                {
                    item.Stage = item.Opening.RequiresAssessment ? Stage.Scheduling : Stage.Recommendation;
                    if (item.Stage == Stage.Scheduling) item.DueAt = BusinessTime.AddWorkingDays(now, options.Value.SchedulingFollowUpWorkingDays);
                    publicText = "You were shortlisted.";
                    AddMessage(item, "shortlist", publicText, now);
                }
                break;
            case "propose-slot":
                var at = cmd.At ?? throw WorkflowError.Invalid("Choose a future slot.");
                if (at <= now || at.Minute is not (0 or 30) || at.Second != 0 || at.Ticks % TimeSpan.TicksPerSecond != 0)
                    throw WorkflowError.Invalid("Choose a future half-hour slot starting on the hour or half hour.");
                db.Slots.Add(new Slot { CaseId = id, PanelId = item.Opening.PanelId!, Start = at.ToUniversalTime(), ProposedAt = now, Place = RequireNotes(cmd) });
                AddMessage(item, "availability", "Please respond to the proposed assessment time on your application.", now);
                AddMessage(item, "availability", "Please respond to the proposed assessment time for this application.", now, item.Opening.PanelId);
                break;
            case "slot-response":
                var responseSlot = await GetSlot(id, cmd, ct);
                var available = Choice(cmd, "available", "unavailable") == "available";
                if (actor.Role == Roles.Applicant) responseSlot.ApplicantAvailable = available;
                else responseSlot.PanelAvailable = available;
                break;
            case "confirm-slot":
                var slot = await GetSlot(id, cmd, ct);
                if (slot.Start <= now || slot.ApplicantAvailable != true || slot.PanelAvailable != true)
                    throw WorkflowError.Conflict("Choose a future slot agreed by the applicant and panel.");
                if (await db.Slots.AnyAsync(x => x.PanelId == slot.PanelId && x.Start == slot.Start && x.Confirmed, ct))
                    throw WorkflowError.Conflict("That panel slot has already been booked.");
                slot.Confirmed = true;
                item.Stage = Stage.Assessment;
                item.DueAt = null;
                publicText = "Your assessment is scheduled.";
                if (item.Opening.SecondaryPanelId is { } reviewer)
                    AddMessage(item, "assessment-review", $"The assessment is scheduled for {DeadlineText(slot.Start)}. {slot.Place}", now, reviewer);
                AddMessage(item, "schedule", $"Assessment at {BusinessTime.Local(slot.Start):yyyy-MM-dd HH:mm} (Pakistan time). {slot.Place}", now);
                break;
            case "delay-followup":
                if (item.DueAt is null || item.DueAt > now || item.DelayReviewedAt.HasValue)
                    throw WorkflowError.Conflict("There is no outstanding scheduling follow-up.");
                RequireNotes(cmd);
                item.DelayReviewedAt = now;
                item.DueAt = null;
                break;
            case "panel-rating":
                RequireNotes(cmd);
                if (await db.Events.AnyAsync(x => x.CaseId == id && x.Action == "panel-rating" && x.ActorId == actor.Id, ct))
                    throw WorkflowError.Conflict("Your independent assessment was already recorded.");
                findings = IndependentRatings(cmd, item.Opening.AssessmentCriteria);
                break;
            case "panel-feedback":
                RequireNotes(cmd);
                if (item.Opening.SecondaryPanelId != null && await db.Events.CountAsync(x =>
                    x.CaseId == id && x.Action == "panel-rating", ct) < 2)
                    throw WorkflowError.Conflict("Both panel members must submit their ratings before joint feedback.");
                findings = Scorecard(cmd, item.Opening.AssessmentCriteria);
                Choice(cmd, "recommend", "do-not-recommend");
                item.Stage = Stage.Recommendation;
                break;
            case "recommendation":
                RequireNotes(cmd);
                Choice(cmd, "recommend", "do-not-recommend");
                item.Stage = Stage.Approval;
                item.DueAt = BusinessTime.AddWorkingDays(now, 3);
                AddMessage(item, "approval-request", $"A recommendation is ready for your decision. Due {DeadlineText(item.DueAt.Value)}.", now, item.Opening.AuthorityId);
                break;
            case "approval":
                RequireNotes(cmd);
                if (Choice(cmd, "approve", "decline") == "approve")
                {
                    item.Outcome = "Selected";
                    item.Stage = Stage.Offer;
                }
                else
                {
                    item.Outcome = "Rejected";
                    item.Stage = Stage.Outcome;
                }
                item.DueAt = BusinessTime.AddWorkingDays(now, options.Value.OutcomeNotificationWorkingDays);
                break;
            case "offer":
                item.Offer = RequireNotes(cmd);
                item.Stage = Stage.Outcome;
                break;
            case "policy":
                RequireNotes(cmd);
                if (item.Stage == Stage.PendingReview && item.DueAt > now)
                    throw WorkflowError.Conflict("This policy review is not due yet.");
                var choice = Choice(cmd, "Pending", "Rejected", "Withdrawn");
                item.Outcome = choice == "Pending" ? null : choice;
                item.DueAt = choice == "Pending"
                    ? cmd.At ?? BusinessTime.AddWorkingDays(now, options.Value.PolicyReviewWorkingDays)
                    : BusinessTime.AddWorkingDays(now, options.Value.OutcomeNotificationWorkingDays);
                item.Stage = choice == "Pending" ? Stage.PendingReview : Stage.Outcome;
                break;
            case "notify":
                var outcomeText = item.Outcome == "Selected" ? item.Offer! :
                    (string.IsNullOrWhiteSpace(cmd.Notes) ? $"Your application outcome is {item.Outcome?.ToLowerInvariant()}." : cmd.Notes);
                AddMessage(item, "final", outcomeText, now);
                publicText = $"Final outcome communicated. {item.Outcome}.";
                item.Stage = Stage.Close;
                item.DueAt = null;
                break;
            case "close":
                item.ClosedAt = now;
                item.Stage = Stage.Closed;
                publicText = "Your application is closed.";
                break;
            default:
                throw WorkflowError.Missing();
        }

        AddEvent(item, actor, action, from, now, $"{cmd.Choice} {cmd.Notes}\n{findings}".Trim(), publicText);
        if (from == Stage.Completeness && item.Stage == Stage.Eligibility)
            db.Events.Add(new CaseEvent { CaseId = id, ActorId = "system", Action = "eligibility-check",
                FromStage = Stage.Eligibility, ToStage = Stage.Eligibility, At = now, Notes = EligibilityRules.Summary(item) });
        await db.SaveChangesAsync(ct);
    }

    public void AddEvent(ApplicationCase item, Actor actor, string action, Stage from,
        DateTimeOffset now, string? notes, string? publicText)
    {
        if (from != item.Stage)
        {
            item.StageAt = now;
            if (item.Stage is Stage.Completeness or Stage.Eligibility or Stage.Screening)
                item.DueAt = BusinessTime.ReviewDueAt(item);
            else if (item.Stage != Stage.Correction && from is (Stage.Completeness or Stage.Eligibility or Stage.Screening or Stage.Correction))
                item.DueAt = null;
        }
        db.Entry(item).Property(x => x.StageAt).IsModified = true; // Touch the case for rowversion on every action.
        db.Events.Add(new CaseEvent { CaseId = item.Id, Action = action, ActorId = actor.Id,
            FromStage = from, ToStage = item.Stage, At = now, Notes = notes, PublicText = publicText });
    }

    private DateTimeOffset ClarificationDeadline(Command cmd, DateTimeOffset now)
    {
        var deadline = cmd.At ?? BusinessTime.AddWorkingDays(now, options.Value.ClarificationWorkingDays);
        return deadline > now ? deadline.ToUniversalTime()
            : throw WorkflowError.Invalid("Choose a future clarification deadline.");
    }

    public static string DeadlineText(DateTimeOffset due) => $"{BusinessTime.Local(due):yyyy-MM-dd HH:mm} PKT";

    private void AddMessage(ApplicationCase item, string kind, string text, DateTimeOffset now, string? recipient = null) =>
        db.Messages.Add(new Message { CaseId = item.Id, RecipientId = recipient ?? item.ApplicantId, Kind = kind, Text = text, SentAt = now });

    private async Task<Slot> GetSlot(int id, Command cmd, CancellationToken ct) =>
        await db.Slots.SingleOrDefaultAsync(x => x.Id == cmd.SlotId && x.CaseId == id && !x.Confirmed, ct)
        ?? throw WorkflowError.Invalid("Choose a proposed slot.");

    private static string IndependentRatings(Command cmd, string criteria)
    {
        var names = OpeningValidator.Criteria(criteria);
        if (cmd.Ratings is null || cmd.Ratings.Count != names.Length ||
            names.Any(name => !cmd.Ratings.TryGetValue(name, out var score) || score is < 1 or > 5))
            throw WorkflowError.Invalid("Rate every assessment criterion from 1 to 5.");
        return string.Join(Environment.NewLine, names.Select(name => $"{name}: {cmd.Ratings[name]}/5"));
    }

    private static string Scorecard(Command cmd, string criteria)
    {
        var names = OpeningValidator.Criteria(criteria);
        if (cmd.Findings is null || cmd.Findings.Count != names.Length ||
            names.Any(name => !cmd.Findings.TryGetValue(name, out var finding) ||
                string.IsNullOrWhiteSpace(finding) || finding.Length > 600))
            throw WorkflowError.Invalid("Record a finding of up to 600 characters against every published criterion.");
        return string.Join(Environment.NewLine, names.Select(name => $"{name}: {cmd.Findings[name].Trim()}"));
    }

    private static string Choice(Command cmd, params string[] values) =>
        values.Contains(cmd.Choice) ? cmd.Choice! : throw WorkflowError.Invalid("Select a valid decision.");

    private static string RequireNotes(Command cmd) =>
        !string.IsNullOrWhiteSpace(cmd.Notes) ? cmd.Notes.Trim() : throw WorkflowError.Invalid("Enter the required details.");
}

public static class BusinessTime
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(5);
    public static DateTimeOffset Local(DateTimeOffset time) => time.ToOffset(Offset);
    public static DateTimeOffset? ReviewDueAt(ApplicationCase item) => item.Stage switch
    {
        Stage.Completeness => AddWorkingDays(item.ReceivedAt, 2),
        Stage.Eligibility => AddWorkingDays(item.StageAt, 3),
        Stage.Screening => AddWorkingDays(item.Opening.Deadline, 5),
        _ => null
    };

    public static bool Within(DateTimeOffset start, DateTimeOffset end, int days) =>
        end <= AddWorkingDays(start, days);

    public static DateTimeOffset AddWorkingDays(DateTimeOffset time, int days) => AddWorkingHours(time, days * 8);

    public static DateTimeOffset AddWorkingHours(DateTimeOffset time, double hours)
    {
        var local = Local(time);
        var remaining = TimeSpan.FromHours(hours);
        while (remaining > TimeSpan.Zero)
        {
            var open = new DateTimeOffset(local.Date.AddHours(9), Offset);
            var close = open.AddHours(8);
            if (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || local >= close)
            {
                local = open.AddDays(1);
                continue;
            }
            if (local < open) local = open;
            var available = close - local;
            if (remaining <= available) return (local + remaining).ToUniversalTime();
            remaining -= available;
            local = open.AddDays(1);
        }
        return local.ToUniversalTime();
    }
}








