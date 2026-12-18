# Internship Application and Approval Workflow
## Final one-day implementation specification

**Release target.** Run one Angular portal backed by one ASP.NET Core API and one Microsoft SQL Server database on the demonstration machine. Starting from a new applicant account, the team must be able to submit evidence, process a case through either recruitment route, communicate the outcome and reopen the saved record after a restart. Use SSMS to inspect the database. This document supersedes the earlier implementation schedules and is the build brief for the next prompt.

### 1. Scope and decisions

The proposal defines the ten processes and business rules. Deliverable 2 defines the operational owners, gateways, loops and timers. The case/function matrix defines CT1/CT2 and F1–F18. The stakeholder matrix informs confidentiality and visibility. Both priority matrices put approval/offer, notification/closure and screening first for redesign. Deliverable 3 informs the checklist, eligibility assistance, scorecard, scheduling and wait-time measures. Its simulated volumes, selection rates, costs and durations are reference data for the academic report. Human decisions determine every demonstration outcome.

Use five roles: Applicant, HR, Hiring Manager, Evaluation Panel and Approving Authority. HR handles coordination and prepares offers. A single assigned panel representative enters the joint assessment. A manager owns each opening. Record the assigned approver and CT1 panel representative. Publish each opportunity once and freeze the criteria, deadline and route on publication. An application starts at receipt and ends at closure.

**Proposed demo policy defaults** (team choices, editable without changing workflow code): register late submissions, mark them late and route them for HR's processing-permission decision against the published late policy. Publish the clarification allowance per opening; seed one opening that allows clarification. HR decides after each recheck under that policy. Pending cases receive a required next review date. Default scheduling follow-up after one working day and pending review after two, with explicit due times available for demonstration. A due date triggers a human task. No timer rejects a candidate. Use Asia/Karachi local time for display and a Monday–Friday 09:00–17:00 working calendar, excluding weekends only for demo calculations. Store instants in UTC. Use the applicant's portal inbox as the designated channel and a printable HTML offer. Use fictional demo data.

### 2. One workflow, two recruitment routes

| Process | Owner and action | Result persisted and next owner |
|---|---|---|
| P1 · F1–F2 | Manager defines role, criteria, evidence, deadline, late/clarification policies and assessment requirement. HR publishes. | Published opportunity available to applicants. |
| P2 · F3 | Applicant enters personal/academic details, attaches documents and submits. HR checks processing permission. | Receipt, reference, applicant and opportunity recorded. Permitted → completeness. Denied → HR policy determination. |
| P3 · F4 | HR checks required fields and the evidence itself. For an incomplete case, record missing items and the clarification decision. | Complete → eligibility. Clarification allowed → message applicant → updated evidence → same case returns for recheck. Disallowed → policy determination. Keep both review passes. |
| P4 · F5 | Display automatic comparisons for published degree and semester rules. HR verifies ambiguous entries, skills and other requirements, then records result and reasons. | Eligible → screening. Ineligible → policy determination with unmet criteria. |
| P5 · F6 | HR evaluates evidence against the published screening criteria, recording strengths and concerns. | Completed scorecard → manager shortlist queue. A weak score still requires a manager decision. |
| P6 · F7 | Manager decides shortlist with a reason and confirms the published route. | Not shortlisted → policy determination. Shortlisted → applicant update. CT1 → scheduling. CT2 → manager recommendation. |
| P7 · F8, CT1 | HR proposes slots, candidate and panel respond, HR confirms an agreed future slot and sends details. An unavailable date leads to another proposal. | Save each attempt, confirmed time/place or meeting details, and schedule notice. T_monitor makes a delay visible while coordination continues. |
| P8 · F9, CT1 | Panel conducts assessment outside portal and submits criterion-based feedback and a panel recommendation. | Completed feedback → manager recommendation. Favorable and unfavorable findings are available to the manager. |
| P9 · F10–F12 | Manager submits hiring recommendation. Assigned authority approves or declines. HR prepares the offer only after approval. | Approval and prepared offer → HR outcome queue. Decline → same queue without an offer. |
| P10 · F13–F14 | HR posts applicant-visible outcome and then closes. | Selected, rejected or withdrawn outcome, sent time and closure time. Read time is separate. Pending stays open. |

