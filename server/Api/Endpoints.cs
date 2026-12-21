using FluentValidation;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Portal.Application;
using Portal.Domain;
using Portal.Infrastructure;

namespace Portal.Api;

public static class Endpoints
{
    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api");
        var auth = api.MapGroup("/auth");
        auth.MapGet("/csrf", (HttpContext ctx, IAntiforgery service) =>
        {
            var token = service.GetAndStoreTokens(ctx).RequestToken!;
            ctx.Response.Cookies.Append("XSRF-TOKEN", token, new CookieOptions
            { Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
            return Results.NoContent();
        });
        auth.MapPost("/register", async (Credentials credentials, IValidator<Credentials> validator,
            UserManager<IdentityUser> users, PortalDb db, CancellationToken ct) =>
        {
            credentials = credentials with { Email = credentials.Email?.Trim() ?? "" };
            var validation = await validator.ValidateAsync(credentials, ct);
            if (!validation.IsValid) return Results.ValidationProblem(validation.ToDictionary());
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var user = new IdentityUser { UserName = credentials.Email.Trim(), Email = credentials.Email.Trim() };
            var created = await users.CreateAsync(user, credentials.Password);
            if (!created.Succeeded)
            {
                var errors = created.Errors.Select(error => error.Code switch
                    {
                        nameof(IdentityErrorDescriber.PasswordTooShort) =>
                            $"Use at least {users.Options.Password.RequiredLength} characters.",
                        nameof(IdentityErrorDescriber.PasswordRequiresUpper) => "Add an uppercase letter.",
                        nameof(IdentityErrorDescriber.PasswordRequiresLower) => "Add a lowercase letter.",
                        nameof(IdentityErrorDescriber.PasswordRequiresDigit) => "Add a number.",
                        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => "Add a symbol such as !.",
                        _ => null
                    }).OfType<string>().ToArray();
                return errors.Length > 0
                    ? Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = errors })
                    : Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["account"] = ["Could not create this account. If you already registered with this email, use Sign in."]
                    });
            }
            var assigned = await users.AddToRoleAsync(user, Roles.Applicant);
            if (!assigned.Succeeded) throw new InvalidOperationException("Applicant role is unavailable.");
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequireRateLimiting("accounts");
        auth.MapPost("/login", async (Credentials credentials, SignInManager<IdentityUser> signIn,
            IValidator<Credentials> validator, CancellationToken ct) =>
        {
            credentials = credentials with { Email = credentials.Email?.Trim() ?? "" };
            var validation = await validator.ValidateAsync(credentials, ct);
            if (!validation.IsValid) return Results.ValidationProblem(validation.ToDictionary());
            var result = await signIn.PasswordSignInAsync(credentials.Email.Trim(), credentials.Password, false, true);
            return result.Succeeded ? Results.NoContent() : Results.Problem(statusCode: 401,
                title: "Sign-in failed. Check your details or try again later.");
        }).RequireRateLimiting("accounts");
        auth.MapPost("/logout", async (SignInManager<IdentityUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();
        auth.MapGet("/me", (HttpContext ctx) => Actor.From(ctx.User)).RequireAuthorization();

        api.MapGet("/opportunities", async (PortalDb db, CancellationToken ct) =>
            (await db.Openings.Where(x => x.PublishedAt != null).OrderByDescending(x => x.PublishedAt)
                .Take(100).ToListAsync(ct)).Select(PublicOpening));
        api.MapGet("/opportunities/{id:int}", async (int id, PortalDb db, CancellationToken ct) =>
            PublicOpening(await db.Openings.SingleOrDefaultAsync(x => x.Id == id && x.PublishedAt != null, ct)
                ?? throw WorkflowError.Missing()));
        api.MapGet("/opportunities/staff", async (HttpContext ctx, PortalDb db, CancellationToken ct) =>
        {
            var actor = Actor.From(ctx.User);
            return await db.Openings.Where(x => actor.Role == Roles.HR || x.ManagerId == actor.Id)
                .OrderByDescending(x => x.Id).Select(x => new
                { x.Id, x.Title, x.RequiresAssessment, x.Deadline, x.PublishedAt }).Take(100).ToListAsync(ct);
        }).RequireAuthorization(p => p.RequireRole(Roles.HR, Roles.Manager));
        api.MapGet("/opportunities/assignments", async (UserManager<IdentityUser> users) => new
        {
            authorities = (await users.GetUsersInRoleAsync(Roles.Authority)).Select(x => new { x.Id, x.Email }),
            panel = (await users.GetUsersInRoleAsync(Roles.Panel)).OrderBy(x => x.Email).Select(x => new { x.Id, x.Email })
        }).RequireAuthorization(p => p.RequireRole(Roles.Manager));
        api.MapPost("/opportunities", async (OpeningInput input, IValidator<OpeningInput> validator,
            HttpContext ctx, PortalDb db, UserManager<IdentityUser> users, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(input, ct);
            if (!validation.IsValid) return Results.ValidationProblem(validation.ToDictionary());
            await VerifyAssignment(users, input.AuthorityId, Roles.Authority);
            if (input.RequiresAssessment) await VerifyAssignment(users, input.PanelId!, Roles.Panel);
            var secondary = input.RequiresAssessment && !string.IsNullOrWhiteSpace(input.SecondaryPanelId)
                ? input.SecondaryPanelId : null;
            if (secondary != null) await VerifyAssignment(users, secondary, Roles.Panel);
            var opening = new Opening
            {
                ManagerId = Actor.From(ctx.User).Id, AuthorityId = input.AuthorityId,
                PanelId = input.RequiresAssessment ? input.PanelId : null, SecondaryPanelId = secondary,
                Title = input.Title.Trim(),
                Description = input.Description.Trim(), Degree = input.Degree.Trim(),
                MinimumSemester = input.MinimumSemester, Skills = input.Skills ?? "",
                Documents = string.Join(", ", OpeningValidator.Parts(input.Documents)),
                ScreeningCriteria = input.ScreeningCriteria.Trim(), AssessmentCriteria = input.AssessmentCriteria ?? "",
                RequiresAssessment = input.RequiresAssessment, AllowLate = input.AllowLate,
                AllowClarification = input.AllowClarification, Deadline = input.Deadline.ToUniversalTime()
            };
            db.Openings.Add(opening);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/opportunities/{opening.Id}", new { opening.Id });
        }).RequireAuthorization(p => p.RequireRole(Roles.Manager));
        api.MapPost("/opportunities/{id:int}/publish", async (int id, PortalDb db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var count = await db.Openings.Where(x => x.Id == id && x.PublishedAt == null && x.Deadline > now)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.PublishedAt, now), ct);
            if (count == 0) throw WorkflowError.Conflict("This opening is already published, unavailable or has expired.");
            return Results.NoContent();
        }).RequireAuthorization(p => p.RequireRole(Roles.HR));

