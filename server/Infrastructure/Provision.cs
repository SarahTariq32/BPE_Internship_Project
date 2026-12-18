using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Portal.Domain;

namespace Portal.Infrastructure;

public static class Provision
{
    public static async Task SeedDemo(IServiceProvider services, string password)
    {
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        foreach (var role in Roles.All.Skip(1))
        {
            var email = $"{role.ToLowerInvariant()}@internship.example";
            if (await users.FindByEmailAsync(email) is not null) continue;
            await Create(users, email, role, password);
        }
        const string reviewer = "panelreviewer@internship.example";
        if (await users.FindByEmailAsync(reviewer) is null)
            await Create(users, reviewer, Roles.Panel, password);
        Console.WriteLine("Demo staff provisioned. Existing staff credentials were preserved.");
    }

    public static async Task SeedDemoOpenings(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var db = scope.ServiceProvider.GetRequiredService<PortalDb>();
        var manager = await DemoUser(Roles.Manager);
        var approver = await DemoUser(Roles.Authority);
        var panel = await DemoUser(Roles.Panel);
        var reviewer = await users.FindByEmailAsync("panelreviewer@internship.example")
            ?? throw new InvalidOperationException("Run --seed-demo before seeding openings.");
        var now = DateTimeOffset.UtcNow;

        await AddOpening("Business Process Analyst Intern", true);
        await AddOpening("Operations Documentation Intern", false);
        await db.SaveChangesAsync();
        Console.WriteLine("Classroom demo openings are ready.");

        async Task<IdentityUser> DemoUser(string role) =>
            await users.FindByEmailAsync($"{role.ToLowerInvariant()}@internship.example")
            ?? throw new InvalidOperationException("Run --seed-demo before seeding openings.");

        async Task AddOpening(string title, bool assessment)
        {
            if (await db.Openings.AnyAsync(x => x.Title == title && x.ManagerId == manager.Id)) return;
            db.Openings.Add(new Opening
            {
                ManagerId = manager.Id,
                AuthorityId = approver.Id,
                PanelId = assessment ? panel.Id : null,
                SecondaryPanelId = assessment ? reviewer.Id : null,
                Title = title,
                Description = assessment ? "Map a process and explain an improvement during a short assessment."
                    : "Review and document an operational workflow. The team evaluates the application and CV.",
                Degree = "Computer Science",
                MinimumSemester = 4,
                Skills = "Process analysis and clear writing",
                Documents = "CV",
                ScreeningCriteria = "Relevant coursework\nClarity of evidence",
                AssessmentCriteria = assessment ? "Explain a workflow\nIdentify an improvement" : "",
                RequiresAssessment = assessment,
                AllowClarification = true,
                Deadline = now.AddDays(30),
                PublishedAt = now
            });
        }
    }

    public static async Task Run(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        Console.WriteLine($"Staff role ({string.Join(", ", Roles.All.Skip(1))}):");
        var role = Console.ReadLine()?.Trim();
        if (role is null || !Roles.All.Skip(1).Contains(role)) throw new InvalidOperationException("Choose a staff role.");
        Console.WriteLine("Email address:");
        var email = Console.ReadLine()?.Trim();
        if (email is null || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            throw new InvalidOperationException("Enter a valid email.");
        Console.WriteLine("Password (input hidden):");
        var password = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && password.Length > 0) password.Length--;
            else if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
        }
        try { await Create(users, email, role, password.ToString()); }
        finally { password.Clear(); }
        Console.WriteLine("Staff account provisioned.");
    }

    private static async Task Create(UserManager<IdentityUser> users, string email, string role, string password)
    {
        var user = new IdentityUser { UserName = email, Email = email };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(x => x.Code)));
        var assigned = await users.AddToRoleAsync(user, role);
        if (!assigned.Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException("Staff role could not be assigned. Apply migrations first.");
        }
    }
}
