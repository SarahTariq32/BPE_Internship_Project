# Deliverable 3 automation

The portal follows Deliverable 2's roles and decisions and applies Deliverable 3's improvements to the work between them. HR still checks the case and makes the eligibility and policy decisions. The Hiring Manager shortlists and recommends. The assigned Approving Authority makes the final approval decision. HR communicates the outcome and closes the record.

| Redesign improvement | Implemented behavior |
|---|---|
| Prevent missing records | The applicant form validates required personal and academic fields and shows Ready or Missing for each required attachment. A permitted clarification still gives the applicant a way to correct missing or unreadable evidence on the existing case. |
| Rule-based eligibility with HR exceptions | When HR marks a case complete, the server checks the published degree and minimum semester and saves the findings with a timestamp. HR reviews skills and evidence and records the decision. Marking a flagged case eligible requires an explicit policy exception justification saved in the case history. |
| Clarification deadlines | HR may choose a response deadline when requesting clarification or use the default of two working days. The portal communicates it in Pakistan time. HR can extend an open deadline with a reason. The portal reminds the applicant within four hours of the deadline, blocks late correction, and sends an expired case and an inbox notice to HR for policy determination. No automatic rejection is issued. |
| Scheduling and approval reminders | A background worker checks outstanding work every 15 seconds while the portal is running. It reminds only the candidate or panel lead still owing an availability response after four working hours. Assigned approvers get a reminder after eight working hours. Overdue approvals and scheduling follow-ups appear in the HR inbox and queue. A scheduling follow-up leaves coordination active. |
| Independent panel ratings | An assessment opening can assign one panel lead and a different second reviewer. Each provides a private 1–5 rating for every published criterion. The lead can view both sets and record joint feedback only after both submissions. An opening with one assigned representative continues to use the single joint feedback path. |
| Outcome notification deadline | HR gets a notice if a final result is still waiting to be communicated after one working day. The reports measure timely outcome communications from the approval or final policy decision. A pending policy case still reappears for human review when its own review date arrives. |

Reminders use the same recipient-protected portal inbox for staff and applicants. SQL Server prevents duplicate delivery of the same reminder for the same recipient and workflow event. When the application restarts, the worker picks up persisted open tasks. The analysis's predicted cycle-time and cost improvements are scenario estimates. The dashboard reports recorded events from the app.

## Demo the redesign

- Submit a case without a CV. As HR, request clarification and give it a short future response deadline. Check the applicant inbox for the request and reminder. Extend the date from HR if needed. When a short deadline expires, check that the case enters HR Policy with no final outcome.
- Submit a complete case with a degree that differs from the published degree. After HR records completeness, compare the objective findings at Eligibility. To demonstrate an override, choose Eligible, add your eligibility review notes, and add a policy exception justification.
- To test independent scoring, create a new CT1 opening and assign the demo panel lead and `panelreviewer@internship.example` as its optional second reviewer. HR publishes the opening. After the lead and applicant agree on the slot and HR confirms it, both panel accounts can score. The lead then enters joint feedback before the manager recommends.
- Existing openings with a single reviewer and CT2 openings follow their normal workflows.

Local timing defaults are configured in the server Workflow options. Override them with environment settings `Workflow__ClarificationWorkingDays`, `Workflow__SchedulingReminderWorkingHours`, `Workflow__ApprovalReminderWorkingHours`, `Workflow__OutcomeNotificationWorkingDays`, and `Workflow__ReminderPollSeconds`. Working time follows the project demo calendar. See [verification](tests/RESULTS.md) for executed tests.
