using Microsoft.AspNetCore.SignalR;

namespace LacVietGenealogy.API.Services.Messaging;

/// <summary>Đẩy sự kiện real-time xuống client. Service gọi qua lớp này, không phụ thuộc trực tiếp vào hub.</summary>
public sealed class MessagingNotifier
{
    private readonly IHubContext<MessagingHub> _hub;
    private readonly MessagingConnectionRegistry _registry;
    private readonly ILogger<MessagingNotifier> _logger;

    public MessagingNotifier(IHubContext<MessagingHub> hub, MessagingConnectionRegistry registry, ILogger<MessagingNotifier> logger)
    {
        _hub = hub;
        _registry = registry;
        _logger = logger;
    }

    public Task ToUsersAsync(Guid familyTreeId, IEnumerable<Guid> userIds, string eventName, object payload)
    {
        var groups = userIds.Distinct().Select(userId => MessagingGroups.User(familyTreeId, userId)).ToList();
        return groups.Count == 0 ? Task.CompletedTask : SafeAsync(() => _hub.Clients.Groups(groups).SendAsync(eventName, payload));
    }

    public Task ToFamilyTreeAsync(Guid familyTreeId, string eventName, object payload) =>
        SafeAsync(() => _hub.Clients.Group(MessagingGroups.FamilyTree(familyTreeId)).SendAsync(eventName, payload));

    /// <summary>Gỡ người dùng khỏi các group của dòng họ (bị xóa khỏi dòng họ / bị khóa tài khoản).</summary>
    public async Task RevokeAsync(Guid familyTreeId, Guid userId)
    {
        foreach (var connectionId in _registry.Get(familyTreeId, userId))
        {
            await SafeAsync(() => _hub.Clients.Client(connectionId).SendAsync("MembershipRevoked", new { familyTreeId }));
            await SafeAsync(() => _hub.Groups.RemoveFromGroupAsync(connectionId, MessagingGroups.FamilyTree(familyTreeId)));
            await SafeAsync(() => _hub.Groups.RemoveFromGroupAsync(connectionId, MessagingGroups.User(familyTreeId, userId)));
        }
    }

    // Lỗi đẩy real-time không được làm hỏng thao tác đã lưu DB thành công
    private async Task SafeAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { _logger.LogWarning(ex, "Không đẩy được sự kiện nhắn tin real-time."); }
    }
}