**Policy determination:** HR reviews a denied, unclarifiable, ineligible or non-shortlisted case. Record a policy-supported outcome and reason, or Pending plus next review date. A final policy outcome proceeds to notification and closure. T_review returns a due pending case to HR for another determination. A withdrawal can be recorded from a documented applicant request. Selection requires the approved offer path.

**F15–F18:** A protected case record holds evidence; an event history drives status and applicant-visible milestones; HR's queue shows delays and summary counts; slot responses and follow-up notes support coordination. Log an independent scheduling follow-up without changing the main stage. Compute due work from persisted dates on dashboard refresh, including after a restart.

### 3. What to reuse from the previous project

| Previous technique | Implementation decision for this portal |
|---|---|
| Clean layers, DI, repositories, DTOs | Build one deployable backend with Domain, Application, Infrastructure and API folders. Domain owns stages and transition rules. Application services own commands, access decisions and transactions. Infrastructure owns EF Core and Identity. Wire dependencies centrally. Use a focused query or repository when several actions share an assignment-scoped lookup. Use explicit DTO projections for applicant, panel and staff views. |
| Validation, options, enums, async | Use strongly typed roles/stages, typed options validated at startup, and FluentValidation validators called explicitly at the API boundary. Pass CancellationToken to async reads, uploads and saves. Check business prerequisites server-side inside each command. |
| Pagination, filters, sorting | Apply access scope in SQL before counting and paging. Default queue page size 20, maximum 100. Allowlisted filters for opportunity, stage and overdue status. Stable sort by stage-entry time and ID, oldest waiting first. |
| Middleware, OpenAPI, logging | Configure correlation, global exception handling, HTTPS, routing, authentication, request limiting, authorization and antiforgery validation. Develop against local OpenAPI contracts. Use built-in structured console logging with levels and a server-generated trace ID. Store decision history in the database. Console diagnostics satisfy the terminal-only requirement without a rolling log-file sink. |
| Identity, roles, sessions, throttling | Use ASP.NET Core Identity password hashing, same-origin session cookies, role and resource authorization, sign-in throttling and upload limits. Angular calls relative /api URLs. An HTTPS development proxy and single-origin demo host eliminate the need for cross-origin cookies or permissive CORS. JWT signing secrets, refresh-token storage and bearer interceptors add no value to this deployment. |
| Angular patterns | Standalone components, typed DTOs, feature API services, signals for local state, reactive forms, field errors, role-aware guards and a shared HTTP error interceptor. Use responsive CSS, accessible labels, loading/empty/error states and inline action confirmations. Keep native forms and tables for the first release. |
| External integrations and background work | Use an ordinary file input per required document, database inbox, persisted due dates and manual refresh. Live push, AI/search, streaming, external HTTP clients, caching, cache invalidation, digest workers and additional UI libraries have no required business function in this release. |

### 4. Screen and API contract

Angular routes: openings and opening detail, sign in/register, my applications/inbox, staff queue, opportunity editor and case detail. Render the current stage, responsible role, relevant evidence and allowed actions on each case. The API supplies allowed actions for rendering and validates them independently on submission. Applicants see public milestones and their messages. Internal scores, HR notes and approval reasons stay in staff projections. Use a common queue, form layout, status timeline and alert component across roles.

| API family | Minimum contract |
|---|---|
| /api/auth | Antiforgery bootstrap, applicant registration, login, logout and current user. Server assigns the Applicant role on public registration. |
| /api/opportunities | List published openings, get requirements, save manager draft, publish as HR. |
| /api/applications | Submit an opportunity-specific application with files, list own/assigned cases, get role-specific case detail and download authorized document versions. |
| /api/applications/{id}/… | Named POST actions for permission, completeness, clarification response, eligibility, screening, shortlist, policy determination, slot proposals/responses/confirmation, panel feedback, recommendation, approval decision, offer preparation, outcome communication and closure. Include the expected case version for decisions. |
| /api/work, /api/inbox | Role-filtered queue, HR summary, due reviews/follow-ups, record follow-up completion, list own messages and mark read. |