        api.MapGet("/reports", Reports.Run).RequireAuthorization(p => p.RequireRole(Roles.HR));

        var cases = api.MapGroup("/applications").RequireAuthorization();
        cases.MapPost("/", Submit).RequireAuthorization(p => p.RequireRole(Roles.Applicant));
        cases.MapGet("/", List);
        cases.MapGet("/{id:int}", Detail);
        cases.MapPost("/{id:int}/actions/{action}", async (int id, string action, Command input,
            HttpContext ctx, Workflow workflow, CancellationToken ct) =>
        {
            await workflow.Execute(Actor.From(ctx.User), id, action, input, ct);
            return Results.NoContent();
        });
        cases.MapPost("/{id:int}/correction", Correct).RequireAuthorization(p => p.RequireRole(Roles.Applicant));
        cases.MapGet("/{id:int}/documents/{documentId:int}", async (int id, int documentId,
            HttpContext ctx, Workflow workflow, PortalDb db, CancellationToken ct) =>
        {
            await workflow.GetCase(Actor.From(ctx.User), id, ct);
            var document = await db.Documents.SingleOrDefaultAsync(x => x.Id == documentId && x.CaseId == id, ct)
                ?? throw WorkflowError.Missing();
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.File(document.Content, "application/pdf", $"application-{id}-document-{documentId}.pdf");
        });
        api.MapGet("/inbox", async (HttpContext ctx, PortalDb db, CancellationToken ct) =>
        {
            var actor = Actor.From(ctx.User);
            return await db.Messages.AsNoTracking().Where(x => x.RecipientId == actor.Id)
                .OrderByDescending(x => x.SentAt).Select(x => new
                { x.Id, x.CaseId, x.Kind, x.Text, x.SentAt, x.ReadAt }).Take(100).ToListAsync(ct);
        }).RequireAuthorization();
        api.MapPost("/inbox/{id:int}/read", async (int id, HttpContext ctx, PortalDb db, CancellationToken ct) =>
        {
            var actor = Actor.From(ctx.User);
            var message = await db.Messages.SingleOrDefaultAsync(x => x.Id == id && x.RecipientId == actor.Id, ct)
                ?? throw WorkflowError.Missing();
            message.ReadAt ??= DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    private static object PublicOpening(Opening x) => new
    {
        x.Id, x.Title, x.Description, x.Degree, x.MinimumSemester, x.Skills, x.Documents,
        x.ScreeningCriteria, x.AssessmentCriteria, x.RequiresAssessment, x.AllowLate, x.AllowClarification,
        x.Deadline, x.PublishedAt
    };

    private static async Task VerifyAssignment(UserManager<IdentityUser> users, string id, string role)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null || !await users.IsInRoleAsync(user, role))
            throw WorkflowError.Invalid("Select an eligible member of staff.");
    }

