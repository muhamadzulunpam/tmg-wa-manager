using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;
using TmgWaManager.Api.Repositories;

namespace TmgWaManager.Api.Services;

public class ContactService : IContactService
{
    private readonly TmgWaManagerDbContext _db;
    private readonly IContactRepository _contacts;
    private readonly IPhoneNormalizationService _phones;
    private readonly IAuditService _audit;
    private readonly ICurrentUserService _currentUser;

    public ContactService(
        TmgWaManagerDbContext db,
        IContactRepository contacts,
        IPhoneNormalizationService phones,
        IAuditService audit,
        ICurrentUserService currentUser)
    {
        _db = db;
        _contacts = contacts;
        _phones = phones;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<PagedResultDto<ContactResponseDto>> GetAsync(
        string? search, int? groupId, string? consentStatus, bool? optedOut, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 20 : pageSize;

        var query = _db.Contacts
            .Include(c => c.GroupMemberships)
            .ThenInclude(m => m.ContactGroup)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var like = $"%{term}%";
            query = query.Where(c => EF.Functions.Like(c.FullName, like) || EF.Functions.Like(c.PhoneNumber, like));
        }

        if (groupId is { } gid)
        {
            query = query.Where(c => c.GroupMemberships.Any(m => m.ContactGroupId == gid));
        }

        if (TryParseEnum<ConsentStatus>(consentStatus, out var cs))
        {
            query = query.Where(c => c.ConsentStatus == cs);
        }

        if (optedOut is { } flag)
        {
            query = query.Where(c => c.IsOptedOut == flag);
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderBy(c => c.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResultDto<ContactResponseDto>
        {
            Items = items.Select(Map).ToList(),
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<ContactResponseDto?> GetByIdAsync(int id)
    {
        var contact = await _contacts.GetWithGroupsAsync(id);
        return contact is null ? null : Map(contact);
    }

    public async Task<ContactResponseDto> CreateAsync(ContactUpsertRequestDto request)
    {
        var phone = ValidatePhone(request.PhoneNumber);
        EnsureUniquePhone(phone, null);

        var consent = ParseConsent(request.ConsentStatus);
        var consentSource = ParseConsentSource(request.ConsentSource, consent);

        var contact = new Contact
        {
            FullName = request.FullName.Trim(),
            PhoneNumber = phone,
            Email = CleanOptional(request.Email),
            Company = CleanOptional(request.Company),
            Category = CleanOptional(request.Category),
            Notes = CleanOptional(request.Notes),
            ConsentStatus = consent,
            ConsentSource = consentSource,
            ConsentAt = consent == ConsentStatus.Granted
                ? request.ConsentAt ?? DateTime.UtcNow
                : request.ConsentAt,
            SourceChannel = "Manual"
        };

        if (request.GroupIds is { Count: > 0 })
        {
            foreach (var gid in await ResolveGroupIdsAsync(request.GroupIds))
            {
                contact.GroupMemberships.Add(new ContactGroupMember { ContactGroupId = gid });
            }
        }

        await _contacts.AddAsync(contact);
        await _contacts.SaveChangesAsync();

        await RecordConsentHistoryAsync(contact, ConsentStatus.Unknown, false, request.ConsentSource, "Kontak dibuat");
        await _audit.LogAsync(AuditAction.Create, "Contact", contact.Id, $"Kontak {contact.FullName} ({contact.PhoneNumber}) dibuat");

        return await GetByIdAsync(contact.Id) ?? Map(contact);
    }

    public async Task<ContactResponseDto?> UpdateAsync(int id, ContactUpsertRequestDto request)
    {
        var contact = await _contacts.GetWithGroupsAsync(id);
        if (contact is null)
        {
            return null;
        }

        var phone = ValidatePhone(request.PhoneNumber);
        EnsureUniquePhone(phone, id);

        var previousConsent = contact.ConsentStatus;
        var previousOptOut = contact.IsOptedOut;
        var consent = ParseConsent(request.ConsentStatus);
        var consentSource = ParseConsentSource(request.ConsentSource, consent);

        contact.FullName = request.FullName.Trim();
        contact.PhoneNumber = phone;
        contact.Email = CleanOptional(request.Email);
        contact.Company = CleanOptional(request.Company);
        contact.Category = CleanOptional(request.Category);
        contact.Notes = CleanOptional(request.Notes);
        contact.ConsentStatus = consent;
        contact.ConsentSource = consentSource;
        contact.ConsentAt = consent == ConsentStatus.Granted
            ? request.ConsentAt ?? contact.ConsentAt ?? DateTime.UtcNow
            : request.ConsentAt;

        if (request.GroupIds is { } groupIds)
        {
            var resolved = await ResolveGroupIdsAsync(groupIds);
            contact.GroupMemberships = resolved
                .Select(gid => new ContactGroupMember { ContactGroupId = gid })
                .ToList();
        }

        _contacts.Update(contact);
        await _contacts.SaveChangesAsync();

        if (previousConsent != consent || previousOptOut != contact.IsOptedOut)
        {
            await RecordConsentHistoryAsync(
                contact,
                previousConsent,
                previousOptOut,
                request.ConsentSource,
                "Consent diubah lewat form kontak");
        }

        await _audit.LogAsync(AuditAction.Update, "Contact", contact.Id, $"Kontak {contact.FullName} diperbarui");

        if (previousOptOut != contact.IsOptedOut)
        {
            await _audit.LogAsync(
                contact.IsOptedOut ? AuditAction.OptOut : AuditAction.OptIn,
                "Contact",
                contact.Id,
                $"Status opt-out {contact.FullName} menjadi {contact.IsOptedOut}");
        }

        return await GetByIdAsync(contact.Id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var contact = await _contacts.GetByIdAsync(id);
        if (contact is null)
        {
            return false;
        }

        var usedInCampaign = await _db.CampaignRecipients.AnyAsync(r => r.ContactId == id);
        if (usedInCampaign)
        {
            throw new InvalidOperationException(
                "Kontak tidak dapat dihapus karena sudah terlibat dalam campaign. Gunakan status opt-out agar riwayat tetap terjaga.");
        }

        _contacts.Remove(contact);
        await _contacts.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Delete, "Contact", id, $"Kontak {contact.FullName} dihapus");
        return true;
    }

    public async Task<IReadOnlyList<ConsentHistoryDto>> GetConsentHistoryAsync(int contactId)
    {
        return await _db.ContactConsentHistories
            .Where(h => h.ContactId == contactId)
            .OrderByDescending(h => h.CreatedAt)
            .Select(h => new ConsentHistoryDto
            {
                Id = h.Id,
                ContactId = h.ContactId,
                FromConsentStatus = h.FromConsentStatus.ToString(),
                ToConsentStatus = h.ToConsentStatus.ToString(),
                FromIsOptedOut = h.FromIsOptedOut,
                ToIsOptedOut = h.ToIsOptedOut,
                Source = h.Source,
                Reason = h.Reason,
                CreatedAt = h.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<ContactResponseDto> SetOptOutAsync(int contactId, OptOutRequestDto request)
    {
        var contact = await _contacts.GetByIdAsync(contactId)
            ?? throw new KeyNotFoundException("Kontak tidak ditemukan.");

        if (!TryParseEnum<OptOutSource>(request.Source, out var source))
        {
            throw new ArgumentException("Sumber opt-out tidak dikenal.");
        }

        if (contact.IsOptedOut)
        {
            return await GetByIdAsync(contactId) ?? Map(contact);
        }

        var previous = contact.ConsentStatus;

        contact.IsOptedOut = true;
        contact.OptedOutAt = request.OccurredAt ?? DateTime.UtcNow;
        contact.OptedOutSource = source;
        contact.OptOutReason = CleanOptional(request.Reason);
        contact.ConsentStatus = ConsentStatus.Declined;
        contact.ConsentSource = ConsentSource.DirectReply;

        await _contacts.SaveChangesAsync();
        await RecordConsentHistoryAsync(contact, previous, false, source.ToString(), request.Reason ?? "Permintaan berhenti menerima pesan");
        await _audit.LogAsync(AuditAction.OptOut, "Contact", contact.Id, $"{contact.FullName} di-opt-out (sumber: {source})");

        return await GetByIdAsync(contactId) ?? Map(contact);
    }

    public async Task<ContactResponseDto> SetOptInAsync(int contactId, OptInRequestDto request)
    {
        var contact = await _contacts.GetByIdAsync(contactId)
            ?? throw new KeyNotFoundException("Kontak tidak ditemukan.");

        var previous = contact.ConsentStatus;

        contact.IsOptedOut = false;
        contact.OptedOutAt = null;
        contact.OptedOutSource = null;
        contact.OptOutReason = null;
        contact.ConsentStatus = ConsentStatus.Granted;
        contact.ConsentSource = ConsentSource.ManualInput;
        contact.ConsentAt = request.OccurredAt ?? DateTime.UtcNow;

        await _contacts.SaveChangesAsync();
        await RecordConsentHistoryAsync(contact, previous, true, "Manual", request.Reason ?? "Izin mencabut opt-out");
        await _audit.LogAsync(AuditAction.OptIn, "Contact", contact.Id, $"{contact.FullName} di-opt-in kembali");

        return await GetByIdAsync(contactId) ?? Map(contact);
    }

    public async Task<IReadOnlyList<ContactLookupDto>> GetEligibleLookupAsync(int? groupId)
    {
        var query = _db.Contacts
            .Where(c => !c.IsOptedOut && c.ConsentStatus == ConsentStatus.Granted && c.PhoneNumber.StartsWith("628"));

        if (groupId is { } gid)
        {
            query = query.Where(c => c.GroupMemberships.Any(m => m.ContactGroupId == gid));
        }

        return await query
            .OrderBy(c => c.FullName)
            .Select(c => new ContactLookupDto
            {
                Id = c.Id,
                FullName = c.FullName,
                PhoneNumber = c.PhoneNumber,
                Company = c.Company
            })
            .ToListAsync();
    }

    public async Task<ImportPreviewResponseDto> ImportAsync(ImportPreviewRequestDto request)
    {
        if (request.Rows.Count == 0)
        {
            return new ImportPreviewResponseDto();
        }

        var existingPhones = (await _db.Contacts.Select(c => c.PhoneNumber).ToListAsync())
            .ToHashSet(StringComparer.Ordinal);

        var groupsByName = (await _db.ContactGroups.ToListAsync())
            .GroupBy(g => NormalizeGroupName(g.Name))
            .Where(g => g.Key.Length > 0)
            .ToDictionary(g => g.Key, g => g.First());

        var defaultConsent = ParseConsent(request.ConsentStatus);
        var results = new List<ImportRowResultDto>(request.Rows.Count);
        var newContacts = new List<Contact>();
        var groupsToCreate = new Dictionary<string, ContactGroup>(StringComparer.Ordinal);
        var seenInFile = new HashSet<string>(StringComparer.Ordinal);

        var valid = 0;
        var invalid = 0;
        var duplicate = 0;

        foreach (var row in request.Rows)
        {
            var groupName = CleanOptional(row.Group);
            var groupKey = groupName is null ? string.Empty : NormalizeGroupName(groupName);

            if (groupKey.Length > 0 && !groupsByName.ContainsKey(groupKey) && !groupsToCreate.ContainsKey(groupKey))
            {
                groupsToCreate[groupKey] = new ContactGroup { Name = groupName! };
            }

            if (string.IsNullOrWhiteSpace(row.Name))
            {
                invalid++;
                results.Add(new ImportRowResultDto
                {
                    RowNumber = row.RowNumber,
                    Decision = nameof(ImportRowDecision.Invalid),
                    Message = "Kolom Name kosong."
                });
                continue;
            }

            if (!_phones.IsValid(row.PhoneNumber, out var normalized, out var phoneError))
            {
                invalid++;
                results.Add(new ImportRowResultDto
                {
                    RowNumber = row.RowNumber,
                    Decision = nameof(ImportRowDecision.Invalid),
                    FullName = row.Name?.Trim(),
                    Message = phoneError
                });
                continue;
            }

            var isKnownNumber = existingPhones.Contains(normalized!);
            if (isKnownNumber || !seenInFile.Add(normalized!))
            {
                duplicate++;
                results.Add(new ImportRowResultDto
                {
                    RowNumber = row.RowNumber,
                    Decision = nameof(ImportRowDecision.Duplicate),
                    NormalizedPhone = normalized,
                    FullName = row.Name?.Trim(),
                    Message = isKnownNumber
                        ? "Nomor sudah ada di database (dilewati, data lama tidak ditimpa)."
                        : "Nomor duplikat di dalam file yang sama (baris pertama yang dipakai)."
                });
                continue;
            }

            valid++;
            results.Add(new ImportRowResultDto
            {
                RowNumber = row.RowNumber,
                Decision = request.DryRun ? nameof(ImportRowDecision.Valid) : nameof(ImportRowDecision.WillImport),
                NormalizedPhone = normalized,
                FullName = row.Name?.Trim(),
                GroupName = groupName,
                Message = defaultConsent != ConsentStatus.Granted
                    ? "Akan tersimpan, tapi belum eligible untuk campaign karena consent belum Granted."
                    : null
            });

            if (!request.DryRun)
            {
                var contact = new Contact
                {
                    FullName = row.Name!.Trim(),
                    PhoneNumber = normalized!,
                    Email = CleanOptional(row.Email),
                    ConsentStatus = defaultConsent,
                    ConsentSource = ConsentSource.ExcelImport,
                    ConsentAt = defaultConsent == ConsentStatus.Granted ? DateTime.UtcNow : null,
                    SourceChannel = "ExcelImport"
                };

                if (groupKey.Length > 0)
                {
                    var group = groupsByName.TryGetValue(groupKey, out var existing) ? existing : groupsToCreate[groupKey];
                    contact.GroupMemberships.Add(new ContactGroupMember { ContactGroup = group });
                }
                else if (request.DefaultGroupId is { } defaultGroupId)
                {
                    contact.GroupMemberships.Add(new ContactGroupMember { ContactGroupId = defaultGroupId });
                }

                newContacts.Add(contact);
            }
        }

        var createdGroups = 0;
        var imported = 0;

        if (!request.DryRun)
        {
            if (groupsToCreate.Count > 0)
            {
                _db.ContactGroups.AddRange(groupsToCreate.Values);
                createdGroups = groupsToCreate.Count;
            }

            _db.Contacts.AddRange(newContacts);
            await _db.SaveChangesAsync();
            imported = newContacts.Count;

            foreach (var contact in newContacts)
            {
                await RecordConsentHistoryAsync(contact, ConsentStatus.Unknown, false, "ExcelImport", "Dibuat dari import Excel");
            }

            await _audit.LogAsync(
                AuditAction.Import,
                "Contact",
                null,
                $"Import Excel: {imported} kontak dibuat, {duplicate} duplikat, {invalid} invalid, {createdGroups} grup baru");
        }

        return new ImportPreviewResponseDto
        {
            TotalRows = request.Rows.Count,
            ValidRows = valid,
            InvalidRows = invalid,
            DuplicateRows = duplicate,
            ImportedRows = imported,
            CreatedGroups = createdGroups,
            Rows = results
        };
    }

    private string ValidatePhone(string raw)
    {
        if (!_phones.IsValid(raw, out var normalized, out var error))
        {
            throw new ArgumentException(error ?? "Nomor HP tidak valid.");
        }

        return normalized!;
    }

    private void EnsureUniquePhone(string phone, int? excludeId)
    {
        var clash = _db.Contacts.Any(c => c.PhoneNumber == phone && (excludeId == null || c.Id != excludeId));
        if (clash)
        {
            throw new ArgumentException($"Nomor {phone} sudah terdaftar sebagai kontak lain.");
        }
    }

    private async Task<List<int>> ResolveGroupIdsAsync(List<int> groupIds)
    {
        if (groupIds.Count == 0)
        {
            return new List<int>();
        }

        return await _db.ContactGroups
            .Where(g => groupIds.Contains(g.Id))
            .Select(g => g.Id)
            .ToListAsync();
    }

    private async Task RecordConsentHistoryAsync(
        Contact contact,
        ConsentStatus fromConsent,
        bool fromOptedOut,
        string? source,
        string? reason)
    {
        _db.ContactConsentHistories.Add(new ContactConsentHistory
        {
            ContactId = contact.Id,
            FromConsentStatus = fromConsent,
            ToConsentStatus = contact.ConsentStatus,
            FromIsOptedOut = fromOptedOut,
            ToIsOptedOut = contact.IsOptedOut,
            Source = source,
            Reason = reason,
            ChangedByUserId = _currentUser.UserId
        });

        await _db.SaveChangesAsync();
    }

    private static string? CleanOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeGroupName(string name) =>
        string.Concat(name.Trim().ToLowerInvariant().Where(ch => !char.IsPunctuation(ch)));

    private static bool TryParseEnum<T>(string? value, out T result) where T : struct
    {
        result = default;
        return !string.IsNullOrWhiteSpace(value) && Enum.TryParse(value, true, out result);
    }

    private static ConsentStatus ParseConsent(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Enum.TryParse<ConsentStatus>(value, true, out var parsed))
        {
            return ConsentStatus.Unknown;
        }

        return parsed;
    }

    private static ConsentSource ParseConsentSource(string? value, ConsentStatus consent)
    {
        if (!string.IsNullOrWhiteSpace(value) && Enum.TryParse<ConsentSource>(value, true, out var parsed))
        {
            return parsed;
        }

        return consent == ConsentStatus.Granted ? ConsentSource.ManualInput : ConsentSource.NotDocumented;
    }

    private static ContactResponseDto Map(Contact c) => new()
    {
        Id = c.Id,
        FullName = c.FullName,
        PhoneNumber = c.PhoneNumber,
        Email = c.Email,
        Company = c.Company,
        Category = c.Category,
        Notes = c.Notes,
        ConsentStatus = c.ConsentStatus.ToString(),
        ConsentSource = c.ConsentSource.ToString(),
        ConsentAt = c.ConsentAt,
        IsOptedOut = c.IsOptedOut,
        OptedOutAt = c.OptedOutAt,
        OptedOutSource = c.OptedOutSource?.ToString(),
        OptOutReason = c.OptOutReason,
        SourceChannel = c.SourceChannel,
        IsEligibleRecipient = !c.IsOptedOut && c.ConsentStatus == ConsentStatus.Granted && c.PhoneNumber.StartsWith("628"),
        Groups = c.GroupMemberships
            .Where(m => m.ContactGroup is not null)
            .Select(m => new ContactGroupOptionDto { Id = m.ContactGroup!.Id, Name = m.ContactGroup.Name })
            .OrderBy(g => g.Name, StringComparer.Ordinal)
            .ToList(),
        CreatedAt = c.CreatedAt,
        UpdatedAt = c.UpdatedAt
    };
}
