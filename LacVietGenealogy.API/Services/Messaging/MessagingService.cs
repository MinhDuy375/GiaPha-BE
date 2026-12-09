using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Services.Messaging;

/// <summary>
/// Nơi duy nhất ghi dữ liệu nhắn tin. Mọi truy vấn đi qua global query filter theo FamilyTreeId.
/// Tin nhắn được đánh số Seq tăng dần trong từng hội thoại (cấp trong transaction có khóa dòng),
/// số chưa đọc = Conversation.LastSeq - Participant.LastReadSeq.
/// </summary>
public sealed class MessagingService
{
    public const string GeneralKey = "general";
    public const int MaxContentLength = 4000;
    public static readonly TimeSpan RecallWindow = TimeSpan.FromHours(24);
    private const int DefaultPageSize = 30;
    private const int MaxPageSize = 100;
    private const string DefaultMemberRoleName = "Thành viên thường";

    private readonly AppDbContext _context;
    private readonly MessagingFileStore _files;
    private readonly MessagingNotifier _notifier;

    public MessagingService(AppDbContext context, MessagingFileStore files, MessagingNotifier notifier)
    {
        _context = context;
        _files = files;
        _notifier = notifier;
    }

    // ── Hội thoại ────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ConversationSummaryDto>> ListConversationsAsync(MessagingActor actor, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        await EnsureGeneralAsync(actor, ct);

