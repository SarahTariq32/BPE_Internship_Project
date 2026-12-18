# Internship Portal

Angular 21, ASP.NET Core 11, EF Core and Microsoft SQL Server. The application implements the Internship Application and Approval Workflow from the submitted BPE deliverables. The [final specification](Final%20One-Day%20Implementation%20Specification.md) is the project baseline. See [Deliverable 3 automation](TO-BE.md) for reminders, clarification deadlines, and eligibility checks. See [deployment and release setup](DEPLOYMENT.md) to run the packaged application.

## Run with Docker

To share the full portal through GitHub, use the [Docker classroom setup](DOCKER.md). Each clone starts its own portal and SQL Server instance with fresh credentials and demo openings.

## Run locally on Windows

Install the .NET 11 SDK, Node.js 24, pnpm 11 and SQL Server LocalDB. SSMS is useful for inspecting the data. Run these commands in PowerShell from this folder.

```powershell
sqllocaldb start MSSQLLocalDB
dotnet dev-certs https --trust
pnpm -C client install --frozen-lockfile
pnpm -C client build
dotnet restore server --locked-mode
dotnet run --project server --no-launch-profile -- --migrate
```

Provision each of the four staff roles by running the command below four times. The terminal prompts for a role, email and hidden password. Use `HiringManager`, `HR`, `EvaluationPanel` and `ApprovingAuthority`. Applicants register in the browser.

```powershell
dotnet run --project server --no-launch-profile -- --provision
dotnet run --project server --no-launch-profile -- --urls https://localhost:7443
```

Open [the local portal](https://localhost:7443). The API serves the Angular build on the same HTTPS origin. Rebuild Angular after editing the frontend. For local OpenAPI, set `ASPNETCORE_ENVIRONMENT` to `Development` before launching and visit `/openapi/v1.json`.

The default database is `BpeInternships` on `(localdb)\MSSQLLocalDB`. Connect through SSMS with Windows Authentication as the same Windows user. For another SQL Server instance, set `ConnectionStrings__Portal` in the host environment. The local passwordless connection uses the installed SQL Server LocalDB engine.

Use an optional `--seed-demo` setup run for the four fictional staff accounts at `@internship.example`. Supply `Demo__Password` through a private process environment, or set `Demo:Password` in .NET User Secrets with the Development environment enabled. Missing seed credentials stop that command. The portal itself requires no shared password, mail key or signing secret. Keep all passwords private.

## Demonstrate the workflow

1. Sign in as the Hiring Manager and define two draft openings. Assign the Approving Authority to both and the Evaluation Panel representative to the one requiring assessment. Set a future deadline and a required PDF such as CV.
2. Publish both drafts as HR. Register an applicant, submit both applications and retain their reference numbers.
3. As HR, record processing permission, completeness, eligibility and screening. To demonstrate clarification, submit one case without its CV, send a specific request, then correct the same case from the applicant account.
4. As Hiring Manager, shortlist both. Complete the recommendation immediately for the no-assessment case (CT2). For CT1, have HR propose a date, applicant and panel respond, HR confirm, and the panel submit assessment feedback before the manager recommendation.
5. Sign in as the Approving Authority and record the decision. HR prepares a printable offer after approval and posts the final outcome. Read the outcome as the applicant. Close as HR.
6. For policy review, route a denied, incomplete, ineligible or non-shortlisted case to policy determination. Set a pending review date and look for it in the due queue. For a delayed interview, refresh HR's queue when the saved follow-up date passes and finish the follow-up while leaving the case in scheduling.

## Database map and responsibilities

| Data | Where to inspect it |
|---|---|
| Accounts and roles | ASP.NET Core Identity tables |
| Published rules and assignments | Openings |
| Owner, case type, stage, outcome, tracked version and deadlines | Cases, joined to Openings |
| Protected PDF versions | Documents |
| Reviews, decisions, timer follow-up and transition history | Events |
| Assessment attempts, responses and bookings | Slots |
| Applicant notices and read receipts | Messages |

Cases belong to openings and applicant accounts. Each document, event, slot and message belongs to one case. SQL unique indexes protect submission IDs, final messages and confirmed slots. Business rules live in `server/Application`, HTTP contracts in `server/Api`, and migrations and account provisioning in `server/Infrastructure`.

Use the HR queue and recruitment-measure panel to review workload and turnaround. Measures use stored workflow events and the Pakistan working calendar from the plan. The simulation baselines in Deliverable 3 remain academic reference values. The portal uses in-app messages, fixed half-hour panel slots and printable HTML offers. Set the optional Workflow__SchedulingFollowUpWorkingDays and Workflow__PolicyReviewWorkingDays environment variables to override the one- and two-working-day defaults.

## Verification

Build both projects before running the verification script. It uses a new local SQL Server database per run, generates a temporary password in process memory and starts local HTTPS hosts on port 7445. It retains the isolated test database and writes diagnostics under the ignored `server/obj` folder. Runtime application logging is console-only.

```powershell
pwsh -NoProfile -File tests/run-smoke.ps1
```

To exercise both routes through the Angular browser controls using installed Microsoft Edge:

```powershell
pnpm -C tests install --frozen-lockfile
pwsh -NoProfile -File tests/run-smoke.ps1 -Browser
```

Browser verification uses an isolated localhost certificate exception. Use a trusted local certificate for everyday operation. [Verification checklist](tests/RESULTS.md)