No unrestricted status-edit endpoint. Return 400 with safe field errors, 401 for expired sessions, 403 for a forbidden role, 404 for an invisible record, 409 for stale decisions/slot conflicts and 429 for throttling. On conflict Angular reloads the case and lets the user see what already succeeded. The interceptor must never automatically retry a decision.

### 5. SQL Server and integrity rules

Use EF Core migrations and a dedicated LocalDB database, Windows authentication and SSMS. Choose compatible installed SDK and package versions at startup, record the selections and commit lockfiles. The main tables are:

- **Identity users/roles; Opportunities.** Include assigned staff, published requirements, eligibility fields, criteria, required document types, CT1/CT2, deadline and policy values.
- **Applications; ApplicationDocuments.** Store opportunity, owner, submitted data, stage, outcome, stage-entry and closure times, receipt reference and SQL rowversion. Use a unique client submission ID scoped to the applicant to handle accidental duplicate intake. Documents carry type, size, private binary content, upload time and version. A correction preserves the previous version.
- **Reviews; Recommendations; ApprovalDecisions; Offers.** Reviews append findings, reasons, criterion-level results, actor and timestamps for each pass. Distinguish panel recommendation from the manager's hiring recommendation. One final authority decision per recommendation and one offer per approved case.
- **AssessmentSlots; SlotResponses; Bookings.** Store panel/availability interval, participant responses and each attempted agreement. Use shared fixed nonoverlapping panel slots in the demo. Unique confirmed booking per slot and per application. Confirm booking and schedule message together.
- **Messages; FollowUps; CaseEvents.** Store recipient-specific messages with sent/read times, due items with type/owner/completion, and immutable workflow history. One final outcome message per application. Keep public milestone text separate from internal reasons.

Every action checks actor, assignment, current version, stage, prerequisites and evidence, then commits the record change, audit event and any required message atomically. A failed save leaves the previous state intact. Time-only concerns such as opening an inbox message update their own records. Scope and index queries by opportunity, owner/assignee, stage and due date.

### 6. Security and failure behavior

- Use Identity cookies marked HttpOnly and Secure over local HTTPS. Bootstrap ASP.NET Core antiforgery tokens and use Angular's same-origin XSRF cookie/header convention. Validate all mutating browser requests, including login and uploads. Refresh the request token after authentication changes. Keep authentication cookies inaccessible to JavaScript. [ASP.NET Core antiforgery guidance](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery)
- Provision staff locally through an explicit setup command. Prompt for demo passwords without echo or use development User Secrets. Required secret configuration must fail closed with the setting name only. Use integrated SQL authentication. Never place passwords, tokens, sensitive connection strings or fallback signing keys in code, migrations, browser bundles, sample config, launch profiles or README commands. User Secrets are for the developer machine. [Development secret storage](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets)
- Use global API exception handling in development and demo. Unexpected failures return safe ProblemDetails with an opaque trace ID. Angular displays “We couldn't complete this action. Reference …”. The developer terminal receives the matching trace ID, operation, exception type and diagnostic stack with sensitive details excluded. Suppress raw bodies, cookies, headers, SQL parameter values, file contents, passwords and applicant data across framework and application logs. Keep expected validation errors actionable. [ASP.NET Core API error handling](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api)
- Proposed upload limits: PDF only, 5 MiB per file and up to five per submission. Bound the total multipart request accordingly. Check size, extension, declared content type and PDF signature on the server. Use generated storage identifiers, safe download names, attachment disposition, and an authorization check on every download. Apply the same checks to corrected documents.
- Disable duplicate action buttons during requests. Preserve entered fields when an operation fails. Enforce all permissions and transition gates on the server, including direct file access. Serve API failures as JSON even when Angular uses a fallback route for browser navigation.

