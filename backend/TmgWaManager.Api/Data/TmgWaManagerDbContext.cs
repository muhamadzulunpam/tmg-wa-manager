using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Entities;

namespace TmgWaManager.Api.Data;

public class TmgWaManagerDbContext : DbContext
{
    public TmgWaManagerDbContext(DbContextOptions<TmgWaManagerDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<ContactGroup> ContactGroups => Set<ContactGroup>();
    public DbSet<ContactGroupMember> ContactGroupMembers => Set<ContactGroupMember>();
    public DbSet<MessageTemplate> MessageTemplates => Set<MessageTemplate>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<CampaignRecipient> CampaignRecipients => Set<CampaignRecipient>();
    public DbSet<SendingActivity> SendingActivities => Set<SendingActivity>();
    public DbSet<ContactConsentHistory> ContactConsentHistories => Set<ContactConsentHistory>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enum disimpan sebagai teks agar query/ad-hoc report di SQL Server tetap terbaca manusia.
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
        configurationBuilder.Properties<Enum>().HaveMaxLength(40);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.Property(x => x.Email).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
        });

        modelBuilder.Entity<Contact>(e =>
        {
            e.ToTable("Contacts");
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.PhoneNumber).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.PhoneNumber).IsUnique();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Company).HasMaxLength(200);
            e.Property(x => x.Category).HasMaxLength(100);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.SourceChannel).HasMaxLength(100);
            e.Property(x => x.OptOutReason).HasMaxLength(1000);
            e.HasIndex(x => new { x.IsOptedOut, x.ConsentStatus });
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<ContactGroup>(e =>
        {
            e.ToTable("ContactGroups");
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Description).HasMaxLength(1000);
        });

        modelBuilder.Entity<ContactGroupMember>(e =>
        {
            e.ToTable("ContactGroupMembers");
            e.HasIndex(x => new { x.ContactGroupId, x.ContactId }).IsUnique();
            e.HasOne(x => x.ContactGroup)
                .WithMany(g => g.Members)
                .HasForeignKey(x => x.ContactGroupId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contact)
                .WithMany(c => c.GroupMemberships)
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MessageTemplate>(e =>
        {
            e.ToTable("MessageTemplates");
            e.Property(x => x.TemplateName).HasMaxLength(150).IsRequired();
            e.HasIndex(x => x.TemplateName).IsUnique();
            e.Property(x => x.MessageContent).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
        });

        modelBuilder.Entity<Campaign>(e =>
        {
            e.ToTable("Campaigns");
            e.Property(x => x.CampaignName).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.CampaignName).IsUnique();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.TemplateContentSnapshot).HasMaxLength(4000);
            e.HasOne(x => x.MessageTemplate)
                .WithMany(t => t.Campaigns)
                .HasForeignKey(x => x.MessageTemplateId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedByUser)
                .WithMany()
                .HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<CampaignRecipient>(e =>
        {
            e.ToTable("CampaignRecipients");
            e.HasIndex(x => new { x.CampaignId, x.ContactId }).IsUnique();
            e.Property(x => x.RecipientNameSnapshot).HasMaxLength(200).IsRequired();
            e.Property(x => x.RecipientPhoneSnapshot).HasMaxLength(20).IsRequired();
            e.Property(x => x.MessageSnapshot).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.HasOne(x => x.Campaign)
                .WithMany(c => c.Recipients)
                .HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contact)
                .WithMany(c => c.CampaignRecipients)
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.ActivityStatus);
        });

        modelBuilder.Entity<SendingActivity>(e =>
        {
            e.ToTable("SendingActivities");
            e.Property(x => x.RecipientNameSnapshot).HasMaxLength(200).IsRequired();
            e.Property(x => x.RecipientPhoneSnapshot).HasMaxLength(20).IsRequired();
            e.Property(x => x.MessageSnapshot).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(2000);
            // Restrict, bukan Cascade: SQL Server menolak dua jalur cascade sekaligus
            // (Campaign -> CampaignRecipients -> SendingActivities dan Campaign -> SendingActivities).
            // Penghapusan anak dilakukan eksplisit di CampaignService.
            e.HasOne(x => x.Campaign)
                .WithMany(c => c.Activities)
                .HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CampaignRecipient)
                .WithMany(r => r.Activities)
                .HasForeignKey(x => x.CampaignRecipientId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Contact)
                .WithMany()
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PerformedByUser)
                .WithMany()
                .HasForeignKey(x => x.PerformedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.CampaignId, x.CreatedAt });
            e.HasIndex(x => x.ActivityStatus);
        });

        modelBuilder.Entity<ContactConsentHistory>(e =>
        {
            e.ToTable("ContactConsentHistories");
            e.Property(x => x.Source).HasMaxLength(100);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.HasOne(x => x.Contact)
                .WithMany(c => c.ConsentHistory)
                .HasForeignKey(x => x.ContactId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ChangedByUser)
                .WithMany()
                .HasForeignKey(x => x.ChangedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.ContactId);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLogs");
            e.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(50);
            e.Property(x => x.Summary).HasMaxLength(2000);
            e.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.CreatedAt);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<EntityBase>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
