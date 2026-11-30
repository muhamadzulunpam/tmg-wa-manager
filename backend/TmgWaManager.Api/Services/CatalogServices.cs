using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;
using TmgWaManager.Api.Repositories;

namespace TmgWaManager.Api.Services;

public class ContactGroupService : IContactGroupService
{
    private readonly TmgWaManagerDbContext _db;
    private readonly IRepository<ContactGroup> _groups;
    private readonly IAuditService _audit;

    public ContactGroupService(TmgWaManagerDbContext db, IRepository<ContactGroup> groups, IAuditService audit)
    {
        _db = db;
        _groups = groups;
        _audit = audit;
    }

    public async Task<IReadOnlyList<ContactGroupResponseDto>> GetAsync()
    {
        var groups = await _db.ContactGroups
            .Include(g => g.Members)
            .OrderBy(g => g.Name)
            .ToListAsync();

        return groups.Select(Map).ToList();
    }

    public async Task<ContactGroupResponseDto> CreateAsync(ContactGroupUpsertRequestDto request)
    {
        var name = request.Name.Trim();
        if (await _db.ContactGroups.AnyAsync(g => g.Name == name))
        {
            throw new ArgumentException($"Grup \"{name}\" sudah ada.");
        }

        var group = new ContactGroup { Name = name, Description = Trim(request.Description) };
        await _groups.AddAsync(group);
        await _groups.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Create, "ContactGroup", group.Id, $"Grup {group.Name} dibuat");

