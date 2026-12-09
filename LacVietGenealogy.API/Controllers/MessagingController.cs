using System.Security.Claims;
using LacVietGenealogy.API.Services.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Nhắn tin & trao đổi nội bộ dòng họ. Gửi tin qua REST, sự kiện real-time đẩy qua SignalR (/hubs/messaging).</summary>
[ApiController]
[Route("api/messaging")]
[Authorize(Policy = "messaging.use")]
public class MessagingController : ControllerBase
{
    private readonly MessagingService _messaging;

    public MessagingController(MessagingService messaging)
    {
        _messaging = messaging;
    }

    public sealed record OpenDirectRequest(Guid UserId);
    public sealed record UserIdsRequest(List<Guid> UserIds);
    public sealed record RoleRequest(string Role);
    public sealed record MuteRequest(bool Muted);
    public sealed record ReadRequest(long Seq);
    public sealed record PinRequest(bool Pinned);

    // ── Hội thoại ────────────────────────────────────────────────────────────
    [HttpGet("conversations")]
    public Task<IActionResult> List(CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.ListConversationsAsync(actor, ct)));

    [HttpGet("conversations/{id:guid}")]
    public Task<IActionResult> Summary(Guid id, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.GetSummaryAsync(actor, id, ct)));

    [HttpGet("conversations/{id:guid}/detail")]
    public Task<IActionResult> Detail(Guid id, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.GetDetailAsync(actor, id, ct)));

    [HttpPost("direct")]
    public Task<IActionResult> OpenDirect([FromBody] OpenDirectRequest request, CancellationToken ct) =>
        Run(async actor => Ok(new { id = await _messaging.OpenDirectAsync(actor, request.UserId, ct) }));

    [HttpPost("groups")]
    public Task<IActionResult> CreateGroup([FromBody] CreateGroupInput request, CancellationToken ct) =>
        Run(async actor => Ok(new { id = await _messaging.CreateGroupAsync(actor, request, ct) }));

    [HttpPut("conversations/{id:guid}")]
    public Task<IActionResult> Update(Guid id, [FromBody] UpdateConversationInput request, CancellationToken ct) =>
        Run(async actor => { await _messaging.UpdateConversationAsync(actor, id, request, ct); return NoContent(); });

    [HttpPost("conversations/{id:guid}/participants")]
    public Task<IActionResult> AddParticipants(Guid id, [FromBody] UserIdsRequest request, CancellationToken ct) =>
        Run(async actor => { await _messaging.AddParticipantsAsync(actor, id, request.UserIds ?? [], ct); return NoContent(); });

    [HttpDelete("conversations/{id:guid}/participants/{userId:guid}")]
    public Task<IActionResult> RemoveParticipant(Guid id, Guid userId, CancellationToken ct) =>
        Run(async actor => { await _messaging.RemoveParticipantAsync(actor, id, userId, ct); return NoContent(); });

    [HttpPut("conversations/{id:guid}/participants/{userId:guid}/role")]
    public Task<IActionResult> SetRole(Guid id, Guid userId, [FromBody] RoleRequest request, CancellationToken ct) =>
        Run(async actor => { await _messaging.SetParticipantRoleAsync(actor, id, userId, request.Role, ct); return NoContent(); });

    [HttpPost("conversations/{id:guid}/leave")]
    public Task<IActionResult> Leave(Guid id, CancellationToken ct) =>
        Run(async actor => { await _messaging.LeaveAsync(actor, id, ct); return NoContent(); });

    [HttpPut("conversations/{id:guid}/mute")]
    public Task<IActionResult> Mute(Guid id, [FromBody] MuteRequest request, CancellationToken ct) =>
        Run(async actor => { await _messaging.SetMutedAsync(actor, id, request.Muted, ct); return NoContent(); });

    [HttpPost("conversations/{id:guid}/read")]
    public Task<IActionResult> MarkRead(Guid id, [FromBody] ReadRequest request, CancellationToken ct) =>
        Run(async actor => Ok(new { lastReadSeq = await _messaging.MarkReadAsync(actor, id, request.Seq, ct) }));

    // ── Tin nhắn ─────────────────────────────────────────────────────────────
    [HttpGet("conversations/{id:guid}/messages")]
    public Task<IActionResult> Messages(Guid id, [FromQuery] long? beforeSeq, [FromQuery] long? afterSeq, [FromQuery] int? limit, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.GetMessagesAsync(actor, id, beforeSeq, afterSeq, limit, ct)));

    [HttpPost("conversations/{id:guid}/messages")]
    [RequestSizeLimit(MessagingFileStore.MaxRequestSize)]
    [RequestFormLimits(MultipartBodyLengthLimit = MessagingFileStore.MaxRequestSize)]
    public Task<IActionResult> Send(Guid id, [FromForm] SendMessageInput input, [FromForm] List<IFormFile>? files, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.SendAsync(actor, id, input, files ?? [], ct)));

    [HttpGet("conversations/{id:guid}/search")]
    public Task<IActionResult> Search(Guid id, [FromQuery] string? q, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.SearchAsync(actor, id, q, ct)));

    [HttpGet("conversations/{id:guid}/media")]
    public Task<IActionResult> Media(Guid id, [FromQuery] string? kind, [FromQuery] int offset, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.GetMediaAsync(actor, id, kind, offset, ct)));

    [HttpPost("messages/{id:guid}/recall")]
    public Task<IActionResult> Recall(Guid id, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.RecallAsync(actor, id, ct)));

    [HttpPost("messages/{id:guid}/remove")]
    public Task<IActionResult> Remove(Guid id, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.RemoveAsync(actor, id, ct)));

    [HttpPost("messages/{id:guid}/hide")]
    public Task<IActionResult> Hide(Guid id, CancellationToken ct) =>
        Run(async actor => { await _messaging.HideForMeAsync(actor, id, ct); return NoContent(); });

    [HttpPut("messages/{id:guid}/pin")]
    public Task<IActionResult> Pin(Guid id, [FromBody] PinRequest request, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.SetPinnedAsync(actor, id, request.Pinned, ct)));

    // ── Danh bạ ──────────────────────────────────────────────────────────────
    [HttpGet("contacts")]
    public Task<IActionResult> Contacts(CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.GetContactsAsync(actor, ct)));

    [HttpGet("branch-suggestions/{memberId:guid}")]
    public Task<IActionResult> BranchSuggestions(Guid memberId, CancellationToken ct) =>
        Run(async actor => Ok(await _messaging.GetBranchSuggestionsAsync(actor, memberId, ct)));

    // ── Tải tệp đính kèm (URL có chữ ký, không cần bearer token để dùng được trong thẻ <img>) ──
    [HttpGet("files/{familyTreeId:guid}/{storedName}")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadFile(Guid familyTreeId, string storedName, [FromQuery] long exp, [FromQuery] string? sig, [FromQuery] string? name,
        [FromQuery] bool download, [FromServices] MessagingFileStore files, CancellationToken ct)
    {
        var stored = await files.OpenSignedAsync(familyTreeId, storedName, exp, sig ?? string.Empty, ct);
        if (stored == null) return NotFound(new { message = "Liên kết tệp không hợp lệ hoặc đã hết hạn." });
        var contentType = files.GetContentType(storedName);
        Response.Headers.CacheControl = "private, max-age=3600";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return download
            ? File(stored.Content, contentType, string.IsNullOrWhiteSpace(name) ? storedName : name)
            : File(stored.Content, contentType);
    }

    private async Task<IActionResult> Run(Func<MessagingActor, Task<IActionResult>> action)
    {
        var userClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var treeClaim = User.FindFirst("family_tree_id")?.Value;
        if (!Guid.TryParse(userClaim, out var userId) || !Guid.TryParse(treeClaim, out var treeId)) return Unauthorized();
        var actor = new MessagingActor(userId, treeId, User.FindAll("permissions").Any(c => c.Value == "messaging.manage"));
        try
        {
            return await action(actor);
        }
        catch (MessagingException ex)
        {
            return StatusCode(ex.StatusCode, new { message = ex.Message });
        }
    }
}
