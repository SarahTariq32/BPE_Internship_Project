# Verification results

Verified with the Angular production build, ASP.NET Core 11, Microsoft Edge and the SQL Server LocalDB engine. The release publish contains the Angular entry point and static assets.

| Area | Result |
|---|---|
| CT2 browser journey | Passed. A new application went through permission, completeness, eligibility, structured screening, shortlist, manager recommendation, authority approval, offer, inbox and closure without assessment steps. |
| CT1 browser journey | Passed. A new application went through the same checks, then through candidate and panel availability, schedule confirmation, and criterion-level panel feedback before recommendation, approval and closure. |
| Opening publication and frontend | Passed in Edge. A manager draft stayed out of public openings until HR published it. Cards and their actions aligned at desktop width. The theme switch persisted across reload and the openings page fit a 390 px viewport. At this width, View details opened the intended reference and Download PDF returned the protected document. |`n| Queue filters | Passed in Edge. Stage, opening, due-only and Clear filters apply immediately. A SQL-backed check confirmed that an overdue completeness case matched all three filters and disappeared after leaving Completeness. |`n| Deliverable 3 automation | Passed over HTTPS and SQL Server. Verified stored degree and semester checks, HR overrides, clarification notices, deduplication, deadline extension, policy routing after expiry, the late-upload block, panel and approver reminders, overdue outcome reminders, and outcome timing metrics. |
| Independent panel assessment | Passed. Each reviewer scored the published criteria from 1 to 5. The second reviewer could not see the first reviewer's scores before submitting and could not submit joint feedback. The lead could submit the joint review only after both ratings, and the case then completed the standard approval and closure route. |
| Correction and policy branches | Passed over HTTPS. The applicant corrected documents on the same case. Processing denial, disallowed clarification, ineligibility and non-shortlisting routed to policy. A due pending case returned for policy review and proceeded to a communicated outcome. |
| Delay and scheduling | Passed over HTTPS. An unavailable slot was replaced, a conflicting booking was refused and a due T_monitor item was resolved with the case still in scheduling. |
| Approval and closure controls | Passed. A declined recommendation had no offer. HR approval, offer before approval, closure before communication, and a repeated final notification were refused. |
| Access, stale requests and CSRF | Passed. A second applicant could not retrieve the case or file. Applicant responses hid staff notes and pre-notification outcomes. Missing antiforgery token and stale decisions were refused. Repeated intake with the same submission ID returned the existing case. |
| Persistent data and reporting | Passed. Restart preserved completed cases. SQL Server inspection of the latest suite found closed cases, matching final messages and confirmed appointment records. The HR metric reconciled with the controlled data set. |
| Unexpected failures | Passed in Development and Production. An intentionally unavailable database produced generic JSON with a trace ID. The corresponding developer-terminal event carried the same trace ID and redacted diagnostic details. |
| Local credentials | Passed. Seed command failed when its required local credential was absent. A credential-pattern scan found no embedded private keys, API keys or password assignments in the application source or Angular bundle. The .NET direct and transitive package audit reported no vulnerable packages. |

The tests used fictional accounts and a fresh SQL Server test database. Live demonstration applications were not used as test fixtures. Browser, HTTPS and SQL checks are reproducible with the commands in the [setup guide](../README.md). Timing and satisfaction targets remain academic targets. The suite verifies recorded events and workflow behavior.
## Share-build acceptance rerun

The same Release build prepared for sharing passed the complete SQL Server and Edge smoke suite. Tests ran in a fresh database. The publication handoff and application paths were checked against Deliverable 2. The rules, timed reminders, configured deadlines, eligibility overrides, two-reviewer assessment and outcome tracking were checked against the Deliverable 3 TO-BE recommendations. The Case/Function Matrix defines the CT1 assessment branch and the direct CT2 path; both were exercised from application submission to closure. The test results verify behavior. The simulated time and cost figures are academic estimates.

## Public deployment verification

The isolated temporary public HTTPS demo returned both fictional openings. Edge signed in successfully as applicant and HR over the public URL. Each account saw an empty queue in the separate share database. The original local database stayed private.
