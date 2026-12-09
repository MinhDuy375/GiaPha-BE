using System.Collections.Concurrent;
using System.Security.Claims;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Services.Messaging;

/// <summary>Tên các group SignalR. Luôn kèm dòng họ để một người mở 2 dòng họ ở 2 tab không bị lẫn sự kiện.</summary>
public static class MessagingGroups
{
    public static string FamilyTree(Guid familyTreeId) => $"ft:{familyTreeId:N}";
    public static string User(Guid familyTreeId, Guid userId) => $"ft:{familyTreeId:N}:u:{userId:N}";
}

/// <summary>Theo dõi kết nối đang mở của từng người trong từng dòng họ (để ngắt khi bị xóa khỏi dòng họ).</summary>
public sealed class MessagingConnectionRegistry
{
    private readonly ConcurrentDictionary<(Guid TreeId, Guid UserId), ConcurrentDictionary<string, byte>> _connections = new();

    public void Add(Guid treeId, Guid userId, string connectionId) =>
        _connections.GetOrAdd((treeId, userId), _ => new()).TryAdd(connectionId, 0);

    public void Remove(Guid treeId, Guid userId, string connectionId)
    {
        if (_connections.TryGetValue((treeId, userId), out var set))
            set.TryRemove(connectionId, out _);
    }

    public IReadOnlyCollection<string> Get(Guid treeId, Guid userId) =>
        _connections.TryGetValue((treeId, userId), out var set) ? set.Keys.ToList() : Array.Empty<string>();
}

[Authorize(Policy = "messaging.use")]
public sealed class MessagingHub : Hub
{
    // Không gửi "đang soạn tin" cho nhóm quá đông
    private const int TypingMaxParticipants = 50;

    private readonly AppDbContext _context;
    private readonly CurrentFamilyTreeService _familyTree;
    private readonly MessagingConnectionRegistry _registry;

    public MessagingHub(AppDbContext context, CurrentFamilyTreeService familyTree, MessagingConnectionRegistry registry)
    {
        _context = context;
        _familyTree = familyTree;
        _registry = registry;
    }

    private (Guid TreeId, Guid UserId)? Identity()
    {
        var treeClaim = Context.User?.FindFirst("family_tree_id")?.Value;
        var userClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(treeClaim, out var treeId) || !Guid.TryParse(userClaim, out var userId)) return null;
        _familyTree.UseFamilyTree(treeId);
        return (treeId, userId);
    }

    public override async Task OnConnectedAsync()
    {
        var identity = Identity();
        if (identity == null) { Context.Abort(); return; }
        var (treeId, userId) = identity.Value;

        // Bắt buộc còn là thành viên Hoạt động của dòng họ và tài khoản chưa bị khóa
        var active = await _context.FamilyTreeMemberships.AsNoTracking()
            .AnyAsync(m => m.FamilyTreeId == treeId && m.UserId == userId && m.Status == MembershipStatus.Active && m.User.IsActive);
        if (!active) { Context.Abort(); return; }

        _registry.Add(treeId, userId, Context.ConnectionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, MessagingGroups.FamilyTree(treeId));
        await Groups.AddToGroupAsync(Context.ConnectionId, MessagingGroups.User(treeId, userId));
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        var identity = Identity();
        if (identity != null) _registry.Remove(identity.Value.TreeId, identity.Value.UserId, Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>Báo "đang soạn tin..." cho những người còn lại (chỉ chat 1–1 và nhóm nhỏ).</summary>
    public async Task Typing(Guid conversationId)
    {
        var identity = Identity();
        if (identity == null) return;
        var (treeId, userId) = identity.Value;

        var conversation = await _context.Conversations.AsNoTracking()
            .Where(c => c.Id == conversationId && c.Type != ConversationType.FamilyGeneral)
            .Select(c => new
            {
                IsMember = c.Participants.Any(p => p.UserId == userId && p.LeftAt == null),
                Others = c.Participants.Where(p => p.UserId != userId && p.LeftAt == null).Select(p => p.UserId).ToList()
            })
            .FirstOrDefaultAsync();
        if (conversation == null || !conversation.IsMember || conversation.Others.Count + 1 > TypingMaxParticipants) return;

        var name = await _context.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync();
        var groups = conversation.Others.Select(other => MessagingGroups.User(treeId, other)).ToList();
        await Clients.Groups(groups).SendAsync("Typing", new { conversationId, userId, name });
    }
}
