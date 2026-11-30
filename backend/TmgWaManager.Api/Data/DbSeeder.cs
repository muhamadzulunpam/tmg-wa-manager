using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Configuration;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;

namespace TmgWaManager.Api.Data;

/// <summary>
/// Seed dijalankan hanya saat Database:AutoMigrate = true (default hanya di Development).
/// Password admin TIDAK ditulis di file ini — asalnya dari SeedAdmin config / user-secrets / environment.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(
        TmgWaManagerDbContext db,
        IServiceProvider services,
        IConfiguration configuration,
        ILogger logger)
    {
        await EnsureAdminUserAsync(db, services, configuration, logger);
        await SeedReferenceDataAsync(db, logger);
    }

    private static async Task EnsureAdminUserAsync(
        TmgWaManagerDbContext db,
        IServiceProvider services,
        IConfiguration configuration,
        ILogger logger)
    {
        if (await db.Users.AnyAsync())
        {
            return;
        }

        var options = configuration.GetSection(SeedAdminSettings.SectionName).Get<SeedAdminSettings>()
            ?? new SeedAdminSettings();

        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogWarning(
                "Seed admin dilewati: SeedAdmin:Email dan SeedAdmin:Password belum diisi. " +
                "Jalankan 'dotnet user-secrets set \"SeedAdmin:Email\" \"admin@tmg.local\"' dan " +
                "'dotnet user-secrets set \"SeedAdmin:Password\" \"PasswordAndalan\"'.");
            return;
        }

        if (options.Password.Length < 8)
        {
            logger.LogWarning("Seed admin dilewati: password awal minimal 8 karakter.");
            return;
        }

        var hasher = services.GetRequiredService<IPasswordHasher>();

        db.Users.Add(new User
        {
            Email = options.Email.Trim().ToLowerInvariant(),
            DisplayName = string.IsNullOrWhiteSpace(options.DisplayName) ? "Administrator TMG" : options.DisplayName,
            PasswordHash = hasher.Hash(options.Password),
            Role = UserRole.Admin,
            IsActive = true
        });

        await db.SaveChangesAsync();
        logger.LogInformation("Admin awal {Email} berhasil dibuat.", options.Email);
    }

    private static async Task SeedReferenceDataAsync(TmgWaManagerDbContext db, ILogger logger)
    {
        if (!await db.ContactGroups.AnyAsync())
        {
            db.ContactGroups.AddRange(
                new ContactGroup { Name = "Customers", Description = "Pelanggan aktif TMG" },
                new ContactGroup { Name = "Event Participants", Description = "Peserta kegiatan/event" },
                new ContactGroup { Name = "Business Partners", Description = "Mitra bisnis" },
                new ContactGroup { Name = "Internal Contacts", Description = "Tim internal" });

            await db.SaveChangesAsync();
            logger.LogInformation("4 grup kontak awal dibuat.");
        }

        if (!await db.MessageTemplates.AnyAsync())
        {
            db.MessageTemplates.Add(new MessageTemplate
            {
                TemplateName = "Informasi Kegiatan",
                Description = "Template standar pemberitahuan kegiatan TMG",
                MessageContent =
                    "Halo {{name}},\n\n" +
                    "Kami dari TMG ingin menyampaikan informasi mengenai kegiatan yang akan dilaksanakan.\n\n" +
                    "Terima kasih."
            });

            await db.SaveChangesAsync();
            logger.LogInformation("1 template contoh dibuat.");
        }
    }
}
