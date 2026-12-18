using System.Security.Claims;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Portal.Application;
using Portal.Domain;
using Portal.Infrastructure;

var options = new WebApplicationOptions { Args = args, WebRootPath = "wwwroot" };
var builder = WebApplication.CreateBuilder(options);
var connection = builder.Configuration.GetConnectionString("Portal") ??
    @"Server=(localdb)\MSSQLLocalDB;Database=BpeInternships;Integrated Security=true;Encrypt=true;TrustServerCertificate=true";
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogLevel.None);
builder.Services.AddDbContext<PortalDb>(o => o.UseSqlServer(connection));
builder.Services.AddIdentity<IdentityUser, IdentityRole>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
}).AddEntityFrameworkStores<PortalDb>();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "__Host-BpeSession";
    o.Cookie.Path = "/";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-XSRF-TOKEN";
    o.Cookie.Name = "__Host-BpeAntiforgery";
    o.Cookie.Path = "/";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("accounts", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new()
        { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<Workflow>();
builder.Services.AddScoped<WorkflowReminders>();
builder.Services.AddHostedService<WorkflowReminderWorker>();
builder.Services.AddOptions<WorkflowOptions>().BindConfiguration("Workflow")
    .Validate(o => o.SchedulingFollowUpWorkingDays is >= 1 and <= 30 &&
        o.PolicyReviewWorkingDays is >= 1 and <= 30 &&
        o.ClarificationWorkingDays is >= 1 and <= 30 &&
        o.SchedulingReminderWorkingHours is >= 1 and <= 48 &&
        o.ApprovalReminderWorkingHours is >= 1 and <= 24 &&
        o.OutcomeNotificationWorkingDays is >= 1 and <= 30 &&
        o.ReminderPollSeconds is >= 1 and <= 300, "Workflow review or reminder timing is outside the supported range.")
    .ValidateOnStart();
builder.Services.AddScoped<IValidator<Credentials>, CredentialsValidator>();
builder.Services.AddScoped<IValidator<OpeningInput>, OpeningValidator>();
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
    o.MultipartBodyLengthLimit = 26 * 1024 * 1024);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 27 * 1024 * 1024);

var app = builder.Build();
if (args.Contains("--migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<PortalDb>();
    await db.Database.MigrateAsync();
    var openReviews = await db.Cases.Include(x => x.Opening).Where(x => x.DueAt == null &&
        (x.Stage == Stage.Completeness || x.Stage == Stage.Eligibility || x.Stage == Stage.Screening)).ToListAsync();
    foreach (var item in openReviews) item.DueAt = BusinessTime.ReviewDueAt(item);
    var workflowOptions = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<WorkflowOptions>>().Value;
    var now = DateTimeOffset.UtcNow;
    var existingCorrections = await db.Cases.Where(x => x.Stage == Stage.Correction && x.DueAt == null).ToListAsync();
    foreach (var item in existingCorrections)
    {
        item.DueAt = BusinessTime.AddWorkingDays(now, workflowOptions.ClarificationWorkingDays);
        db.Messages.Add(new Message { CaseId = item.Id, RecipientId = item.ApplicantId, Kind = "clarification-deadline",
            Text = $"Please submit your pending correction by {Workflow.DeadlineText(item.DueAt.Value)}.", SentAt = now });
    }
    var awaitingNotice = await db.Cases.Where(x => (x.Stage == Stage.Offer || x.Stage == Stage.Outcome) &&
        x.DueAt == null).ToListAsync();
    foreach (var item in awaitingNotice)
    {
        var decision = await db.Events.Where(x => x.CaseId == item.Id && (x.Action == "approval" || x.Action == "policy") &&
            (x.ToStage == Stage.Offer || x.ToStage == Stage.Outcome)).MaxAsync(x => (DateTimeOffset?)x.At);
        item.DueAt = BusinessTime.AddWorkingDays(decision ?? item.StageAt, workflowOptions.OutcomeNotificationWorkingDays);
    }
    var existingEligibility = await db.Cases.Include(x => x.Opening)
        .Where(x => x.Stage == Stage.Eligibility && x.EligibilityCheckedAt == null).ToListAsync();
    foreach (var item in existingEligibility) EligibilityRules.Record(item, now);
    await db.SaveChangesAsync();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    foreach (var role in Roles.All)
        if (!await roles.RoleExistsAsync(role))
            await roles.CreateAsync(new IdentityRole(role));
    return;
}

if (args.Contains("--seed-demo"))
{
    var password = app.Configuration["Demo:Password"];
    if (string.IsNullOrWhiteSpace(password))
    {
        Console.Error.WriteLine("Missing required setting Demo:Password.");
        Environment.ExitCode = 1;
        return;
    }
    await Provision.SeedDemo(app.Services, password);
    return;
}

if (args.Contains("--seed-demo-openings"))
{
    await Provision.SeedDemoOpenings(app.Services);
    return;
}

if (args.Contains("--provision"))
{
    await Provision.Run(app.Services);
    return;
}

app.UseExceptionHandler(handler => handler.Run(async ctx =>
{
    var failure = ctx.Features.Get<IExceptionHandlerFeature>();
    var ex = failure?.Error;
    var traceId = System.Diagnostics.Activity.Current?.Id ?? ctx.TraceIdentifier;
    var (status, title) = ex switch
    {
        WorkflowError expected => (expected.Status, expected.Message),
        BadHttpRequestException bad => (bad.StatusCode, "Check the request and try again."),
        DbUpdateConcurrencyException => (409, "This application changed. Review the latest details."),
        DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } => (409, "This action was already recorded or the slot has been booked."),
        _ => (500, "We couldn't complete this action.")
    };
    if (status == 500)
    {
        // Exception messages can include SQL or applicant data. Log code locations and types instead.
        app.Logger.LogError("Unhandled request {TraceId} {Endpoint} {ExceptionType} {Cause} {Stack}",
            traceId, failure?.Endpoint?.DisplayName, ex?.GetType().FullName,
            ex?.InnerException?.GetType().FullName, ex?.StackTrace);
    }
    await Results.Problem(statusCode: status, title: title,
        extensions: new Dictionary<string, object?> { ["traceId"] = traceId }).ExecuteAsync(ctx);
}));
app.UseStatusCodePages(async status =>
{
    var ctx = status.HttpContext;
    if (ctx.Request.Path.StartsWithSegments("/api"))
        await Results.Problem(statusCode: ctx.Response.StatusCode,
            extensions: new Dictionary<string, object?> { ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? ctx.TraceIdentifier }).ExecuteAsync(ctx);
});
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseRateLimiter();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") &&
        !(HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method) || HttpMethods.IsOptions(ctx.Request.Method)))
    {
        try { await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx); }
        catch (AntiforgeryValidationException)
        {
            throw WorkflowError.Invalid("Refresh the page and try again. The security token has expired.");
        }
    }
    await next();
});
if (app.Environment.IsDevelopment()) app.MapOpenApi();
Portal.Api.Endpoints.Map(app);
app.Map("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program;