        var rows = await _context.ConversationParticipants.AsNoTracking()
            .Where(p => p.UserId == actor.UserId && p.LeftAt == null)
            .Select(p => new ParticipantRow(p.Conversation, p, p.Conversation.Participants.Count(x => x.LeftAt == null)))
            .ToListAsync(ct);
        var summaries = await BuildSummariesAsync(actor, rows, ct);
        return summaries.OrderByDescending(s => s.SortAt).ToList();
    }

    public async Task<ConversationSummaryDto> GetSummaryAsync(MessagingActor actor, Guid conversationId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: false, ct);
        var count = await _context.ConversationParticipants.CountAsync(p => p.ConversationId == conversationId && p.LeftAt == null, ct);
        return (await BuildSummariesAsync(actor, [new ParticipantRow(conversation, me, count)], ct))[0];
    }

    public async Task<ConversationDetailDto> GetDetailAsync(MessagingActor actor, Guid conversationId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: false, ct);

        var participants = await _context.ConversationParticipants.AsNoTracking()
            .Where(p => p.ConversationId == conversationId && p.LeftAt == null)
            .OrderByDescending(p => p.Role).ThenBy(p => p.JoinedAt)
            .Select(p => new { p.UserId, p.Role, p.JoinedAt })
            .ToListAsync(ct);
        var summary = (await BuildSummariesAsync(actor, [new ParticipantRow(conversation, me, participants.Count)], ct))[0];
        var people = await LoadPeopleAsync(actor.FamilyTreeId, participants.Select(p => p.UserId), ct);

        var pinnedIds = await VisibleMessages(actor, conversationId)
            .Where(m => m.PinnedAt != null && m.RecalledAt == null && m.RemovedAt == null)
            .OrderByDescending(m => m.PinnedAt).Select(m => m.Id).Take(20)
            .ToListAsync(ct);
        var pinned = await LoadMessageDtosAsync(actor, pinnedIds, ct);

        var isGroupAdmin = conversation.Type == ConversationType.Group && me.Role >= ConversationParticipantRole.Admin;
        return new ConversationDetailDto(
            summary,
            conversation.Description,
            conversation.BranchRootMemberId,
            conversation.FamilyEventId,
            participants.Select(p => new ParticipantDto(people[p.UserId], RoleName(p.Role), p.JoinedAt)).ToList(),
            pinnedIds.Select(id => pinned.First(m => m.Id == id)).ToList(),
            CanManageMembers: isGroupAdmin,
            CanEditInfo: isGroupAdmin || (conversation.Type == ConversationType.FamilyGeneral && actor.CanManage),
            CanPin: CanPin(actor, conversation, me),
            CanModerate: CanModerate(actor, conversation),
            CanMarkImportant: conversation.Type == ConversationType.FamilyGeneral && actor.CanManage,
            CanLeave: conversation.Type == ConversationType.Group);
    }

    public async Task<Guid> OpenDirectAsync(MessagingActor actor, Guid otherUserId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        if (otherUserId == actor.UserId) throw new MessagingException("Không thể nhắn tin cho chính mình.");
        if (!await IsActiveMemberAsync(actor.FamilyTreeId, otherUserId, ct))
            throw new MessagingException("Người này không phải thành viên đang hoạt động của dòng họ.", 404);

        var key = DirectKey(actor.UserId, otherUserId);
        var conversation = await _context.Conversations.Include(c => c.Participants).FirstOrDefaultAsync(c => c.UniqueKey == key, ct);
        if (conversation != null)
        {
            foreach (var participant in conversation.Participants.Where(p => p.LeftAt != null))
                participant.LeftAt = null;
            await _context.SaveChangesAsync(ct);
            return conversation.Id;
        }

        conversation = new Conversation
        {
            FamilyTreeId = actor.FamilyTreeId,
            Type = ConversationType.Direct,
            UniqueKey = key,
            CreatedByUserId = actor.UserId
        };
        conversation.Participants.Add(NewParticipant(conversation, actor.UserId, ConversationParticipantRole.Member));
        conversation.Participants.Add(NewParticipant(conversation, otherUserId, ConversationParticipantRole.Member));
        _context.Conversations.Add(conversation);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Hai người cùng mở hội thoại một lúc: bản kia đã được tạo trước
            _context.ChangeTracker.Clear();
            return await _context.Conversations.Where(c => c.UniqueKey == key).Select(c => c.Id).FirstAsync(ct);
        }
        return conversation.Id;
    }

    public async Task<Guid> CreateGroupAsync(MessagingActor actor, CreateGroupInput input, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new MessagingException("Vui lòng nhập tên nhóm.");
        if (name.Length > 150) throw new MessagingException("Tên nhóm tối đa 150 ký tự.");
        var kind = ParseEnum(input.GroupKind, ConversationGroupKind.Custom);
        if (input.BranchRootMemberId.HasValue && !await _context.Members.AnyAsync(m => m.Id == input.BranchRootMemberId, ct))
            throw new MessagingException("Không tìm thấy thành viên đứng đầu chi.");
        if (input.FamilyEventId.HasValue && !await _context.FamilyEvents.AnyAsync(e => e.Id == input.FamilyEventId, ct))
            throw new MessagingException("Không tìm thấy sự kiện.");

        var userIds = await FilterActiveMembersAsync(actor.FamilyTreeId, input.UserIds.Where(id => id != actor.UserId), ct);

        var conversation = new Conversation
        {
            FamilyTreeId = actor.FamilyTreeId,
            Type = ConversationType.Group,
            Name = name,
            Description = Trim(input.Description, 1000),
            GroupKind = kind,
            BranchRootMemberId = kind == ConversationGroupKind.Branch ? input.BranchRootMemberId : null,
            FamilyEventId = kind == ConversationGroupKind.Event ? input.FamilyEventId : null,
            CreatedByUserId = actor.UserId
        };
        conversation.Participants.Add(NewParticipant(conversation, actor.UserId, ConversationParticipantRole.Owner));
        foreach (var userId in userIds)
            conversation.Participants.Add(NewParticipant(conversation, userId, ConversationParticipantRole.Member));

        var actorName = await UserNameAsync(actor.UserId, ct);
        await using (var tx = await _context.Database.BeginTransactionAsync(ct))
        {
            _context.Conversations.Add(conversation);
            await _context.SaveChangesAsync(ct);
            await AppendAsync(conversation, SystemMessage(conversation, $"{actorName} đã tạo nhóm \"{name}\"."), ct);
            conversation.Participants.First(p => p.UserId == actor.UserId).LastReadSeq = conversation.LastSeq;
            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await _notifier.ToUsersAsync(actor.FamilyTreeId, conversation.Participants.Select(p => p.UserId), "ConversationChanged", new { conversationId = conversation.Id });
        return conversation.Id;
    }

    public async Task UpdateConversationAsync(MessagingActor actor, Guid conversationId, UpdateConversationInput input, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        var notes = new List<string>();
        var actorName = await UserNameAsync(actor.UserId, ct);

        if (conversation.Type == ConversationType.Group)
        {
            if (me.Role < ConversationParticipantRole.Admin) throw new MessagingException("Chỉ quản trị nhóm được sửa thông tin nhóm.", 403);
        }
        else if (conversation.Type == ConversationType.FamilyGeneral)
        {
            if (!actor.CanManage) throw new MessagingException("Chỉ quản trị gia phả được cấu hình kênh chung.", 403);
            if (input.PostingMode != null)
            {
                var mode = ParseEnum(input.PostingMode, conversation.PostingMode);
                if (mode != conversation.PostingMode)
                {
                    conversation.PostingMode = mode;
                    notes.Add(mode == ConversationPostingMode.AdminsOnly
                        ? $"{actorName} đã chuyển kênh chung sang chế độ chỉ ban quản trị gửi thông báo."
                        : $"{actorName} đã mở kênh chung cho mọi thành viên trao đổi.");
                }
            }
        }
        else throw new MessagingException("Không thể sửa thông tin hội thoại 1–1.");

        if (input.Name != null)
        {
            var name = input.Name.Trim();
            if (name.Length == 0 || name.Length > 150) throw new MessagingException("Tên hội thoại phải từ 1 đến 150 ký tự.");
            if (name != conversation.Name)
            {
                conversation.Name = name;
                notes.Add($"{actorName} đã đổi tên thành \"{name}\".");
            }
        }
        if (input.Description != null) conversation.Description = Trim(input.Description, 1000);
        conversation.UpdatedAt = DateTime.UtcNow;

        await SaveWithSystemMessagesAsync(conversation, notes, ct);
        await NotifyConversationChangedAsync(conversation, null, ct);
    }

    public async Task AddParticipantsAsync(MessagingActor actor, Guid conversationId, IEnumerable<Guid> userIds, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        RequireGroupAdmin(conversation, me);

        var valid = await FilterActiveMembersAsync(actor.FamilyTreeId, userIds, ct);
        var existing = await _context.ConversationParticipants.Where(p => p.ConversationId == conversationId).ToListAsync(ct);
        var added = new List<Guid>();
        foreach (var userId in valid)
        {
            var participant = existing.FirstOrDefault(p => p.UserId == userId);
            if (participant == null)
            {
                _context.ConversationParticipants.Add(new ConversationParticipant
                {
                    FamilyTreeId = conversation.FamilyTreeId,
                    ConversationId = conversation.Id,
                    UserId = userId,
                    LastReadSeq = conversation.LastSeq
                });
                added.Add(userId);
            }
            else if (participant.LeftAt != null)
            {
                participant.LeftAt = null;
                participant.Role = ConversationParticipantRole.Member;
                participant.JoinedAt = DateTime.UtcNow;
                participant.LastReadSeq = conversation.LastSeq;
                added.Add(userId);
            }
        }
        if (added.Count == 0) return;

        var names = await _context.Users.Where(u => added.Contains(u.Id)).Select(u => u.FullName).ToListAsync(ct);
        var actorName = await UserNameAsync(actor.UserId, ct);
        await SaveWithSystemMessagesAsync(conversation, [$"{actorName} đã thêm {string.Join(", ", names)} vào nhóm."], ct);
        await NotifyConversationChangedAsync(conversation, null, ct);
    }

    public async Task RemoveParticipantAsync(MessagingActor actor, Guid conversationId, Guid userId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        if (userId == actor.UserId) { await LeaveAsync(actor, conversationId, ct); return; }
        RequireGroupAdmin(conversation, me);

        var target = await _context.ConversationParticipants.FirstOrDefaultAsync(p => p.ConversationId == conversationId && p.UserId == userId && p.LeftAt == null, ct)
            ?? throw new MessagingException("Người này không có trong nhóm.", 404);
        if (target.Role >= me.Role) throw new MessagingException("Bạn không thể mời người có vai trò ngang hoặc cao hơn ra khỏi nhóm.", 403);
        target.LeftAt = DateTime.UtcNow;

        var actorName = await UserNameAsync(actor.UserId, ct);
        var targetName = await UserNameAsync(userId, ct);
        await SaveWithSystemMessagesAsync(conversation, [$"{actorName} đã mời {targetName} ra khỏi nhóm."], ct);
        await NotifyConversationChangedAsync(conversation, [userId], ct);
    }

    public async Task SetParticipantRoleAsync(MessagingActor actor, Guid conversationId, Guid userId, string role, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        if (conversation.Type != ConversationType.Group || me.Role != ConversationParticipantRole.Owner)
            throw new MessagingException("Chỉ người tạo nhóm được phân quyền quản trị nhóm.", 403);
        var newRole = ParseEnum(role, ConversationParticipantRole.Member);
        var target = await _context.ConversationParticipants.FirstOrDefaultAsync(p => p.ConversationId == conversationId && p.UserId == userId && p.LeftAt == null, ct)
            ?? throw new MessagingException("Người này không có trong nhóm.", 404);
        if (target.UserId == actor.UserId) throw new MessagingException("Không thể đổi vai trò của chính mình.");

        var notes = new List<string>();
        var actorName = await UserNameAsync(actor.UserId, ct);
        var targetName = await UserNameAsync(userId, ct);
        if (newRole == ConversationParticipantRole.Owner)
        {
            // Chuyển quyền trưởng nhóm
            target.Role = ConversationParticipantRole.Owner;
            me.Role = ConversationParticipantRole.Admin;
            notes.Add($"{actorName} đã chuyển quyền trưởng nhóm cho {targetName}.");
        }
        else if (target.Role != newRole)
        {
            target.Role = newRole;
            notes.Add(newRole == ConversationParticipantRole.Admin
                ? $"{actorName} đã đặt {targetName} làm quản trị nhóm."
                : $"{actorName} đã gỡ quyền quản trị nhóm của {targetName}.");
        }
        await SaveWithSystemMessagesAsync(conversation, notes, ct);
        await NotifyConversationChangedAsync(conversation, null, ct);
    }

    public async Task LeaveAsync(MessagingActor actor, Guid conversationId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        if (conversation.Type != ConversationType.Group) throw new MessagingException("Chỉ có thể rời khỏi nhóm.");

        me.LeftAt = DateTime.UtcNow;
        if (me.Role == ConversationParticipantRole.Owner)
        {
            // Trao quyền trưởng nhóm cho quản trị lâu nhất, nếu không có thì cho thành viên lâu nhất
            var heir = await _context.ConversationParticipants
                .Where(p => p.ConversationId == conversationId && p.LeftAt == null && p.UserId != actor.UserId)
                .OrderByDescending(p => p.Role).ThenBy(p => p.JoinedAt)
                .FirstOrDefaultAsync(ct);
            if (heir != null) heir.Role = ConversationParticipantRole.Owner;
        }
        me.Role = ConversationParticipantRole.Member;

        var actorName = await UserNameAsync(actor.UserId, ct);
        await SaveWithSystemMessagesAsync(conversation, [$"{actorName} đã rời khỏi nhóm."], ct);
        await NotifyConversationChangedAsync(conversation, [actor.UserId], ct);
    }

    public async Task SetMutedAsync(MessagingActor actor, Guid conversationId, bool muted, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (_, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        me.IsMuted = muted;
        await _context.SaveChangesAsync(ct);
        await _notifier.ToUsersAsync(actor.FamilyTreeId, [actor.UserId], "ConversationChanged", new { conversationId });
    }

    public async Task<long> MarkReadAsync(MessagingActor actor, Guid conversationId, long seq, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        var target = Math.Min(seq, conversation.LastSeq);
        if (target > me.LastReadSeq)
        {
            me.LastReadSeq = target;
            await _context.SaveChangesAsync(ct);
        }
        // Đồng bộ các tab / thiết bị khác của cùng người dùng
        await _notifier.ToUsersAsync(actor.FamilyTreeId, [actor.UserId], "ReadUpdated",
            new { conversationId, lastReadSeq = me.LastReadSeq, unreadCount = Math.Max(0, conversation.LastSeq - me.LastReadSeq) });
        return me.LastReadSeq;
    }

    // ── Tin nhắn ─────────────────────────────────────────────────────────────

    public async Task<MessagePageDto> GetMessagesAsync(MessagingActor actor, Guid conversationId, long? beforeSeq, long? afterSeq, int? limit, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        await LoadForParticipantAsync(actor, conversationId, tracking: false, ct);
        var take = Math.Clamp(limit ?? DefaultPageSize, 1, MaxPageSize);
        var query = VisibleMessages(actor, conversationId);

        List<Guid> ids;
        bool hasMore;
        if (afterSeq.HasValue)
        {
            var rows = await query.Where(m => m.Seq > afterSeq.Value).OrderBy(m => m.Seq).Select(m => m.Id).Take(take + 1).ToListAsync(ct);
            hasMore = rows.Count > take;
            ids = rows.Take(take).ToList();
        }
        else
        {
            if (beforeSeq.HasValue) query = query.Where(m => m.Seq < beforeSeq.Value);
            var rows = await query.OrderByDescending(m => m.Seq).Select(m => m.Id).Take(take + 1).ToListAsync(ct);
            hasMore = rows.Count > take;
            ids = rows.Take(take).ToList();
        }
        var items = (await LoadMessageDtosAsync(actor, ids, ct)).OrderBy(m => m.Seq).ToList();
        return new MessagePageDto(items, hasMore);
    }

    public async Task<MessageDto> SendAsync(MessagingActor actor, Guid conversationId, SendMessageInput input, IReadOnlyList<IFormFile> files, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var (conversation, me) = await LoadForParticipantAsync(actor, conversationId, tracking: true, ct);
        if (!CanPost(actor, conversation))
            throw new MessagingException("Kênh chung đang ở chế độ chỉ ban quản trị gửi thông báo.", 403);

        var content = input.Content?.Trim();
        if (string.IsNullOrEmpty(content)) content = null;
        if (content?.Length > MaxContentLength) throw new MessagingException($"Tin nhắn tối đa {MaxContentLength} ký tự.");
        files = files.Where(f => f.Length > 0).ToList();
        if (content == null && files.Count == 0) throw new MessagingException("Tin nhắn đang trống.");
        if (files.Count > MessagingFileStore.MaxFilesPerMessage)
            throw new MessagingException($"Mỗi tin nhắn tối đa {MessagingFileStore.MaxFilesPerMessage} tệp.");

        var clientMessageId = Trim(input.ClientMessageId, 64);
        if (clientMessageId != null)
        {
            // Gửi lại cùng một tin (mạng chập chờn): trả về bản đã lưu, không tạo trùng
            var existingId = await _context.Messages
                .Where(m => m.ConversationId == conversationId && m.SenderUserId == actor.UserId && m.ClientMessageId == clientMessageId)
                .Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            if (existingId.HasValue) return (await LoadMessageDtosAsync(actor, [existingId.Value], ct))[0];
        }

        if (input.ReplyToMessageId.HasValue &&
            !await _context.Messages.AnyAsync(m => m.Id == input.ReplyToMessageId && m.ConversationId == conversationId, ct))
            throw new MessagingException("Tin nhắn được trả lời không thuộc hội thoại này.");

        var kinds = new List<(IFormFile File, MessageAttachmentKind Kind)>();
        foreach (var file in files)
        {
            var error = _files.Validate(file, out var kind);
            if (error != null) throw new MessagingException(error);
            kinds.Add((file, kind));
        }

        var message = new Message
        {
            FamilyTreeId = conversation.FamilyTreeId,
            ConversationId = conversation.Id,
            Type = MessageType.Text,
            SenderUserId = actor.UserId,
            Content = content,
            ReplyToMessageId = input.ReplyToMessageId,
            ClientMessageId = clientMessageId,
            IsImportant = input.IsImportant && conversation.Type == ConversationType.FamilyGeneral && actor.CanManage
        };

        var saved = new List<MessageAttachment>();
        try
        {
            foreach (var (file, kind) in kinds)
            {
                var attachment = await _files.SaveAsync(conversation.FamilyTreeId, file, kind, ct);
                attachment.MessageId = message.Id;
                saved.Add(attachment);
                message.Attachments.Add(attachment);
            }

            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            await AppendAsync(conversation, message, ct);
            me.LastReadSeq = message.Seq;
            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            foreach (var attachment in saved) await _files.DeleteAsync(conversation.FamilyTreeId, attachment.StoredFileName, CancellationToken.None);
            throw;
        }

        var dto = (await LoadMessageDtosAsync(actor, [message.Id], ct))[0];
        await BroadcastAsync(conversation, "MessageCreated", new { conversationId, message = dto }, ct);

        if (conversation.Type == ConversationType.FamilyGeneral &&
            (message.IsImportant || conversation.PostingMode == ConversationPostingMode.AdminsOnly))
            await CreateAnnouncementNotificationsAsync(actor, conversation, message, ct);
        return dto;
    }

    public async Task<MessageDto> RecallAsync(MessagingActor actor, Guid messageId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var message = await _context.Messages.Include(m => m.Attachments).FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new MessagingException("Không tìm thấy tin nhắn.", 404);
        var (conversation, _) = await LoadForParticipantAsync(actor, message.ConversationId, tracking: false, ct);
        if (message.SenderUserId != actor.UserId) throw new MessagingException("Chỉ người gửi được thu hồi tin nhắn.", 403);
        if (message.RecalledAt != null || message.RemovedAt != null) throw new MessagingException("Tin nhắn đã được thu hồi hoặc gỡ.");
        if (DateTime.UtcNow - message.CreatedAt > RecallWindow)
            throw new MessagingException("Chỉ có thể thu hồi tin nhắn trong vòng 24 giờ sau khi gửi.");

        message.RecalledAt = DateTime.UtcNow;
        message.Content = null;
        message.PinnedAt = null;
        message.PinnedByUserId = null;
        foreach (var attachment in message.Attachments.ToList())
        {
            await _files.DeleteAsync(message.FamilyTreeId, attachment.StoredFileName, ct);
            _context.MessageAttachments.Remove(attachment);
        }
        await _context.SaveChangesAsync(ct);
        return await PublishUpdatedAsync(actor, conversation, message.Id, ct);
    }

    /// <summary>Quản trị gia phả gỡ tin vi phạm (kênh chung và nhóm, không áp dụng cho chat 1–1).</summary>
    public async Task<MessageDto> RemoveAsync(MessagingActor actor, Guid messageId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var message = await _context.Messages.FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new MessagingException("Không tìm thấy tin nhắn.", 404);
        var (conversation, _) = await LoadForParticipantAsync(actor, message.ConversationId, tracking: false, ct);
        if (!CanModerate(actor, conversation)) throw new MessagingException("Bạn không có quyền gỡ tin nhắn này.", 403);
        if (message.Type == MessageType.System) throw new MessagingException("Không thể gỡ tin nhắn hệ thống.");
        if (message.RemovedAt != null || message.RecalledAt != null) throw new MessagingException("Tin nhắn đã được thu hồi hoặc gỡ.");

        // Giữ nội dung trong DB để đối chiếu khi cần, chỉ không hiển thị nữa
        message.RemovedAt = DateTime.UtcNow;
        message.RemovedByUserId = actor.UserId;
        message.PinnedAt = null;
        message.PinnedByUserId = null;
        await _context.SaveChangesAsync(ct);
        return await PublishUpdatedAsync(actor, conversation, message.Id, ct);
    }

    public async Task HideForMeAsync(MessagingActor actor, Guid messageId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var message = await _context.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new MessagingException("Không tìm thấy tin nhắn.", 404);
        await LoadForParticipantAsync(actor, message.ConversationId, tracking: false, ct);
        if (!await _context.MessageHiddenForUsers.AnyAsync(h => h.MessageId == messageId && h.UserId == actor.UserId, ct))
        {
            _context.MessageHiddenForUsers.Add(new MessageHiddenForUser { FamilyTreeId = message.FamilyTreeId, MessageId = messageId, UserId = actor.UserId });
            await _context.SaveChangesAsync(ct);
        }
        await _notifier.ToUsersAsync(actor.FamilyTreeId, [actor.UserId], "MessageHidden", new { conversationId = message.ConversationId, messageId });
    }

    public async Task<MessageDto> SetPinnedAsync(MessagingActor actor, Guid messageId, bool pinned, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var message = await _context.Messages.FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new MessagingException("Không tìm thấy tin nhắn.", 404);
        var (conversation, me) = await LoadForParticipantAsync(actor, message.ConversationId, tracking: false, ct);
        if (!CanPin(actor, conversation, me)) throw new MessagingException("Bạn không có quyền ghim tin nhắn trong hội thoại này.", 403);
        if (message.RecalledAt != null || message.RemovedAt != null || message.Type == MessageType.System)
            throw new MessagingException("Không thể ghim tin nhắn này.");

        var wasPinned = message.PinnedAt != null;
        message.PinnedAt = pinned ? DateTime.UtcNow : null;
        message.PinnedByUserId = pinned ? actor.UserId : null;
        await _context.SaveChangesAsync(ct);
        var dto = await PublishUpdatedAsync(actor, conversation, message.Id, ct);

        if (pinned && !wasPinned && conversation.Type == ConversationType.FamilyGeneral && !message.IsImportant &&
            conversation.PostingMode == ConversationPostingMode.Open)
            await CreateAnnouncementNotificationsAsync(actor, conversation, message, ct);
        return dto;
    }

    public async Task<IReadOnlyList<MessageDto>> SearchAsync(MessagingActor actor, Guid conversationId, string? keyword, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        await LoadForParticipantAsync(actor, conversationId, tracking: false, ct);
        var q = keyword?.Trim();
        if (string.IsNullOrEmpty(q) || q.Length < 2) return [];
        var ids = await VisibleMessages(actor, conversationId)
            .Where(m => m.Type == MessageType.Text && m.RecalledAt == null && m.RemovedAt == null && m.Content != null && m.Content.Contains(q))
            .OrderByDescending(m => m.Seq).Select(m => m.Id).Take(50)
            .ToListAsync(ct);
        return (await LoadMessageDtosAsync(actor, ids, ct)).OrderByDescending(m => m.Seq).ToList();
    }

    public async Task<IReadOnlyList<MediaItemDto>> GetMediaAsync(MessagingActor actor, Guid conversationId, string? kind, int offset, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        await LoadForParticipantAsync(actor, conversationId, tracking: false, ct);
        var attachmentKind = ParseEnum(kind, MessageAttachmentKind.Image);
        var visibleIds = VisibleMessages(actor, conversationId).Where(m => m.RecalledAt == null && m.RemovedAt == null).Select(m => m.Id);
        var rows = await _context.MessageAttachments.AsNoTracking()
            .Where(a => a.Kind == attachmentKind && visibleIds.Contains(a.MessageId))
            .OrderByDescending(a => a.CreatedAt)
            .Skip(Math.Max(0, offset)).Take(60)
            .Select(a => new { Attachment = a, a.Message.Seq, a.Message.SenderUserId, a.Message.CreatedAt })
            .ToListAsync(ct);
        var people = await LoadPeopleAsync(actor.FamilyTreeId, rows.Where(r => r.SenderUserId.HasValue).Select(r => r.SenderUserId!.Value), ct);
        return rows.Select(r => new MediaItemDto(
            ToAttachmentDto(r.Attachment), r.Attachment.MessageId, r.Seq,
            r.SenderUserId.HasValue && people.TryGetValue(r.SenderUserId.Value, out var p) ? p.FullName : null,
            r.CreatedAt)).ToList();
    }

    // ── Danh bạ ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PersonDto>> GetContactsAsync(MessagingActor actor, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        var ids = await ActiveMemberships(actor.FamilyTreeId).Select(m => m.UserId).ToListAsync(ct);
        var people = await LoadPeopleAsync(actor.FamilyTreeId, ids, ct);
        return people.Values.OrderBy(p => p.FullName).ToList();
    }

    /// <summary>Gợi ý thành viên cho nhóm theo chi: những tài khoản liên kết với người đứng đầu chi, con cháu và vợ/chồng của họ.</summary>
    public async Task<IReadOnlyList<PersonDto>> GetBranchSuggestionsAsync(MessagingActor actor, Guid rootMemberId, CancellationToken ct)
    {
        await EnsureActiveMemberAsync(actor, ct);
        if (!await _context.Members.AnyAsync(m => m.Id == rootMemberId, ct)) throw new MessagingException("Không tìm thấy thành viên.", 404);

        var links = await _context.ParentChildRelationships.AsNoTracking().Select(r => new { r.ParentId, r.ChildId }).ToListAsync(ct);
        var spouses = await _context.SpouseRelationships.AsNoTracking().Select(s => new { s.HusbandId, s.WifeId }).ToListAsync(ct);
        var childrenOf = links.GroupBy(l => l.ParentId).ToDictionary(g => g.Key, g => g.Select(l => l.ChildId).ToList());

        var branch = new HashSet<Guid> { rootMemberId };
        var queue = new Queue<Guid>([rootMemberId]);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!childrenOf.TryGetValue(current, out var children)) continue;
            foreach (var child in children.Where(branch.Add)) queue.Enqueue(child);
        }
        foreach (var spouse in spouses)
        {
            if (branch.Contains(spouse.HusbandId)) branch.Add(spouse.WifeId);
            else if (branch.Contains(spouse.WifeId)) branch.Add(spouse.HusbandId);
        }

        var ids = await ActiveMemberships(actor.FamilyTreeId)
            .Where(m => m.LinkedMemberId != null && branch.Contains(m.LinkedMemberId.Value))
            .Select(m => m.UserId).ToListAsync(ct);
        var people = await LoadPeopleAsync(actor.FamilyTreeId, ids, ct);
        return people.Values.OrderBy(p => p.Generation ?? int.MaxValue).ThenBy(p => p.FullName).ToList();
    }

    /// <summary>Người dùng bị xóa khỏi dòng họ: rời mọi hội thoại và bị ngắt kết nối real-time.</summary>
    public async Task RevokeMemberAsync(Guid familyTreeId, Guid userId, bool leaveConversations, CancellationToken ct)
    {
        if (leaveConversations)
        {
            var now = DateTime.UtcNow;
            await _context.ConversationParticipants
                .Where(p => p.UserId == userId && p.LeftAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.LeftAt, now), ct);
        }
        await _notifier.RevokeAsync(familyTreeId, userId);
    }

    // ── Nội bộ ───────────────────────────────────────────────────────────────

    private sealed record ParticipantRow(Conversation Conversation, ConversationParticipant Me, int Count);

    private IQueryable<FamilyTreeMembership> ActiveMemberships(Guid familyTreeId) =>
        _context.FamilyTreeMemberships.AsNoTracking()
            .Where(m => m.FamilyTreeId == familyTreeId && m.Status == MembershipStatus.Active && m.User.IsActive);

    private async Task EnsureActiveMemberAsync(MessagingActor actor, CancellationToken ct)
    {
        if (!await IsActiveMemberAsync(actor.FamilyTreeId, actor.UserId, ct))
            throw new MessagingException("Bạn không còn là thành viên đang hoạt động của dòng họ này.", 403);
    }

    private Task<bool> IsActiveMemberAsync(Guid familyTreeId, Guid userId, CancellationToken ct) =>
        ActiveMemberships(familyTreeId).AnyAsync(m => m.UserId == userId, ct);

    private async Task<List<Guid>> FilterActiveMembersAsync(Guid familyTreeId, IEnumerable<Guid> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return ids;
        return await ActiveMemberships(familyTreeId).Where(m => ids.Contains(m.UserId)).Select(m => m.UserId).Distinct().ToListAsync(ct);
    }

    /// <summary>Kênh chung tự tạo lần đầu có người mở; mọi thành viên hoạt động tự động tham gia.</summary>
    private async Task<Conversation> EnsureGeneralAsync(MessagingActor actor, CancellationToken ct)
    {
        var general = await _context.Conversations.FirstOrDefaultAsync(c => c.UniqueKey == GeneralKey, ct);
        if (general == null)
        {
            general = new Conversation
            {
                FamilyTreeId = actor.FamilyTreeId,
                Type = ConversationType.FamilyGeneral,
                Name = "Kênh chung dòng họ",
                UniqueKey = GeneralKey
            };
            _context.Conversations.Add(general);
            try { await _context.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                _context.ChangeTracker.Clear();
                general = await _context.Conversations.FirstAsync(c => c.UniqueKey == GeneralKey, ct);
            }
        }

        var me = await _context.ConversationParticipants.FirstOrDefaultAsync(p => p.ConversationId == general.Id && p.UserId == actor.UserId, ct);
        if (me == null)
        {
            // Người mới vào không bị dồn cả lịch sử thành tin chưa đọc
            _context.ConversationParticipants.Add(NewParticipant(general, actor.UserId, ConversationParticipantRole.Member, general.LastSeq));
            try { await _context.SaveChangesAsync(ct); }
            catch (DbUpdateException) { _context.ChangeTracker.Clear(); }
        }
        else if (me.LeftAt != null)
        {
            me.LeftAt = null;
            me.LastReadSeq = Math.Max(me.LastReadSeq, general.LastSeq);
            await _context.SaveChangesAsync(ct);
        }
        return general;
    }

    private async Task<(Conversation Conversation, ConversationParticipant Me)> LoadForParticipantAsync(
        MessagingActor actor, Guid conversationId, bool tracking, CancellationToken ct)
    {
        var conversations = tracking ? _context.Conversations : _context.Conversations.AsNoTracking();
        var conversation = await conversations.FirstOrDefaultAsync(c => c.Id == conversationId, ct)
            ?? throw new MessagingException("Không tìm thấy cuộc trò chuyện.", 404);
        if (conversation.Type == ConversationType.FamilyGeneral)
        {
            // Kênh chung: thành viên hoạt động luôn có mặt, tạo dòng participant nếu còn thiếu
            await EnsureGeneralAsync(actor, ct);
        }
        var participants = tracking ? _context.ConversationParticipants : _context.ConversationParticipants.AsNoTracking();
        var me = await participants.FirstOrDefaultAsync(p => p.ConversationId == conversationId && p.UserId == actor.UserId && p.LeftAt == null, ct)
            ?? throw new MessagingException("Bạn không tham gia cuộc trò chuyện này.", 403);
        return (conversation, me);
    }

    private IQueryable<Message> VisibleMessages(MessagingActor actor, Guid conversationId) =>
        _context.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId &&
                        !_context.MessageHiddenForUsers.Any(h => h.MessageId == m.Id && h.UserId == actor.UserId));

    /// <summary>Cấp Seq kế tiếp và thêm tin nhắn. Phải gọi trong transaction: lệnh UPDATE giữ khóa dòng hội thoại tới khi commit.</summary>
    private async Task AppendAsync(Conversation conversation, Message message, CancellationToken ct)
    {
        await _context.Conversations.Where(c => c.Id == conversation.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastSeq, c => c.LastSeq + 1), ct);
        var seq = await _context.Conversations.Where(c => c.Id == conversation.Id).Select(c => c.LastSeq).FirstAsync(ct);
        message.Seq = seq;
        conversation.LastSeq = seq;
        conversation.LastMessageId = message.Id;
        conversation.LastMessageAt = message.CreatedAt;
        conversation.UpdatedAt = DateTime.UtcNow;
        _context.Messages.Add(message);
    }

    private async Task SaveWithSystemMessagesAsync(Conversation conversation, IReadOnlyList<string> notes, CancellationToken ct)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        foreach (var note in notes)
            await AppendAsync(conversation, SystemMessage(conversation, note), ct);
        await _context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static Message SystemMessage(Conversation conversation, string text) => new()
    {
        FamilyTreeId = conversation.FamilyTreeId,
        ConversationId = conversation.Id,
        Type = MessageType.System,
        Content = text
    };

    private static ConversationParticipant NewParticipant(Conversation conversation, Guid userId, ConversationParticipantRole role, long lastReadSeq = 0) => new()
    {
        FamilyTreeId = conversation.FamilyTreeId,
        ConversationId = conversation.Id,
        UserId = userId,
        Role = role,
        LastReadSeq = lastReadSeq
    };

    private static bool CanPost(MessagingActor actor, Conversation conversation) =>
        conversation.Type != ConversationType.FamilyGeneral ||
        conversation.PostingMode == ConversationPostingMode.Open ||
        actor.CanManage;

    private static bool CanPin(MessagingActor actor, Conversation conversation, ConversationParticipant me) => conversation.Type switch
    {
        ConversationType.FamilyGeneral => actor.CanManage,
        ConversationType.Group => me.Role >= ConversationParticipantRole.Admin || actor.CanManage,
        _ => true
    };

    private static bool CanModerate(MessagingActor actor, Conversation conversation) =>
        actor.CanManage && conversation.Type != ConversationType.Direct;

    private static void RequireGroupAdmin(Conversation conversation, ConversationParticipant me)
    {
        if (conversation.Type != ConversationType.Group) throw new MessagingException("Chỉ áp dụng cho nhóm trò chuyện.");
        if (me.Role < ConversationParticipantRole.Admin) throw new MessagingException("Chỉ quản trị nhóm được quản lý thành viên.", 403);
    }

    private async Task<MessageDto> PublishUpdatedAsync(MessagingActor actor, Conversation conversation, Guid messageId, CancellationToken ct)
    {
        var dto = (await LoadMessageDtosAsync(actor, [messageId], ct))[0];
        await BroadcastAsync(conversation, "MessageUpdated", new { conversationId = conversation.Id, message = dto }, ct);
        return dto;
    }

    private async Task BroadcastAsync(Conversation conversation, string eventName, object payload, CancellationToken ct)
    {
        if (conversation.Type == ConversationType.FamilyGeneral)
        {
            await _notifier.ToFamilyTreeAsync(conversation.FamilyTreeId, eventName, payload);
            return;
        }
        var userIds = await _context.ConversationParticipants.AsNoTracking()
            .Where(p => p.ConversationId == conversation.Id && p.LeftAt == null)
            .Select(p => p.UserId).ToListAsync(ct);
        await _notifier.ToUsersAsync(conversation.FamilyTreeId, userIds, eventName, payload);
    }

    private async Task NotifyConversationChangedAsync(Conversation conversation, IEnumerable<Guid>? extraUserIds, CancellationToken ct)
    {
        var userIds = await _context.ConversationParticipants.AsNoTracking()
            .Where(p => p.ConversationId == conversation.Id && p.LeftAt == null)
            .Select(p => p.UserId).ToListAsync(ct);
        if (extraUserIds != null) userIds.AddRange(extraUserIds);
        var payload = new { conversationId = conversation.Id };
        if (conversation.Type == ConversationType.FamilyGeneral)
            await _notifier.ToFamilyTreeAsync(conversation.FamilyTreeId, "ConversationChanged", payload);
        else
            await _notifier.ToUsersAsync(conversation.FamilyTreeId, userIds, "ConversationChanged", payload);
    }

    /// <summary>Thông báo quan trọng ở kênh chung -> tạo bản ghi chuông thông báo cho mọi thành viên (trừ người gửi và người đã tắt thông báo kênh).</summary>
    private async Task CreateAnnouncementNotificationsAsync(MessagingActor actor, Conversation conversation, Message message, CancellationToken ct)
    {
        var muted = await _context.ConversationParticipants.AsNoTracking()
            .Where(p => p.ConversationId == conversation.Id && p.IsMuted)
            .Select(p => p.UserId).ToListAsync(ct);
        var recipients = await ActiveMemberships(actor.FamilyTreeId)
            .Where(m => m.UserId != actor.UserId && !muted.Contains(m.UserId))
            .Select(m => m.UserId).Distinct().ToListAsync(ct);
        if (recipients.Count == 0) return;

        var senderName = await UserNameAsync(actor.UserId, ct);
        var attachmentCount = await _context.MessageAttachments.CountAsync(a => a.MessageId == message.Id, ct);
        var body = Snippet(message.Content, attachmentCount > 0, 300);
        var now = DateTime.UtcNow;
        _context.Notifications.AddRange(recipients.Select(userId => new Notification
        {
            FamilyTreeId = actor.FamilyTreeId,
            UserId = userId,
            Type = "messaging.announcement",
            Title = $"Thông báo dòng họ từ {senderName}",
            Body = body,
            Link = $"/messages/{conversation.Id}?seq={message.Seq}",
            SourceId = message.Id,
            CreatedAt = now
        }));
        await _context.SaveChangesAsync(ct);
        await _notifier.ToUsersAsync(actor.FamilyTreeId, recipients, "NotificationCreated", new { type = "messaging.announcement", sourceId = message.Id });
    }

    private async Task<List<ConversationSummaryDto>> BuildSummariesAsync(MessagingActor actor, IReadOnlyList<ParticipantRow> rows, CancellationToken ct)
    {
        var directIds = rows.Where(r => r.Conversation.Type == ConversationType.Direct).Select(r => r.Conversation.Id).ToList();
        var others = directIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : (await _context.ConversationParticipants.AsNoTracking()
                .Where(p => directIds.Contains(p.ConversationId) && p.UserId != actor.UserId)
                .Select(p => new { p.ConversationId, p.UserId }).ToListAsync(ct))
                .GroupBy(p => p.ConversationId).ToDictionary(g => g.Key, g => g.First().UserId);

        var lastIds = rows.Where(r => r.Conversation.LastMessageId.HasValue).Select(r => r.Conversation.LastMessageId!.Value).ToList();
        var lastMessages = lastIds.Count == 0
            ? []
            : await _context.Messages.AsNoTracking().Where(m => lastIds.Contains(m.Id))
                .Select(m => new { m.Id, m.Type, m.Content, m.SenderUserId, m.CreatedAt, m.RecalledAt, m.RemovedAt, HasAttachments = m.Attachments.Any() })
                .ToListAsync(ct);

        var people = await LoadPeopleAsync(actor.FamilyTreeId,
            others.Values.Concat(lastMessages.Where(m => m.SenderUserId.HasValue).Select(m => m.SenderUserId!.Value)), ct);

        return rows.Select(row =>
        {
            var c = row.Conversation;
            Guid? otherId = others.TryGetValue(c.Id, out var o) ? o : null;
            PersonDto? other = otherId.HasValue ? people.GetValueOrDefault(otherId.Value) : null;
            var last = lastMessages.FirstOrDefault(m => m.Id == c.LastMessageId);
            MessagePreviewDto? preview = null;
            if (last != null)
            {
                var text = last.RecalledAt != null ? "Tin nhắn đã được thu hồi"
                    : last.RemovedAt != null ? "Tin nhắn đã bị quản trị viên gỡ"
                    : Snippet(last.Content, last.HasAttachments, 120);
                var senderName = last.SenderUserId.HasValue ? people.GetValueOrDefault(last.SenderUserId.Value)?.FullName : null;
                preview = new MessagePreviewDto(last.Id, text, last.Type == MessageType.System ? null : senderName, last.SenderUserId, last.CreatedAt);
            }
            var name = c.Type == ConversationType.Direct ? other?.FullName ?? "Thành viên" : c.Name ?? "Nhóm trò chuyện";
            return new ConversationSummaryDto(
                c.Id,
                TypeName(c.Type),
                name,
                other?.AvatarUrl,
                otherId,
                c.GroupKind.ToString(),
                c.PostingMode.ToString(),
                preview,
                c.LastMessageAt ?? c.CreatedAt,
                c.LastSeq,
                row.Me.LastReadSeq,
                Math.Max(0, c.LastSeq - row.Me.LastReadSeq),
                row.Me.IsMuted,
                RoleName(row.Me.Role),
                row.Count,
                CanPost(actor, c));
        }).ToList();
    }

    private async Task<List<MessageDto>> LoadMessageDtosAsync(MessagingActor actor, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var messages = await _context.Messages.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Include(m => m.Attachments)
            .ToListAsync(ct);
        var replyIds = messages.Where(m => m.ReplyToMessageId.HasValue).Select(m => m.ReplyToMessageId!.Value).Distinct().ToList();
        var replies = replyIds.Count == 0
            ? []
            : await _context.Messages.AsNoTracking().Where(m => replyIds.Contains(m.Id))
                .Select(m => new { m.Id, m.Seq, m.SenderUserId, m.Content, m.RecalledAt, m.RemovedAt, HasAttachments = m.Attachments.Any() })
                .ToListAsync(ct);
        var people = await LoadPeopleAsync(actor.FamilyTreeId,
            messages.Where(m => m.SenderUserId.HasValue).Select(m => m.SenderUserId!.Value)
                .Concat(replies.Where(r => r.SenderUserId.HasValue).Select(r => r.SenderUserId!.Value)), ct);

        return messages.Select(m =>
        {
            var hidden = m.RecalledAt != null || m.RemovedAt != null;
            ReplyPreviewDto? reply = null;
            var r = m.ReplyToMessageId.HasValue ? replies.FirstOrDefault(x => x.Id == m.ReplyToMessageId) : null;
            if (r != null)
            {
                var text = r.RecalledAt != null ? "Tin nhắn đã được thu hồi"
                    : r.RemovedAt != null ? "Tin nhắn đã bị gỡ"
                    : Snippet(r.Content, r.HasAttachments, 160);
                reply = new ReplyPreviewDto(r.Id, r.Seq, r.SenderUserId, r.SenderUserId.HasValue ? people.GetValueOrDefault(r.SenderUserId.Value)?.FullName : null, text);
            }
            return new MessageDto(
                m.Id,
                m.ConversationId,
                m.Seq,
                m.Type == MessageType.System ? "system" : "text",
                m.SenderUserId.HasValue ? people.GetValueOrDefault(m.SenderUserId.Value) : null,
                hidden ? null : m.Content,
                hidden ? null : reply,
                m.ClientMessageId,
                m.IsImportant,
                m.CreatedAt,
                m.RecalledAt,
                m.RemovedAt,
                m.PinnedAt,
                hidden ? [] : m.Attachments.OrderBy(a => a.CreatedAt).Select(ToAttachmentDto).ToList());
        }).ToList();
    }

    private AttachmentDto ToAttachmentDto(MessageAttachment a) =>
        new(a.Id, a.Kind == MessageAttachmentKind.Image ? "image" : "file", a.FileName, a.ContentType, a.FileSize, _files.BuildUrl(a.FamilyTreeId, a));

    /// <summary>Thông tin người gửi kèm nhãn phụ (Đời, vai trò) trong ngữ cảnh dòng họ hiện tại.</summary>
    private async Task<Dictionary<Guid, PersonDto>> LoadPeopleAsync(Guid familyTreeId, IEnumerable<Guid> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        var result = new Dictionary<Guid, PersonDto>();
        if (ids.Count == 0) return result;

        var memberships = await _context.FamilyTreeMemberships.AsNoTracking()
            .Where(m => m.FamilyTreeId == familyTreeId && ids.Contains(m.UserId))
            .Select(m => new
            {
                m.UserId,
                m.User.FullName,
                m.User.AvatarUrl,
                UserActive = m.User.IsActive,
                m.Status,
                Generation = m.LinkedMember != null ? (int?)m.LinkedMember.GenerationLevel : null,
                MemberName = m.LinkedMember != null ? m.LinkedMember.FullName : null,
                RoleName = m.RoleGroup.Name
            })
            .ToListAsync(ct);
        foreach (var m in memberships)
        {
            var roleLabel = string.IsNullOrWhiteSpace(m.RoleName) || m.RoleName == DefaultMemberRoleName ? null : m.RoleName;
            result[m.UserId] = new PersonDto(m.UserId, m.FullName, m.AvatarUrl, m.Generation, m.MemberName, roleLabel,
                m.Status == MembershipStatus.Active && m.UserActive);
        }

        // Người đã rời dòng họ vẫn hiện tên trong lịch sử trò chuyện
        var missing = ids.Where(id => !result.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            var users = await _context.Users.AsNoTracking().Where(u => missing.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName, u.AvatarUrl }).ToListAsync(ct);
            foreach (var u in users)
                result[u.Id] = new PersonDto(u.Id, u.FullName, u.AvatarUrl, null, null, null, false);
        }
        foreach (var id in ids.Where(id => !result.ContainsKey(id)))
            result[id] = new PersonDto(id, "Người dùng đã xóa", null, null, null, null, false);
        return result;
    }

    private Task<string> UserNameAsync(Guid userId, CancellationToken ct) =>
        _context.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct)!;

    private static string Snippet(string? content, bool hasAttachments, int max)
    {
        if (string.IsNullOrWhiteSpace(content)) return hasAttachments ? "[Tệp đính kèm]" : string.Empty;
        var text = content.ReplaceLineEndings(" ").Trim();
        return text.Length <= max ? text : text[..max] + "…";
    }

    private static string? Trim(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= max ? text : text[..max];
    }

    private static string DirectKey(Guid a, Guid b)
    {
        var (first, second) = string.CompareOrdinal(a.ToString("N"), b.ToString("N")) <= 0 ? (a, b) : (b, a);
        return $"d:{first:N}:{second:N}";
    }

    private static string TypeName(ConversationType type) => type switch
    {
        ConversationType.FamilyGeneral => "general",
        ConversationType.Group => "group",
        _ => "direct"
    };

    private static string RoleName(ConversationParticipantRole role) => role.ToString().ToLowerInvariant();

    private static T ParseEnum<T>(string? value, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : fallback;
}
