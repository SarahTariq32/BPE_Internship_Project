using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Portal.Domain;
using Portal.Infrastructure;

namespace Portal.Application;

public sealed record Metric(string Name, int Met, int Total, string Target);

public static class Reports
{
    public static async Task<Metric[]> Run(PortalDb db, int? openingId, IOptions<WorkflowOptions> options, CancellationToken ct)
    {
        var cases = await db.Cases.AsNoTracking().Where(x => openingId == null || x.OpeningId == openingId)
            .Select(x => new { x.Id, x.ReceivedAt, x.Opening.Deadline, x.Outcome }).ToListAsync(ct);
        var events = (await (from evt in db.Events.AsNoTracking()
            join item in db.Cases on evt.CaseId equals item.Id
            where openingId == null || item.OpeningId == openingId
            orderby evt.Id
            select evt).ToListAsync(ct)).ToLookup(x => x.CaseId);
        var slots = (await (from slot in db.Slots.AsNoTracking()
            join item in db.Cases on slot.CaseId equals item.Id
            where openingId == null || item.OpeningId == openingId
            orderby slot.Id
            select slot).ToListAsync(ct)).ToLookup(x => x.CaseId);

        var completeness = new List<bool>();
        var incomplete = new List<bool>();
        var eligibility = new List<bool>();
        var screening = new List<bool>();
        var scheduling = new List<bool>();
        var approvals = new List<bool>();
        var communicated = new List<bool>();
        var communicatedOnTime = new List<bool>();
        var noticeDays = options.Value.OutcomeNotificationWorkingDays;
        var firstSlot = new List<bool>();
        var feedback = new List<bool>();
        foreach (var item in cases)
        {
            var history = events[item.Id];
            CaseEvent? Event(string action) => history.FirstOrDefault(x => x.Action == action);
            if (Event("completeness") is { } first)
            {
                completeness.Add(BusinessTime.Within(item.ReceivedAt, first.At, 2));
                incomplete.Add(first.ToStage != Stage.Eligibility);
            }
            if (Event("eligibility") is { } eligible && history.FirstOrDefault(x => x.ToStage == Stage.Eligibility) is { } entered)
                eligibility.Add(BusinessTime.Within(entered.At, eligible.At, 3));
            if (Event("screening") is { } screened)
                screening.Add(BusinessTime.Within(item.Deadline, screened.At, 5));
            if (Event("confirm-slot") is { } scheduled && Event("shortlist") is { } shortlisted)
                scheduling.Add(BusinessTime.Within(shortlisted.At, scheduled.At, 3));
            if (Event("approval") is { } approval && Event("recommendation") is { } recommendation)
                approvals.Add(BusinessTime.Within(recommendation.At, approval.At, 3));
            if (item.Outcome != null) communicated.Add(Event("notify") != null);
            if (Event("notify") is { } notice && history.LastOrDefault(x => x.At <= notice.At &&
                (x.Action is "approval" or "policy") && (x.ToStage is Stage.Offer or Stage.Outcome)) is { } decided)
                communicatedOnTime.Add(BusinessTime.Within(decided.At, notice.At, noticeDays));
            if (slots[item.Id].FirstOrDefault() is { } attempt &&
                (attempt.Confirmed || attempt.ApplicantAvailable == false || attempt.PanelAvailable == false ||
                 slots[item.Id].Any(x => x.Confirmed)))
                firstSlot.Add(attempt.Confirmed);
            if (Event("panel-feedback") is { } assessment)
                feedback.Add(!string.IsNullOrWhiteSpace(assessment.Notes));
        }

        static Metric Measure(string name, List<bool> values, string target) =>
            new(name, values.Count(x => x), values.Count, target);

        return
        [
            new("Applications with recorded status", cases.Count, cases.Count, "100%"),
            Measure("Completeness on time", completeness, "Within 2 working days"),
            Measure("Eligibility on time", eligibility, "Within 3 working days"),
            Measure("Screening on time", screening, "Within 5 working days of deadline"),
            Measure("CT1 scheduling on time", scheduling, "Within 3 working days"),
            Measure("Approval on time", approvals, "Within 3 working days"),
            Measure("Initially incomplete", incomplete, "10% or less"),
            Measure("First-attempt slot confirmed", firstSlot, "90%"),
            Measure("Completed assessments with feedback", feedback, "100%"),
            Measure("Final outcomes communicated", communicated, "100%"),
            Measure("Outcome notifications on time", communicatedOnTime, $"Within {noticeDays} working day(s)")
        ];
    }
}
