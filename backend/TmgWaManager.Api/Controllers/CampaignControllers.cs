using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Interfaces;

namespace TmgWaManager.Api.Controllers;

[ApiController]
[Route("api/campaigns")]
[Authorize(Roles = "Admin")]
public class CampaignsController : ControllerBase
{
    private readonly ICampaignService _campaigns;
    private readonly ISendingActivityService _activities;

    public CampaignsController(ICampaignService campaigns, ISendingActivityService activities)
    {
        _campaigns = campaigns;
        _activities = activities;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CampaignResponseDto>>> Get(
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] int? month,
        [FromQuery] int? year,
        [FromQuery] int? campaignId)
    {
        var safeMonth = month is >= 1 and <= 12 ? month : null;
        var safeYear = year is >= 1900 and <= 2999 ? year : null;
        var safeCampaignId = campaignId is > 0 ? campaignId : null;

        return Ok(await _campaigns.GetAsync(status, search, safeMonth, safeYear, safeCampaignId));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CampaignDetailDto>> GetOne(int id)
    {
        var campaign = await _campaigns.GetByIdAsync(id);
        return campaign is null ? NotFound(new { message = "Campaign tidak ditemukan." }) : Ok(campaign);
    }

    [HttpPost]
    public async Task<ActionResult<CampaignResponseDto>> Create([FromBody] CampaignUpsertRequestDto request)
    {
        var created = await _campaigns.CreateAsync(request);
        return CreatedAtAction(nameof(GetOne), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CampaignResponseDto>> Update(int id, [FromBody] CampaignUpsertRequestDto request)
    {
        var updated = await _campaigns.UpdateAsync(id, request);
        return updated is null ? NotFound(new { message = "Campaign tidak ditemukan." }) : Ok(updated);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        return await _campaigns.DeleteAsync(id) ? NoContent() : NotFound(new { message = "Campaign tidak ditemukan." });
    }

    [HttpPost("{id:int}/recipients")]
    public async Task<ActionResult<AddRecipientsResultDto>> AddRecipients(int id, [FromBody] AddRecipientsRequestDto request)
    {
        return Ok(await _campaigns.AddRecipientsAsync(id, request));
    }

    [HttpDelete("{id:int}/recipients/{recipientId:int}")]
    public async Task<IActionResult> RemoveRecipient(int id, int recipientId)
    {
        return await _campaigns.RemoveRecipientAsync(id, recipientId)
            ? NoContent()
            : NotFound(new { message = "Penerima tidak ditemukan." });
    }

    [HttpGet("{id:int}/recipients")]
    public async Task<ActionResult<IReadOnlyList<CampaignRecipientDto>>> Recipients(int id, [FromQuery] string? status)
    {
        return Ok(await _campaigns.GetRecipientsAsync(id, status));
    }

    [HttpPost("{id:int}/start")]
    public async Task<ActionResult<CampaignResponseDto>> Start(int id)
    {
        var started = await _campaigns.StartAsync(id);
        return started is null ? NotFound(new { message = "Campaign tidak ditemukan." }) : Ok(started);
    }

    [HttpPost("{id:int}/complete")]
    public async Task<ActionResult<CampaignResponseDto>> Complete(int id)
    {
        var done = await _campaigns.CompleteAsync(id);
        return done is null ? NotFound(new { message = "Campaign tidak ditemukan." }) : Ok(done);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<CampaignResponseDto>> Cancel(int id)
    {
        var cancelled = await _campaigns.CancelAsync(id);
        return cancelled is null ? NotFound(new { message = "Campaign tidak ditemukan." }) : Ok(cancelled);
    }

    [HttpGet("{id:int}/activities")]
    public async Task<ActionResult<IReadOnlyList<SendingActivityDto>>> Activities(int id)
    {
        return Ok(await _activities.GetCampaignActivitiesAsync(id));
    }
}

/// <summary>
/// Aksi pencatatan aktivitas manual. Endpoint ini TIDAK mengirim pesan apa pun ke WhatsApp.
/// </summary>
[ApiController]
[Route("api/campaign-recipients")]
[Authorize(Roles = "Admin")]
public class CampaignRecipientsController : ControllerBase
{
    private readonly ISendingActivityService _activities;

    public CampaignRecipientsController(ISendingActivityService activities)
    {
        _activities = activities;
    }

    [HttpPost("{id:int}/opened")]
    public async Task<ActionResult<CampaignRecipientDto>> Opened(int id, [FromBody] CampaignRecipientStatusUpdateDto? request)
    {
        return Ok(await _activities.MarkOpenedAsync(id, request ?? new CampaignRecipientStatusUpdateDto()));
    }

    [HttpPost("{id:int}/confirm-sent")]
    public async Task<ActionResult<CampaignRecipientDto>> ConfirmSent(int id, [FromBody] CampaignRecipientStatusUpdateDto? request)
    {
        return Ok(await _activities.ConfirmSentAsync(id, request ?? new CampaignRecipientStatusUpdateDto()));
    }

    [HttpPost("{id:int}/failed")]
    public async Task<ActionResult<CampaignRecipientDto>> Failed(int id, [FromBody] CampaignRecipientStatusUpdateDto? request)
    {
        return Ok(await _activities.MarkFailedAsync(id, request ?? new CampaignRecipientStatusUpdateDto()));
    }

    [HttpPost("{id:int}/skip")]
    public async Task<ActionResult<CampaignRecipientDto>> Skipped(int id, [FromBody] CampaignRecipientStatusUpdateDto? request)
    {
        return Ok(await _activities.MarkSkippedAsync(id, request ?? new CampaignRecipientStatusUpdateDto()));
    }
}

/// <summary>Riwayat aktivitas lintas campaign dengan filter.</summary>
[ApiController]
[Route("api/sending-activities")]
[Authorize(Roles = "Admin")]
public class SendingActivitiesController : ControllerBase
{
    private readonly ISendingActivityService _activities;

    public SendingActivitiesController(ISendingActivityService activities)
    {
        _activities = activities;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<SendingActivityDto>>> Get(
        [FromQuery] int? campaignId,
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        return Ok(await _activities.GetHistoryAsync(campaignId, search, status, from, to, page, pageSize));
    }
}

[ApiController]
[Route("api/reports")]
[Authorize(Roles = "Admin")]
public class ReportsController : ControllerBase
{
    private readonly IReportService _reports;

    public ReportsController(IReportService reports)
    {
        _reports = reports;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> Dashboard() => Ok(await _reports.GetDashboardAsync());

    [HttpGet("campaigns")]
    public async Task<ActionResult<CampaignReportDto>> Campaigns(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? campaignId)
    {
        return Ok(await _reports.GetCampaignReportAsync(from, to, campaignId));
    }

    [HttpGet("audit-logs")]
    public async Task<ActionResult<PagedResultDto<AuditLogDto>>> AuditLogs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        return Ok(await _reports.GetAuditLogsAsync(page, pageSize));
    }

    [HttpGet("system")]
    [AllowAnonymous]
    public async Task<ActionResult<SystemInfoDto>> System() => Ok(await _reports.GetSystemInfoAsync());
}