### 7. Reporting

One HR summary shows counts by stage and outcome, overdue work, outstanding clarifications and finalized cases awaiting notification. Use the same filters as the queue. Capture receipt, first completeness decision, eligibility start/finish, screening completion, shortlist, scheduling attempts, confirmation, panel feedback, recommendation, approval, outcome sent and closure.

Show proposed turnaround targets as working-time indicators: completeness within 2 working days of receipt, eligibility within 3 of entry, screening within 5 after the opportunity deadline, CT1 scheduling within 3 of shortlisting, and approval within 3 of recommendation. Count first-pass incomplete cases over first checks, first-attempt agreements over resolved first attempts, and communicated final outcomes over finalized cases. Display numerator and denominator, with a dash for no eligible observations. Historical efficiency, cost and queue simulations belong in the coursework report. Never present fictional demonstration timestamps as evidence of achieved recruitment improvements.

### 8. Eight-hour build order

The estimate assumes the five project members can work in parallel. The installed .NET SDK, Node, pnpm and LocalDB instance were identified during planning. Restoration, trusted local HTTPS, a real database login and a clean migration must be verified at kickoff.

| Elapsed | Work and exit condition |
|---|---|
| 0:00–0:45 | Establish the solution, SQL schema owner, route contract, stages and shared UI layout. Configure Identity, antiforgery, developer-terminal logging and safe global errors. Pass one authenticated Angular → API → SQL read. |
| 0:45–2:30 | Implement slices in parallel. Urooj owns intake, attachments and completeness; Maheen owns eligibility, policy, access and persistence conventions; Mubarrah owns opportunity criteria, screening, shortlist and recommendation; Sarah owns CT1 slots, availability and timers; Sara owns panel feedback, approval, offer, messages and closure. Integrate into the common case page as each action lands. |
| 2:30–4:00 | Complete CT2 using a newly submitted application. Verify approval, applicant-visible offer and closure through different signed-in roles. Keep CT1 work proceeding independently. |
| 4:00–5:30 | Complete CT1 with a failed first scheduling attempt and panel feedback. Connect clarification, policy review, overdue follow-ups and the HR summary. |
| 5:30–6:30 | Freeze features. Exercise both routes and the negative cases below against SQL Server. Fix workflow, authorization and error-contract failures first. |
| 6:30–8:00 | Publish Angular static assets with the ASP.NET Core host, verify on a fresh database, rerun acceptance checks, rehearse and document exact launch steps. Preserve the integration buffer. |

### 9. Release evidence for the next prompt

| Check | Required evidence |
|---|---|
| Core routes | Through the browser, complete one new CT1 case and one CT2 case. Demonstrate a declined recommendation. Confirm HR cannot offer before authority approval or close before outcome delivery. |
| Exceptions | Exercise denied processing, missing/incorrect evidence with successful correction, clarification disallowed, ineligibility and non-shortlisting. Follow a pending case through T_review and an overdue CT1 case through independent T_monitor follow-up. |
| Confidentiality | Two applicants cannot read each other's records, files or inbox. An applicant response contains no internal notes. Wrong-role/unassigned staff actions fail at the API. A state change missing its antiforgery token fails. |
| Consistency | Duplicate submit, duplicate outcome, stale decision and competing slot booking produce one effective record/action. Simulated failed saves leave no partial decision, history entry or notification. Restart and verify persistence. |
| Failure handling | A controlled test-only exception yields a generic browser response in both developer and demo modes. Match its trace ID on the terminal. Inspect tracked files, built frontend and log output for credential or personal-data exposure. Use no public fault-trigger endpoint. |
| Handover | Provide runnable source, migrations, fictional seed/setup command, locked dependencies, ERD or schema map, one-page run guide, and a pass/fail checklist recording the tests actually run. Compare HR counts with a known fixture in SSMS. Highlight any unfinished gate in the final implementation report. |

Build only starts on the next user instruction. Completion is determined by the running workflows and recorded acceptance results.
