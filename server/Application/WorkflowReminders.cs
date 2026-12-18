using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Portal.Domain;
using Portal.Infrastructure;

namespace Portal.Application;

public sealed class WorkflowReminders(PortalDb db, Workflow workflow, TimeProvider clock,
    IOptions<WorkflowOptions> options)
{
    public async Task Run(CancellationToken ct)
    {
        var ids = await db.Cases.AsNoTracking()
            .Where(x => x.Stage == Stage.Correction || x.Stage == Stage.Scheduling || x.Stage == Stage.Approval ||
                x.Stage == Stage.PendingReview || x.Stage == Stage.Offer || x.Stage == Stage.Outcome)
            .OrderBy(x => x.Id).Select(x => x.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            try { await Process(id, ct); }
            catch (DbUpdateConcurrencyException) { /* A staff or applicant action won the race. Recheck on the next pass. */ }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
            { /* A concurrent transaction changed eligibility for this notice or already saved it. */ }
            catch (SqlException ex) when (ex.Number == 1205) { /* Retry the current state on the next pass. */ }
            finally { db.ChangeTracker.Clear(); }
        }
    }

    private async Task Process(int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var item = await db.Cases.Include(x => x.Opening).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return;
        var now = clock.GetUtcNow();
        var previous = item.Stage;
        var stageKey = item.StageAt.UtcTicks;
        switch (previous)
        {
            case Stage.Correction when item.DueAt.HasValue:
                var due = item.DueAt.Value;
                if (due <= now)
                {
                    item.Stage = Stage.Policy;
                    workflow.AddEvent(item, new Actor("system", "System"), "clarification-expired", previous, now,
                        "Response deadline passed. HR must determine the outcome under policy.",
                        "Your clarification deadline passed. HR will review your application.");
                    await Notice(item, item.ApplicantId, "clarification-expired", $"expiry-{due.UtcTicks}",
                        "Your clarification deadline passed. HR will review your application. No final decision has been made.", now, ct);
                    await NotifyHr(item, "clarification-review", $"review-{due.UtcTicks}",
                        "The applicant's clarification deadline passed. Review this case under the published policy.", now, ct);
                }
                else if (now >= due - TimeSpan.FromHours(4))
                {
                    await Notice(item, item.ApplicantId, "clarification-reminder", $"clarify-{due.UtcTicks}",
                        $"Please submit your requested corrections by {Workflow.DeadlineText(due)}.", now, ct);
                }
                break;
            case Stage.Scheduling:
                await Scheduling(item, now, ct);
                break;
            case Stage.Approval when item.DueAt.HasValue:
                if (item.DueAt <= now || now >= BusinessTime.AddWorkingHours(item.StageAt, options.Value.ApprovalReminderWorkingHours))
                    await Notice(item, item.Opening.AuthorityId, "approval-reminder", $"approval-{stageKey}",
                        $"An assigned recommendation is awaiting your decision. Due {Workflow.DeadlineText(item.DueAt.Value)}.", now, ct);
                if (item.DueAt <= now)
                    await NotifyHr(item, "approval-overdue", $"approval-overdue-{stageKey}",
                        "An authority decision is overdue. Check the assigned approver and follow up.", now, ct);
                break;
            case Stage.Offer or Stage.Outcome when item.DueAt <= now:
                await NotifyHr(item, "outcome-notification-overdue", $"outcome-{item.DueAt.Value.UtcTicks}",
                    "The applicant is waiting for a final outcome. Complete any approved offer and communicate the decision.", now, ct);
                break;
            case Stage.PendingReview when item.DueAt <= now:
                await NotifyHr(item, "policy-review-due", $"policy-{item.DueAt.Value.UtcTicks}",
                    "This pending application is due for an HR policy review.", now, ct);
                break;
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task Scheduling(ApplicationCase item, DateTimeOffset now, CancellationToken ct)
    {
        if (item.DueAt <= now && item.DelayReviewedAt is null)
            await NotifyHr(item, "scheduling-follow-up", $"monitor-{item.StageAt.UtcTicks}",
                "Assessment coordination is overdue. Record a scheduling follow-up while coordination continues.", now, ct);

        var slot = await db.Slots.Where(x => x.CaseId == item.Id && !x.Confirmed)
            .OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        if (slot is null || slot.Start <= now || slot.ApplicantAvailable == false || slot.PanelAvailable == false ||
            now < BusinessTime.AddWorkingHours(slot.ProposedAt ?? item.StageAt, options.Value.SchedulingReminderWorkingHours))
            return;

        var text = $"Please respond to the proposed assessment slot at {Workflow.DeadlineText(slot.Start)}.";
        if (slot.ApplicantAvailable is null)
            await Notice(item, item.ApplicantId, "availability-reminder", $"slot-{slot.Id}", text, now, ct);
        if (slot.PanelAvailable is null)
            await Notice(item, slot.PanelId, "availability-reminder", $"slot-{slot.Id}", text, now, ct);
    }

    private async Task NotifyHr(ApplicationCase item, string kind, string key, string text,
        DateTimeOffset now, CancellationToken ct)
    {
        var staff = await (from userRole in db.UserRoles join role in db.Roles on userRole.RoleId equals role.Id
            where role.Name == Roles.HR select userRole.UserId).ToListAsync(ct);
        foreach (var recipient in staff)
            await Notice(item, recipient, kind, key, text, now, ct);
    }

    private async Task Notice(ApplicationCase item, string recipient, string kind, string key, string text,
        DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Messages.AnyAsync(x => x.CaseId == item.Id && x.RecipientId == recipient &&
            x.ReminderKey == key, ct)) return;
        db.Messages.Add(new Message { CaseId = item.Id, RecipientId = recipient, Kind = kind, ReminderKey = key,
            Text = text, SentAt = now });
    }
}

public sealed class WorkflowReminderWorker(IServiceScopeFactory scopes, IOptions<WorkflowOptions> options,
    ILogger<WorkflowReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.ReminderPollSeconds));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<WorkflowReminders>().Run(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                log.LogWarning("Reminder pass failed with {ErrorType}; it will retry.", error.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}