    private static async Task<IResult> Submit(HttpContext ctx, PortalDb db, CancellationToken ct)
    {
        if (!ctx.Request.HasFormContentType) throw WorkflowError.Invalid("Submit the application form.");
        var form = await ctx.Request.ReadFormAsync(ct);
        var actor = Actor.From(ctx.User);
        if (!int.TryParse(form["openingId"], out var openingId) ||
            !Guid.TryParse(form["submissionId"], out var submissionId) || submissionId == Guid.Empty)
            throw WorkflowError.Invalid("Select an opening and submit the form again.");
        var existing = await db.Cases.Where(x => x.ApplicantId == actor.Id && x.SubmissionId == submissionId)
            .Select(x => (int?)x.Id).SingleOrDefaultAsync(ct);
        if (existing.HasValue) return Results.Ok(new { id = existing.Value });
        var opening = await db.Openings.SingleOrDefaultAsync(x => x.Id == openingId && x.PublishedAt != null, ct)
            ?? throw WorkflowError.Missing();
        var now = DateTimeOffset.UtcNow;
        var item = new ApplicationCase
        {
            OpeningId = openingId, ApplicantId = actor.Id, SubmissionId = submissionId,
            ReceivedAt = now, StageAt = now, Stage = Stage.Permission, Late = now > opening.Deadline
        };
        ReadApplicant(form, item);
        var documents = await ReadDocuments(form, opening, now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Cases.Add(item);
        await db.SaveChangesAsync(ct);
        foreach (var document in documents) document.CaseId = item.Id;
        db.Documents.AddRange(documents);
        db.Events.Add(new CaseEvent { CaseId = item.Id, ActorId = actor.Id, Action = "submit",
            FromStage = Stage.Permission, ToStage = Stage.Permission, At = now, PublicText = "Application received." });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Created($"/api/applications/{item.Id}", new { item.Id });
    }

    private static async Task<IResult> Correct(int id, HttpContext ctx, PortalDb db, Workflow workflow, CancellationToken ct)
    {
        if (!ctx.Request.HasFormContentType) throw WorkflowError.Invalid("Submit the correction form.");
        var form = await ctx.Request.ReadFormAsync(ct);
        var actor = Actor.From(ctx.User);
        var item = await workflow.GetCase(actor, id, ct);
        Workflow.Check(item, actor, "correction", form["version"].ToString());
        var now = DateTimeOffset.UtcNow;
        if (item.DueAt <= now)
            throw WorkflowError.Conflict("The clarification deadline passed. HR will review your application under policy.");
        ReadApplicant(form, item);
        var docs = await ReadDocuments(form, item.Opening, now, ct);
        foreach (var doc in docs) doc.CaseId = id;
        db.Documents.AddRange(docs);
        item.Stage = Stage.Completeness;
        workflow.AddEvent(item, actor, "correction", Stage.Correction, now, null, "Updated application received.");
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static void ReadApplicant(IFormCollection form, ApplicationCase item)
    {
        item.Name = Required("name", 120);
        item.Phone = Required("phone", 40);
        item.Degree = Required("degree", 120);
        item.Skills = form["skills"].ToString().Trim();
        if (item.Skills.Length > 2000 || !int.TryParse(form["semester"], out var semester) || semester is < 1 or > 16)
            throw WorkflowError.Invalid("Enter a valid semester and keep skills under 2000 characters.");
        item.Semester = semester;

        string Required(string key, int max)
        {
            var value = form[key].ToString().Trim();
            return value.Length > 0 && value.Length <= max ? value
                : throw WorkflowError.Invalid($"Enter a valid {key} (at most {max} characters).");
        }
    }

    private static async Task<List<Document>> ReadDocuments(IFormCollection form, Opening opening,
        DateTimeOffset now, CancellationToken ct)
    {
        var docs = new List<Document>();
        var types = OpeningValidator.Parts(opening.Documents);
        if (form.Files.Count > 5) throw WorkflowError.Invalid("Upload at most five PDFs.");
        foreach (var file in form.Files)
        {
            if (!types.Contains(file.Name) || docs.Any(x => x.Kind == file.Name) ||
                file.Length is < 5 or > 5 * 1024 * 1024 ||
                !file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) ||
                !file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                throw WorkflowError.Invalid("Upload one PDF of up to 5 MiB per listed document.");
            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            if (!bytes.AsSpan().StartsWith("%PDF-"u8)) throw WorkflowError.Invalid("The uploaded file is not a PDF.");
            docs.Add(new Document { Kind = file.Name, Content = bytes, UploadedAt = now });
        }
        return docs;
    }

    private static async Task<IResult> List(HttpContext ctx, PortalDb db, CancellationToken ct,
        int page = 1, int pageSize = 20, int? openingId = null, Stage? stage = null, bool overdue = false)
    {
        var actor = Actor.From(ctx.User);
        var now = DateTimeOffset.UtcNow;
        page = Math.Clamp(page, 1, 1000000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = actor.Scope(db.Cases.AsNoTracking());
        if (openingId.HasValue) query = query.Where(x => x.OpeningId == openingId);
        if (stage.HasValue) query = query.Where(x => x.Stage == stage);
        if (overdue) query = query.Where(x => x.DueAt <= now);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.StageAt).ThenBy(x => x.Id).Skip((page - 1) * pageSize)
            .Take(pageSize).Select(x => new { x.Id, x.Opening.Title, x.Stage, x.StageAt, x.ReceivedAt,
                dueAt = actor.Role == Roles.Applicant ? null : x.DueAt, outcome = actor.Role != Roles.Applicant || x.Stage == Stage.Close || x.Stage == Stage.Closed ? x.Outcome : null, x.Opening.RequiresAssessment }).ToListAsync(ct);
        var summary = actor.Role == Roles.HR ? await query.GroupBy(x => x.Stage)
            .Select(g => new { stage = g.Key, count = g.Count() }).ToListAsync(ct) : null;
        var outcomes = actor.Role == Roles.HR ? await query.Where(x => x.Outcome != null).GroupBy(x => x.Outcome)
            .Select(g => new { outcome = g.Key, count = g.Count() }).ToListAsync(ct) : null;
        return Results.Ok(new { items, total, page, pageSize, summary, outcomes,
            overdueCount = actor.Role == Roles.HR ? await query.CountAsync(x => x.DueAt <= now, ct) : 0 });
    }

    private static async Task<IResult> Detail(int id, HttpContext ctx, PortalDb db, Workflow workflow, CancellationToken ct)
    {
        var actor = Actor.From(ctx.User);
        var item = await workflow.GetCase(actor, id, ct);
        var applicant = actor.Role == Roles.Applicant;
        var isPanel = actor.Role == Roles.Panel;
        var ratingAuthors = isPanel && item.Opening.SecondaryPanelId != null && item.Stage == Stage.Assessment
            ? await db.Events.Where(x => x.CaseId == id && x.Action == "panel-rating").Select(x => x.ActorId).ToListAsync(ct)
            : [];
        var canReviewRatings = isPanel && item.Opening.PanelId == actor.Id && ratingAuthors.Count == 2;
        var events = await db.Events.Where(x => x.CaseId == id && (!applicant || x.PublicText != null) &&
            (x.Action != "panel-rating" || (isPanel && (x.ActorId == actor.Id || canReviewRatings))))
            .OrderBy(x => x.Id).Select(x => new
            {
                action = applicant ? null : x.Action, notes = applicant ? null : x.Notes, x.PublicText, x.At,
                toStage = applicant ? null : (Stage?)x.ToStage,
                reviewer = x.Action == "panel-rating" ? (x.ActorId == item.Opening.PanelId ? "Panel lead" : "Second reviewer") : null
            }).ToListAsync(ct);
        var documents = await db.Documents.Where(x => x.CaseId == id).OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.Kind, x.UploadedAt }).ToListAsync(ct);
        var slots = await db.Slots.Where(x => x.CaseId == id).OrderBy(x => x.Start)
            .Select(x => new { x.Id, x.Start, x.Place, x.ApplicantAvailable, x.PanelAvailable, x.Confirmed }).ToListAsync(ct);
        return Results.Ok(new
        {
            item.Id, opening = PublicOpening(item.Opening), item.Name, item.Phone, item.Degree, item.Semester,
            item.Skills, item.Late, item.Stage, item.StageAt, item.ReceivedAt, item.ClosedAt,
            outcome = applicant && item.Stage is not (Stage.Close or Stage.Closed) ? null : item.Outcome,
            offer = applicant && item.Stage is not (Stage.Close or Stage.Closed) ? null : item.Offer,
            dueAt = applicant && item.Stage != Stage.Correction ? null : item.DueAt,
            item.Version, events, documents, slots,
            degreeMatches = item.DegreeRulePassed ?? EligibilityRules.DegreeMatches(item),
            semesterMatches = item.SemesterRulePassed ?? EligibilityRules.SemesterMatches(item),
            eligibilityCheckedAt = applicant ? null : item.EligibilityCheckedAt,
            panelRatingsPending = isPanel && item.Opening.SecondaryPanelId != null &&
                item.Stage == Stage.Assessment ? 2 - ratingAuthors.Count : 0,
            actions = Workflow.Actions(item, actor).Where(action =>
                (action != "panel-rating" || !ratingAuthors.Contains(actor.Id)) &&
                (action != "panel-feedback" || item.Opening.SecondaryPanelId == null || canReviewRatings) &&
                (action != "delay-followup" || item.DueAt <= DateTimeOffset.UtcNow) &&
                (action is not ("correction" or "extend-clarification") ||
                    item.DueAt is null || item.DueAt > DateTimeOffset.UtcNow))
        });
    }
}

