namespace LacVietGenealogy.API.Services.Messaging;

/// <summary>Lỗi nghiệp vụ nhắn tin, controller trả về StatusCode kèm message.</summary>
public sealed class MessagingException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Người đang thao tác. CanManage = có quyền messaging.manage (quản trị gia phả).</summary>
public sealed record MessagingActor(Guid UserId, Guid FamilyTreeId, bool CanManage);

/// <summary>Thẻ người gửi: họ tên, ảnh, kèm nhãn phụ Đời / vai trò để phân biệt người trùng tên.</summary>
public sealed record PersonDto(Guid UserId, string FullName, string? AvatarUrl, int? Generation, string? MemberName, string? RoleLabel, bool IsActiveMember);

public sealed record MessagePreviewDto(Guid Id, string Text, string? SenderName, Guid? SenderUserId, DateTime CreatedAt);

public sealed record ConversationSummaryDto(
    Guid Id,
    string Type,
    string Name,
    string? AvatarUrl,
    Guid? OtherUserId,
    string GroupKind,
    string PostingMode,
    MessagePreviewDto? LastMessage,
    DateTime SortAt,
    long LastSeq,
    long LastReadSeq,
    long UnreadCount,
    bool IsMuted,
    string MyRole,
    int ParticipantCount,
    bool CanPost);

public sealed record ParticipantDto(PersonDto Person, string Role, DateTime JoinedAt);

public sealed record ConversationDetailDto(
    ConversationSummaryDto Summary,
    string? Description,
    Guid? BranchRootMemberId,
    Guid? FamilyEventId,
    IReadOnlyList<ParticipantDto> Participants,
    IReadOnlyList<MessageDto> PinnedMessages,
    bool CanManageMembers,
    bool CanEditInfo,
    bool CanPin,
    bool CanModerate,
    bool CanMarkImportant,
    bool CanLeave);

public sealed record AttachmentDto(Guid Id, string Kind, string FileName, string ContentType, long FileSize, string Url);

public sealed record ReplyPreviewDto(Guid Id, long Seq, Guid? SenderUserId, string? SenderName, string Text);

public sealed record MessageDto(
    Guid Id,
    Guid ConversationId,
    long Seq,
    string Type,
    PersonDto? Sender,
    string? Content,
    ReplyPreviewDto? ReplyTo,
    string? ClientMessageId,
    bool IsImportant,
    DateTime CreatedAt,
    DateTime? RecalledAt,
    DateTime? RemovedAt,
    DateTime? PinnedAt,
    IReadOnlyList<AttachmentDto> Attachments);

public sealed record MessagePageDto(IReadOnlyList<MessageDto> Items, bool HasMore);

public sealed record MediaItemDto(AttachmentDto Attachment, Guid MessageId, long Seq, string? SenderName, DateTime CreatedAt);

public sealed class SendMessageInput
{
    public string? Content { get; set; }
    public Guid? ReplyToMessageId { get; set; }
    public string? ClientMessageId { get; set; }
    public bool IsImportant { get; set; }
}

public sealed class CreateGroupInput
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? GroupKind { get; set; }
    public Guid? BranchRootMemberId { get; set; }
    public Guid? FamilyEventId { get; set; }
    public List<Guid> UserIds { get; set; } = new();
}

public sealed class UpdateConversationInput
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? PostingMode { get; set; }
}
