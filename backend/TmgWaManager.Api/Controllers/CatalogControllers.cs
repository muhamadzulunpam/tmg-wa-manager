using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Interfaces;

namespace TmgWaManager.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth)
    {
        _auth = auth;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequestDto request)
    {
        var response = await _auth.LoginAsync(request);
        return Ok(response);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> Me()
    {
        var profile = await _auth.GetCurrentProfileAsync();
        return profile is null ? Unauthorized() : Ok(profile);
    }
}

[ApiController]
[Route("api/contacts")]
[Authorize(Roles = "Admin")]
public class ContactsController : ControllerBase
{
    private readonly IContactService _contacts;

    public ContactsController(IContactService contacts)
    {
        _contacts = contacts;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<ContactResponseDto>>> Get(
        [FromQuery] string? search,
        [FromQuery] int? groupId,
        [FromQuery] string? consentStatus,
        [FromQuery] bool? optedOut,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        return Ok(await _contacts.GetAsync(search, groupId, consentStatus, optedOut, page, pageSize));
    }

    /// <summary>Kontak yang boleh dijadikan penerima campaign (consent granted, tidak opt-out).</summary>
    [HttpGet("eligible")]
    public async Task<ActionResult<IReadOnlyList<ContactLookupDto>>> Eligible([FromQuery] int? groupId)
    {
        return Ok(await _contacts.GetEligibleLookupAsync(groupId));
    }

    [HttpGet("opted-out")]
    public async Task<ActionResult<PagedResultDto<ContactResponseDto>>> OptedOut(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        return Ok(await _contacts.GetAsync(null, null, null, true, page, pageSize));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ContactResponseDto>> GetOne(int id)
    {
        var contact = await _contacts.GetByIdAsync(id);
        return contact is null ? NotFound(new { message = "Kontak tidak ditemukan." }) : Ok(contact);
    }

    [HttpPost]
    public async Task<ActionResult<ContactResponseDto>> Create([FromBody] ContactUpsertRequestDto request)
    {
        var created = await _contacts.CreateAsync(request);
        return CreatedAtAction(nameof(GetOne), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ContactResponseDto>> Update(int id, [FromBody] ContactUpsertRequestDto request)
    {
        var updated = await _contacts.UpdateAsync(id, request);
        return updated is null ? NotFound(new { message = "Kontak tidak ditemukan." }) : Ok(updated);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _contacts.DeleteAsync(id);
        return deleted ? NoContent() : NotFound(new { message = "Kontak tidak ditemukan." });
    }

    [HttpGet("{id:int}/consent-history")]
    public async Task<ActionResult<IReadOnlyList<ConsentHistoryDto>>> ConsentHistory(int id)
    {
        return Ok(await _contacts.GetConsentHistoryAsync(id));
    }

    [HttpPost("{id:int}/opt-out")]
    public async Task<ActionResult<ContactResponseDto>> OptOut(int id, [FromBody] OptOutRequestDto request)
    {
        return Ok(await _contacts.SetOptOutAsync(id, request));
    }

    [HttpPost("{id:int}/opt-in")]
    public async Task<ActionResult<ContactResponseDto>> OptIn(int id, [FromBody] OptInRequestDto request)
    {
        return Ok(await _contacts.SetOptInAsync(id, request));
    }

    /// <summary>
    /// Menerima baris hasil parsing Excel di sisi klien (SheetJS). dryRun=true hanya memvalidasi.
    /// </summary>
    [HttpPost("import")]
    public async Task<ActionResult<ImportPreviewResponseDto>> Import([FromBody] ImportPreviewRequestDto request)
    {
        return Ok(await _contacts.ImportAsync(request));
    }
}

[ApiController]
[Route("api/contact-groups")]
[Authorize(Roles = "Admin")]
public class ContactGroupsController : ControllerBase
{
    private readonly IContactGroupService _groups;

    public ContactGroupsController(IContactGroupService groups)
    {
        _groups = groups;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ContactGroupResponseDto>>> Get() => Ok(await _groups.GetAsync());

    [HttpPost]
    public async Task<ActionResult<ContactGroupResponseDto>> Create([FromBody] ContactGroupUpsertRequestDto request)
    {
        var created = await _groups.CreateAsync(request);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ContactGroupResponseDto>> Update(int id, [FromBody] ContactGroupUpsertRequestDto request)
    {
        var updated = await _groups.UpdateAsync(id, request);
        return updated is null ? NotFound(new { message = "Grup tidak ditemukan." }) : Ok(updated);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        return await _groups.DeleteAsync(id) ? NoContent() : NotFound(new { message = "Grup tidak ditemukan." });
    }

    [HttpGet("{id:int}/members")]
    public async Task<ActionResult<IReadOnlyList<ContactLookupDto>>> Members(int id) => Ok(await _groups.GetMembersAsync(id));

    [HttpPost("{id:int}/members")]
    public async Task<ActionResult<object>> AddMembers(int id, [FromBody] GroupMembersRequestDto request)
    {
        var added = await _groups.AddMembersAsync(id, request);
        return Ok(new { added });
    }

    [HttpDelete("{id:int}/members")]
    public async Task<ActionResult<object>> RemoveMembers(int id, [FromBody] GroupMembersRequestDto request)
    {
        var removed = await _groups.RemoveMembersAsync(id, request);
        return Ok(new { removed });
    }
}

[ApiController]
[Route("api/templates")]
[Authorize(Roles = "Admin")]
public class TemplatesController : ControllerBase
{
    private readonly IMessageTemplateService _templates;

    public TemplatesController(IMessageTemplateService templates)
    {
        _templates = templates;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MessageTemplateResponseDto>>> Get() => Ok(await _templates.GetAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MessageTemplateResponseDto>> GetOne(int id)
    {
        var template = await _templates.GetByIdAsync(id);
        return template is null ? NotFound(new { message = "Template tidak ditemukan." }) : Ok(template);
    }

    [HttpPost]
    public async Task<ActionResult<MessageTemplateResponseDto>> Create([FromBody] MessageTemplateUpsertRequestDto request)
    {
        var created = await _templates.CreateAsync(request);
        return CreatedAtAction(nameof(GetOne), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<MessageTemplateResponseDto>> Update(int id, [FromBody] MessageTemplateUpsertRequestDto request)
    {
        var updated = await _templates.UpdateAsync(id, request);
        return updated is null ? NotFound(new { message = "Template tidak ditemukan." }) : Ok(updated);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        return await _templates.DeleteAsync(id) ? NoContent() : NotFound(new { message = "Template tidak ditemukan." });
    }

    [HttpPost("preview")]
    public async Task<ActionResult<IReadOnlyList<TemplatePreviewItemDto>>> Preview([FromBody] TemplatePreviewRequestDto request)
    {
        return Ok(await _templates.PreviewAsync(request));
    }
}