        return Map(group);
    }

    public async Task<ContactGroupResponseDto?> UpdateAsync(int id, ContactGroupUpsertRequestDto request)
    {
        var group = await _db.ContactGroups.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == id);
        if (group is null)
        {
            return null;
        }

        var name = request.Name.Trim();
        if (await _db.ContactGroups.AnyAsync(g => g.Name == name && g.Id != id))
        {
            throw new ArgumentException($"Grup \"{name}\" sudah ada.");
        }

        group.Name = name;
        group.Description = Trim(request.Description);
        _groups.Update(group);
        await _groups.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Update, "ContactGroup", group.Id, $"Grup {group.Name} diperbarui");

        return Map(group);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var group = await _db.ContactGroups.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == id);
        if (group is null)
        {
            return false;
        }

        _groups.Remove(group);
        await _groups.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Delete, "ContactGroup", id, $"Grup {group.Name} dihapus ({group.Members.Count} keanggotaan ikut terhapus)");
        return true;
    }

    public async Task<IReadOnlyList<ContactLookupDto>> GetMembersAsync(int groupId)
    {
        if (!await _db.ContactGroups.AnyAsync(g => g.Id == groupId))
        {
            throw new KeyNotFoundException("Grup tidak ditemukan.");
        }

        return await _db.ContactGroupMembers
            .Where(m => m.ContactGroupId == groupId)
            .Select(m => new ContactLookupDto
            {
                Id = m.ContactId,
                FullName = m.Contact!.FullName,
                PhoneNumber = m.Contact.PhoneNumber,
                Company = m.Contact.Company
            })
            .OrderBy(c => c.FullName)
            .ToListAsync();
    }

    public async Task<int> AddMembersAsync(int groupId, GroupMembersRequestDto request)
    {
        var group = await _db.ContactGroups.FirstOrDefaultAsync(g => g.Id == groupId)
            ?? throw new KeyNotFoundException("Grup tidak ditemukan.");

        var candidateIds = await _db.Contacts
            .Where(c => request.ContactIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToListAsync();

        var alreadyIn = await _db.ContactGroupMembers
            .Where(m => m.ContactGroupId == groupId && candidateIds.Contains(m.ContactId))
            .Select(m => m.ContactId)
            .ToListAsync();

        var toAdd = candidateIds.Except(alreadyIn)
            .Select(cid => new ContactGroupMember { ContactGroupId = groupId, ContactId = cid })
            .ToList();

        if (toAdd.Count > 0)
        {
            await _db.ContactGroupMembers.AddRangeAsync(toAdd);
            await _db.SaveChangesAsync();
            await _audit.LogAsync(AuditAction.Update, "ContactGroup", groupId, $"{toAdd.Count} kontak ditambahkan ke grup {group.Name}");
        }

        return toAdd.Count;
    }

    public async Task<int> RemoveMembersAsync(int groupId, GroupMembersRequestDto request)
    {
        if (!await _db.ContactGroups.AnyAsync(g => g.Id == groupId))
        {
            throw new KeyNotFoundException("Grup tidak ditemukan.");
        }

        var members = await _db.ContactGroupMembers
            .Where(m => m.ContactGroupId == groupId && request.ContactIds.Contains(m.ContactId))
            .ToListAsync();

        if (members.Count > 0)
        {
            _db.ContactGroupMembers.RemoveRange(members);
            await _db.SaveChangesAsync();
            await _audit.LogAsync(AuditAction.Update, "ContactGroup", groupId, $"{members.Count} kontak dikeluarkan dari grup");
        }

        return members.Count;
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ContactGroupResponseDto Map(ContactGroup g) => new()
    {
        Id = g.Id,
        Name = g.Name,
        Description = g.Description,
        MemberCount = g.Members?.Count ?? 0,
        CreatedAt = g.CreatedAt,
        UpdatedAt = g.UpdatedAt
    };
}

public class MessageTemplateService : IMessageTemplateService
{
    private readonly TmgWaManagerDbContext _db;
    private readonly IRepository<MessageTemplate> _templates;
    private readonly ITemplateRendererService _renderer;
    private readonly IAuditService _audit;

    public MessageTemplateService(
        TmgWaManagerDbContext db,
        IRepository<MessageTemplate> templates,
        ITemplateRendererService renderer,
        IAuditService audit)
    {
        _db = db;
        _templates = templates;
        _renderer = renderer;
        _audit = audit;
    }

    public async Task<IReadOnlyList<MessageTemplateResponseDto>> GetAsync()
    {
        var templates = await _db.MessageTemplates.OrderBy(t => t.TemplateName).ToListAsync();
        var usage = await _db.Campaigns
            .GroupBy(c => c.MessageTemplateId)
            .Select(g => new { TemplateId = g.Key, Count = g.Count() })
            .ToListAsync();

        return templates.Select(t => Map(t, usage.FirstOrDefault(u => u.TemplateId == t.Id)?.Count ?? 0)).ToList();
    }

    public async Task<MessageTemplateResponseDto?> GetByIdAsync(int id)
    {
        var template = await _db.MessageTemplates.FirstOrDefaultAsync(t => t.Id == id);
        if (template is null)
        {
            return null;
        }

        var usage = await _db.Campaigns.CountAsync(c => c.MessageTemplateId == id);
        return Map(template, usage);
    }

    public async Task<MessageTemplateResponseDto> CreateAsync(MessageTemplateUpsertRequestDto request)
    {
        var name = request.TemplateName.Trim();
        if (await _db.MessageTemplates.AnyAsync(t => t.TemplateName == name))
        {
            throw new ArgumentException($"Template \"{name}\" sudah ada.");
        }

        ValidateVariables(request.MessageContent);

        var template = new MessageTemplate
        {
            TemplateName = name,
            MessageContent = request.MessageContent,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim()
        };

        await _templates.AddAsync(template);
        await _templates.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Create, "MessageTemplate", template.Id, $"Template {template.TemplateName} dibuat");

        return await GetByIdAsync(template.Id) ?? Map(template, 0);
    }

    public async Task<MessageTemplateResponseDto?> UpdateAsync(int id, MessageTemplateUpsertRequestDto request)
    {
        var template = await _db.MessageTemplates.FirstOrDefaultAsync(t => t.Id == id);
        if (template is null)
        {
            return null;
        }

        var name = request.TemplateName.Trim();
        if (await _db.MessageTemplates.AnyAsync(t => t.TemplateName == name && t.Id != id))
        {
            throw new ArgumentException($"Template \"{name}\" sudah ada.");
        }

        ValidateVariables(request.MessageContent);

        template.TemplateName = name;
        template.MessageContent = request.MessageContent;
        template.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        _templates.Update(template);
        await _templates.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Update, "MessageTemplate", template.Id, $"Template {template.TemplateName} diperbarui");

        return await GetByIdAsync(template.Id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var template = await _db.MessageTemplates.FirstOrDefaultAsync(t => t.Id == id);
        if (template is null)
        {
            return false;
        }

        if (await _db.Campaigns.AnyAsync(c => c.MessageTemplateId == id))
        {
            throw new InvalidOperationException("Template dipakai oleh campaign dan tidak dapat dihapus.");
        }

        _templates.Remove(template);
        await _templates.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Delete, "MessageTemplate", id, $"Template {template.TemplateName} dihapus");
        return true;
    }

    public async Task<IReadOnlyList<TemplatePreviewItemDto>> PreviewAsync(TemplatePreviewRequestDto request)
    {
        var ids = request.ContactIds.Take(20).ToList();
        var contacts = await _db.Contacts.Where(c => ids.Contains(c.Id)).OrderBy(c => c.FullName).ToListAsync();

        ValidateVariables(request.MessageContent, throwOnError: false);

        return contacts.Select(c => new TemplatePreviewItemDto
        {
            ContactId = c.Id,
            FullName = c.FullName,
            PhoneNumber = c.PhoneNumber,
            RenderedMessage = _renderer.Render(request.MessageContent, c),
            MissingVariables = _renderer.FindMissingVariables(request.MessageContent, c)
        }).ToList();
    }

    private void ValidateVariables(string content, bool throwOnError = true)
    {
        var unknown = _renderer.FindMissingVariables(content, new Contact());
        if (unknown.Count == 0 || !throwOnError)
        {
            return;
        }

        throw new ArgumentException(
            $"Variabel tidak dikenal: {string.Join(", ", unknown.Select(v => "{{" + v + "}}"))}. " +
            $"Variabel yang didukung: {string.Join(", ", TemplateRendererService.SupportedVariables.Select(v => "{{" + v + "}}"))}.");
    }

    private MessageTemplateResponseDto Map(MessageTemplate t, int usage) => new()
    {
        Id = t.Id,
        TemplateName = t.TemplateName,
        MessageContent = t.MessageContent,
        Description = t.Description,
        Variables = _renderer.ExtractVariables(t.MessageContent),
        UsageCount = usage,
        CreatedAt = t.CreatedAt,
        UpdatedAt = t.UpdatedAt
    };
}
