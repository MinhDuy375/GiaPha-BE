namespace LacVietGenealogy.Core.Entities;

// ── Phân hệ Nhắn tin & Trao đổi nội bộ dòng họ ──────────────────────────────
// Lưu ý: ChatConversation / ChatMessage là của trợ lý AI, không liên quan tới phân hệ này.

public enum ConversationType { FamilyGeneral = 0, Group = 1, Direct = 2 }

public enum ConversationGroupKind { Custom = 0, Branch = 1, Event = 2 }

public enum ConversationPostingMode { Open = 0, AdminsOnly = 1 }

public enum ConversationParticipantRole { Member = 0, Admin = 1, Owner = 2 }

public enum MessageType { Text = 0, System = 1 }

public enum MessageAttachmentKind { Image = 0, File = 1 }

public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }

    public ConversationType Type { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public ConversationGroupKind GroupKind { get; set; } = ConversationGroupKind.Custom;
    public Guid? BranchRootMemberId { get; set; }
    public Guid? FamilyEventId { get; set; }
    public ConversationPostingMode PostingMode { get; set; } = ConversationPostingMode.Open;

    // "general" cho kênh chung, "d:{userA}:{userB}" (sắp xếp tăng dần) cho chat 1–1, null cho nhóm.
    // Unique theo dòng họ để không tạo trùng kênh chung / hội thoại 1–1.
    public string? UniqueKey { get; set; }

    public Guid? CreatedByUserId { get; set; }

    // Số thứ tự tin nhắn cuối cùng (Message.Seq). Số chưa đọc = LastSeq - Participant.LastReadSeq.
    public long LastSeq { get; set; }
    public Guid? LastMessageId { get; set; }
    public DateTime? LastMessageAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ConversationParticipant> Participants { get; set; } = new List<ConversationParticipant>();
}

public class ConversationParticipant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }

    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public ConversationParticipantRole Role { get; set; } = ConversationParticipantRole.Member;
    public long LastReadSeq { get; set; }
    public bool IsMuted { get; set; }

    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    // Khác null = đã rời / bị mời ra khỏi nhóm
    public DateTime? LeftAt { get; set; }
}

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }

    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public long Seq { get; set; }
    public MessageType Type { get; set; } = MessageType.Text;

    public Guid? SenderUserId { get; set; }
    public User? Sender { get; set; }

    public string? Content { get; set; }

    public Guid? ReplyToMessageId { get; set; }
    public Message? ReplyToMessage { get; set; }

    // Do client sinh ra để gửi lại an toàn (không tạo trùng tin khi mạng chập chờn)
    public string? ClientMessageId { get; set; }

    // Thông báo quan trọng ở kênh chung -> tạo bản ghi trên chuông thông báo
    public bool IsImportant { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RecalledAt { get; set; }
    public DateTime? RemovedAt { get; set; }
    public Guid? RemovedByUserId { get; set; }
    public DateTime? PinnedAt { get; set; }
    public Guid? PinnedByUserId { get; set; }

    public ICollection<MessageAttachment> Attachments { get; set; } = new List<MessageAttachment>();
}

public class MessageAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }

    public Guid MessageId { get; set; }
    public Message Message { get; set; } = null!;

    public MessageAttachmentKind Kind { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long FileSize { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// "Xóa ở phía tôi": tin nhắn bị ẩn với riêng một người
public class MessageHiddenForUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid MessageId { get; set; }
    public Message Message { get; set; } = null!;
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Thông báo dùng chung của ứng dụng (chuông thông báo)
public class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Body { get; set; }
    public string? Link { get; set; }
    public Guid? SourceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}
