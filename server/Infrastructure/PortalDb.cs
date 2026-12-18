using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Portal.Domain;

namespace Portal.Infrastructure;

public sealed class PortalDb(DbContextOptions<PortalDb> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Opening> Openings => Set<Opening>();
    public DbSet<ApplicationCase> Cases => Set<ApplicationCase>();
    public DbSet<CaseEvent> Events => Set<CaseEvent>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<Slot> Slots => Set<Slot>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<ApplicationCase>().HasIndex(x => new { x.ApplicantId, x.SubmissionId }).IsUnique();
        model.Entity<ApplicationCase>().HasIndex(x => new { x.OpeningId, x.Stage, x.StageAt });
        model.Entity<ApplicationCase>().HasIndex(x => new { x.Stage, x.DueAt });
        model.Entity<CaseEvent>().HasIndex(x => new { x.CaseId, x.At });
        model.Entity<CaseEvent>().HasIndex(x => new { x.CaseId, x.ActorId })
            .IsUnique().HasFilter("[Action] = 'panel-rating'");
        model.Entity<Message>().HasIndex(x => new { x.RecipientId, x.SentAt });
        model.Entity<Message>().HasIndex(x => new { x.CaseId, x.RecipientId, x.ReminderKey })
            .IsUnique().HasFilter("[ReminderKey] IS NOT NULL");
        model.Entity<Message>().HasIndex(x => x.CaseId).IsUnique().HasFilter("[Kind] = 'final'");
        model.Entity<Slot>().HasIndex(x => new { x.PanelId, x.Start }).IsUnique().HasFilter("[Confirmed] = 1");
        model.Entity<Slot>().HasIndex(x => x.CaseId).IsUnique().HasFilter("[Confirmed] = 1");
        model.Entity<CaseEvent>().HasOne<ApplicationCase>().WithMany().HasForeignKey(x => x.CaseId);
        model.Entity<Document>().HasOne<ApplicationCase>().WithMany().HasForeignKey(x => x.CaseId);
        model.Entity<Message>().HasOne<ApplicationCase>().WithMany().HasForeignKey(x => x.CaseId);
        model.Entity<Slot>().HasOne<ApplicationCase>().WithMany().HasForeignKey(x => x.CaseId);
    }
}

