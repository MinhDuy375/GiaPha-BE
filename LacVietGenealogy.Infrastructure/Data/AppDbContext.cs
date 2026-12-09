using Microsoft.EntityFrameworkCore;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;

namespace LacVietGenealogy.Infrastructure.Data;

public class AppDbContext : DbContext
{
    private readonly ICurrentFamilyTreeService _currentFamilyTreeService;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentFamilyTreeService currentFamilyTreeService)
        : base(options)
    {
        _currentFamilyTreeService = currentFamilyTreeService;
    }

    // ── DbSets ──────────────────────────────────────────────────────────────
    public DbSet<User> Users => Set<User>();
    public DbSet<SystemModule> SystemModules => Set<SystemModule>();
    public DbSet<SystemMenu> SystemMenus => Set<SystemMenu>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RoleGroup> RoleGroups => Set<RoleGroup>();
    public DbSet<RoleGroupPermission> RoleGroupPermissions => Set<RoleGroupPermission>();
    public DbSet<FamilyTree> FamilyTrees => Set<FamilyTree>();
    public DbSet<FamilyTreeMembership> FamilyTreeMemberships => Set<FamilyTreeMembership>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<ParentChildRelationship> ParentChildRelationships => Set<ParentChildRelationship>();
    public DbSet<SpouseRelationship> SpouseRelationships => Set<SpouseRelationship>();
    public DbSet<FamilyEvent> FamilyEvents => Set<FamilyEvent>();
    public DbSet<GalleryImage> GalleryImages => Set<GalleryImage>();
    public DbSet<GalleryAlbum> GalleryAlbums => Set<GalleryAlbum>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<MasterData> MasterData => Set<MasterData>();
    public DbSet<DeceasedProfile> DeceasedProfiles => Set<DeceasedProfile>();
    public DbSet<AncestralHall> AncestralHalls => Set<AncestralHall>();
    public DbSet<AncestralHallHistory> AncestralHallHistories => Set<AncestralHallHistory>();
    public DbSet<FamilyHistoryEntry> FamilyHistoryEntries => Set<FamilyHistoryEntry>();
    public DbSet<FamilyHistoryImage> FamilyHistoryImages => Set<FamilyHistoryImage>();
    public DbSet<FamilyDocument> FamilyDocuments => Set<FamilyDocument>();
    public DbSet<MemberCareer> MemberCareers => Set<MemberCareer>();
    public DbSet<MemberSocialLink> MemberSocialLinks => Set<MemberSocialLink>();
    public DbSet<Fund> Funds => Set<Fund>();
    public DbSet<FinancialTransaction> FinancialTransactions => Set<FinancialTransaction>();
    public DbSet<FinancialAttachment> FinancialAttachments => Set<FinancialAttachment>();
    public DbSet<ContributionCampaign> ContributionCampaigns => Set<ContributionCampaign>();
    public DbSet<ContributionPledge> ContributionPledges => Set<ContributionPledge>();
    public DbSet<FinancialPeriodClose> FinancialPeriodCloses => Set<FinancialPeriodClose>();
    public DbSet<FinancialCodeSequence> FinancialCodeSequences => Set<FinancialCodeSequence>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationParticipant> ConversationParticipants => Set<ConversationParticipant>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();
    public DbSet<MessageHiddenForUser> MessageHiddenForUsers => Set<MessageHiddenForUser>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ── RoleGroupPermission (composite PK) ────────────────────────────────
        modelBuilder.Entity<RoleGroupPermission>()
            .HasKey(rp => new { rp.RoleGroupId, rp.PermissionId });

        modelBuilder.Entity<RoleGroupPermission>()
            .HasOne(rp => rp.RoleGroup)
            .WithMany(rg => rg.RoleGroupPermissions)
            .HasForeignKey(rp => rp.RoleGroupId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RoleGroupPermission>()
            .HasOne(rp => rp.Permission)
            .WithMany(p => p.RoleGroupPermissions)
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        // ── SystemMenu & SystemModule ─────────────────────────────────────────
        modelBuilder.Entity<SystemMenu>()
            .HasOne(m => m.Module)
            .WithMany(md => md.Menus)
            .HasForeignKey(m => m.ModuleId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SystemMenu>()
            .HasOne(m => m.Parent)
            .WithMany(m => m.Children)
            .HasForeignKey(m => m.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Permission>()
            .HasOne(p => p.Menu)
            .WithMany(m => m.Permissions)
            .HasForeignKey(p => p.MenuId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<User>()
            .Property(user => user.SystemRole)
            .HasMaxLength(30);
        modelBuilder.Entity<User>()
            .Property(user => user.PhoneNumber)
            .HasMaxLength(20);
        modelBuilder.Entity<User>()
            .Property(user => user.AvatarUrl)
            .HasMaxLength(500);
        modelBuilder.Entity<User>()
            .Property(user => user.ThemePreference)
            .HasMaxLength(30);

        modelBuilder.Entity<MasterData>(entity =>
        {
            entity.ToTable("master_data");
            entity.HasCharSet("utf8mb4").UseCollation("utf8mb4_unicode_ci");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id").HasColumnType("bigint unsigned").ValueGeneratedOnAdd();
            entity.Property(item => item.DataKey).HasColumnName("DataKey").HasColumnType("varchar(10)").HasMaxLength(10).IsRequired();
            entity.Property(item => item.TypeName).HasColumnName("TypeName").HasColumnType("varchar(30)").HasMaxLength(30).IsRequired();
            entity.Property(item => item.Name).HasColumnName("Name").HasColumnType("varchar(30)").HasMaxLength(30).IsRequired();
            entity.Property(item => item.DataValue).HasColumnName("DataValue").HasColumnType("varchar(30)").HasMaxLength(30).IsRequired();
            entity.Property(item => item.DataDescription).HasColumnName("DataDescription").HasColumnType("varchar(191)").HasMaxLength(191);
            entity.Property(item => item.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp");
            entity.Property(item => item.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp");
            entity.Property(item => item.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp");
            entity.HasIndex(item => new { item.DataKey, item.DataValue });
            entity.HasIndex(item => new { item.DataKey, item.TypeName });
        });

        modelBuilder.Entity<DeceasedProfile>(entity =>
        {
            entity.ToTable("deceased_profiles");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.GraveType).HasMaxLength(100);
            entity.Property(item => item.GraveStatus).HasMaxLength(100);
            entity.Property(item => item.Material).HasMaxLength(100);
            entity.Property(item => item.Orientation).HasMaxLength(100);
            entity.Property(item => item.CemeteryName).HasMaxLength(255);
            entity.Property(item => item.CemeteryArea).HasMaxLength(100);
            entity.Property(item => item.RowName).HasMaxLength(100);
            entity.Property(item => item.LotName).HasMaxLength(100);
            entity.Property(item => item.GraveNumber).HasMaxLength(100);
            entity.Property(item => item.LocationName).HasMaxLength(255);
            entity.Property(item => item.IncenseContactName).HasMaxLength(255);
            entity.Property(item => item.IncenseContactPhone).HasMaxLength(50);
            entity.Property(item => item.UpdatedByName).HasMaxLength(255);
            entity.Property(item => item.LengthMeters).HasPrecision(8, 2);
            entity.Property(item => item.WidthMeters).HasPrecision(8, 2);
            entity.Property(item => item.HeightMeters).HasPrecision(8, 2);
            entity.Property(item => item.Latitude).HasPrecision(10, 7);
            entity.Property(item => item.Longitude).HasPrecision(10, 7);
            entity.HasIndex(item => item.MemberId).IsUnique();
            entity.HasIndex(item => new { item.FamilyTreeId, item.DeletedAt });
            entity.HasOne(item => item.Member)
                .WithOne()
                .HasForeignKey<DeceasedProfile>(item => item.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ── RoleGroup ────────────────────────────────────────────────────────
        modelBuilder.Entity<RoleGroup>()
            .HasOne(rg => rg.FamilyTree)
            .WithMany()
            .HasForeignKey(rg => rg.FamilyTreeId)
            .OnDelete(DeleteBehavior.Cascade);

        // ── FamilyTree ───────────────────────────────────────────────────────
        modelBuilder.Entity<FamilyTree>()
            .HasOne(ft => ft.Owner)
            .WithMany()
            .HasForeignKey(ft => ft.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FamilyTree>()
            .Property(ft => ft.DeathAnniversary)
            .HasMaxLength(100);

        modelBuilder.Entity<FamilyTree>()
            .Property(ft => ft.Origin)
            .HasMaxLength(255);

        modelBuilder.Entity<FamilyTree>()
            .Property(ft => ft.Address)
            .HasMaxLength(255);

        modelBuilder.Entity<FamilyTree>()
            .Property(ft => ft.Ethnicity)
            .HasMaxLength(100);

        modelBuilder.Entity<FamilyTree>()
            .Property(ft => ft.GenealogyFounder)
            .HasMaxLength(255);

        // ── FamilyTreeMembership ─────────────────────────────────────────────
        modelBuilder.Entity<FamilyTreeMembership>()
            .HasIndex(m => new { m.UserId, m.FamilyTreeId })
            .IsUnique(); // 1 user chỉ có 1 membership / 1 dòng họ

        modelBuilder.Entity<FamilyTreeMembership>()
            .HasOne(m => m.User)
            .WithMany(u => u.Memberships)
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FamilyTreeMembership>()
            .HasOne(m => m.FamilyTree)
            .WithMany()
            .HasForeignKey(m => m.FamilyTreeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FamilyTreeMembership>()
            .HasOne(m => m.RoleGroup)
            .WithMany(rg => rg.Memberships)
            .HasForeignKey(m => m.RoleGroupId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FamilyTreeMembership>()
            .HasOne(m => m.LinkedMember)
            .WithMany()
            .HasForeignKey(m => m.LinkedMemberId)
            .OnDelete(DeleteBehavior.SetNull);

        // ── ChatConversation & ChatMessage ───────────────────────────────────
        modelBuilder.Entity<ChatConversation>()
            .HasOne(c => c.User)
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ChatConversation>()
            .HasOne(c => c.FamilyTree)
            .WithMany()
            .HasForeignKey(c => c.FamilyTreeId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<ChatMessage>()
            .HasOne(m => m.Conversation)
            .WithMany(c => c.Messages)
            .HasForeignKey(m => m.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        // ── RefreshToken ─────────────────────────────────────────────────────
        modelBuilder.Entity<RefreshToken>()
            .HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // ── Member ───────────────────────────────────────────────────────────
        modelBuilder.Entity<Member>()
            .HasOne(m => m.FamilyTree)
            .WithMany(ft => ft.Members)
            .HasForeignKey(m => m.FamilyTreeId)
            .OnDelete(DeleteBehavior.Restrict);

        // ── ParentChildRelationship ──────────────────────────────────────────
        modelBuilder.Entity<ParentChildRelationship>()
            .HasOne(pc => pc.Parent)
            .WithMany(m => m.ParentEdges)
            .HasForeignKey(pc => pc.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ParentChildRelationship>()
            .HasOne(pc => pc.Child)
            .WithMany(m => m.ChildEdges)
            .HasForeignKey(pc => pc.ChildId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ParentChildRelationship>()
            .HasOne(pc => pc.FamilyTree)
            .WithMany()
            .HasForeignKey(pc => pc.FamilyTreeId)
            .OnDelete(DeleteBehavior.Restrict);

        // ── SpouseRelationship ───────────────────────────────────────────────
        modelBuilder.Entity<SpouseRelationship>()
            .HasOne(s => s.Husband)
            .WithMany(m => m.HusbandEdges)
            .HasForeignKey(s => s.HusbandId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FamilyEvent>()
            .HasOne(e => e.FamilyTree)
            .WithMany()
            .HasForeignKey(e => e.FamilyTreeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FamilyEvent>()
            .HasOne(e => e.Member)
            .WithMany()
            .HasForeignKey(e => e.MemberId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<SpouseRelationship>()
            .HasOne(s => s.Wife)
            .WithMany(m => m.WifeEdges)
            .HasForeignKey(s => s.WifeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<SpouseRelationship>()
            .HasOne(s => s.FamilyTree)
            .WithMany()
            .HasForeignKey(s => s.FamilyTreeId)
            .OnDelete(DeleteBehavior.Restrict);

        // ── Global Query Filters (Bảo mật multi-tenant) ─────────────────────
        modelBuilder.Entity<Member>()
            .HasQueryFilter(m => m.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);

        modelBuilder.Entity<ParentChildRelationship>()
            .HasQueryFilter(pc => pc.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);

        modelBuilder.Entity<SpouseRelationship>()
            .HasQueryFilter(s => s.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);

        modelBuilder.Entity<RoleGroup>()
            .HasQueryFilter(rg => rg.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);

        modelBuilder.Entity<FamilyEvent>()
            .HasQueryFilter(e => e.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);

        modelBuilder.Entity<GalleryImage>()
            .HasOne(image => image.FamilyTree)
            .WithMany()
            .HasForeignKey(image => image.FamilyTreeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<GalleryImage>()
            .HasOne(image => image.Member)
            .WithMany()
            .HasForeignKey(image => image.MemberId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<GalleryImage>()
            .HasOne(image => image.Event)
            .WithMany()
            .HasForeignKey(image => image.EventId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<GalleryImage>()
            .HasOne(image => image.AncestralHall)
            .WithMany()
            .HasForeignKey(image => image.AncestralHallId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<FamilyEvent>()
            .Property(e => e.Location)
            .HasMaxLength(500);

        modelBuilder.Entity<GalleryImage>()
            .HasQueryFilter(image => image.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);

        modelBuilder.Entity<GalleryAlbum>(entity =>
        {
            entity.HasIndex(album => album.FamilyTreeId);
            entity.Property(album => album.Name).HasMaxLength(255).IsRequired();
            entity.Property(album => album.Description).HasMaxLength(1000);
            entity.HasOne(album => album.FamilyTree).WithMany().HasForeignKey(album => album.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            // Xóa bộ ảnh thì ảnh bên trong trở thành ảnh lẻ, không bị xóa.
            entity.HasMany(album => album.Images).WithOne(image => image.Album).HasForeignKey(image => image.AlbumId).OnDelete(DeleteBehavior.SetNull);
            entity.HasQueryFilter(album => album.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<AncestralHall>(entity =>
        {
            entity.HasIndex(hall => hall.FamilyTreeId);
            entity.Property(hall => hall.Name).HasMaxLength(255).IsRequired();
            entity.Property(hall => hall.Address).HasMaxLength(500);
            entity.Property(hall => hall.MapUrl).HasMaxLength(2048);
            entity.Property(hall => hall.ManagerName).HasMaxLength(255);
            entity.Property(hall => hall.Distinction).HasMaxLength(500);
            entity.HasOne(hall => hall.ManagerMember)
                .WithMany()
                .HasForeignKey(hall => hall.ManagerMemberId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<FamilyTree>()
                .WithMany()
                .HasForeignKey(hall => hall.FamilyTreeId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(hall => hall.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<AncestralHallHistory>(entity =>
        {
            entity.HasIndex(history => new { history.AncestralHallId, history.Year });
            entity.Property(history => history.WorkDescription).HasMaxLength(2000).IsRequired();
            entity.Property(history => history.FundingSource).HasMaxLength(500);
            entity.Property(history => history.ResponsiblePerson).HasMaxLength(255);
            entity.HasOne(history => history.AncestralHall)
                .WithMany(hall => hall.Histories)
                .HasForeignKey(history => history.AncestralHallId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(history => history.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FamilyHistoryEntry>(entity =>
        {
            entity.HasIndex(item => new { item.FamilyTreeId, item.SortOrder });
            entity.Property(item => item.Title).HasMaxLength(255);
            entity.Property(item => item.Content).IsRequired();
            entity.Property(item => item.Location).HasMaxLength(500);
            entity.Property(item => item.CreatedByName).HasMaxLength(255);
            entity.Property(item => item.UpdatedByName).HasMaxLength(255);
            entity.HasOne<FamilyTree>()
                .WithMany()
                .HasForeignKey(item => item.FamilyTreeId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FamilyHistoryImage>(entity =>
        {
            entity.HasIndex(image => new { image.EntryId, image.SortOrder });
            entity.Property(image => image.FileUrl).HasMaxLength(500);
            entity.Property(image => image.FileName).HasMaxLength(255);
            entity.HasOne(image => image.Entry)
                .WithMany(item => item.Images)
                .HasForeignKey(image => image.EntryId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(image => image.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<Member>(entity =>
        {
            entity.Property(member => member.Nickname).HasMaxLength(255);
            entity.Property(member => member.Email).HasMaxLength(255);
            entity.Property(member => member.Hometown).HasMaxLength(500);
        });

        modelBuilder.Entity<MemberCareer>(entity =>
        {
            entity.HasIndex(item => new { item.FamilyTreeId, item.MemberId });
            entity.Property(item => item.Title).HasMaxLength(255).IsRequired();
            entity.Property(item => item.Organization).HasMaxLength(255);
            entity.Property(item => item.Type).HasMaxLength(30).HasDefaultValue("work");
            entity.HasOne(item => item.Member).WithMany().HasForeignKey(item => item.MemberId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<MemberSocialLink>(entity =>
        {
            entity.HasIndex(item => new { item.FamilyTreeId, item.MemberId });
            entity.Property(item => item.Platform).HasMaxLength(30).IsRequired();
            entity.Property(item => item.Url).HasMaxLength(1000).IsRequired();
            entity.HasOne(item => item.Member).WithMany().HasForeignKey(item => item.MemberId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FamilyDocument>(entity =>
        {
            entity.HasIndex(item => item.FamilyTreeId);
            entity.Property(item => item.Title).HasMaxLength(255).IsRequired();
            entity.Property(item => item.StoredFileName).HasMaxLength(255);
            entity.Property(item => item.FileName).HasMaxLength(255);
            entity.Property(item => item.ContentType).HasMaxLength(255);
            entity.Property(item => item.ExternalUrl).HasMaxLength(2048);
            entity.Property(item => item.CreatedByName).HasMaxLength(255);
            entity.HasOne<FamilyTree>()
                .WithMany()
                .HasForeignKey(item => item.FamilyTreeId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        ConfigureFinance(modelBuilder);
        ConfigureMessaging(modelBuilder);
    }

    // ── Nhắn tin nội bộ dòng họ ──────────────────────────────────────────────
    private void ConfigureMessaging(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.ToTable("msg_conversations");
            entity.HasIndex(item => new { item.FamilyTreeId, item.UniqueKey }).IsUnique();
            entity.HasIndex(item => new { item.FamilyTreeId, item.LastMessageAt });
            entity.Property(item => item.Name).HasMaxLength(150);
            entity.Property(item => item.Description).HasMaxLength(1000);
            entity.Property(item => item.UniqueKey).HasMaxLength(100);
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Member>().WithMany().HasForeignKey(item => item.BranchRootMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<FamilyEvent>().WithMany().HasForeignKey(item => item.FamilyEventId).OnDelete(DeleteBehavior.SetNull);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<ConversationParticipant>(entity =>
        {
            entity.ToTable("msg_participants");
            entity.HasIndex(item => new { item.ConversationId, item.UserId }).IsUnique();
            entity.HasIndex(item => new { item.FamilyTreeId, item.UserId });
            entity.HasOne(item => item.Conversation).WithMany(conversation => conversation.Participants).HasForeignKey(item => item.ConversationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<Message>(entity =>
        {
            entity.ToTable("msg_messages");
            entity.HasIndex(item => new { item.ConversationId, item.Seq }).IsUnique();
            entity.HasIndex(item => new { item.SenderUserId, item.ClientMessageId });
            entity.HasIndex(item => new { item.ConversationId, item.PinnedAt });
            entity.Property(item => item.Content).HasMaxLength(4000);
            entity.Property(item => item.ClientMessageId).HasMaxLength(64);
            entity.HasOne(item => item.Conversation).WithMany().HasForeignKey(item => item.ConversationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Sender).WithMany().HasForeignKey(item => item.SenderUserId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(item => item.ReplyToMessage).WithMany().HasForeignKey(item => item.ReplyToMessageId).OnDelete(DeleteBehavior.SetNull);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<MessageAttachment>(entity =>
        {
            entity.ToTable("msg_attachments");
            entity.HasIndex(item => item.MessageId);
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.StoredFileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.ContentType).HasMaxLength(255);
            entity.HasOne(item => item.Message).WithMany(message => message.Attachments).HasForeignKey(item => item.MessageId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<MessageHiddenForUser>(entity =>
        {
            entity.ToTable("msg_hidden_for_users");
            entity.HasIndex(item => new { item.MessageId, item.UserId }).IsUnique();
            entity.HasOne(item => item.Message).WithMany().HasForeignKey(item => item.MessageId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasIndex(item => new { item.FamilyTreeId, item.UserId, item.ReadAt });
            entity.Property(item => item.Type).HasMaxLength(50).IsRequired();
            entity.Property(item => item.Title).HasMaxLength(255).IsRequired();
            entity.Property(item => item.Body).HasMaxLength(1000);
            entity.Property(item => item.Link).HasMaxLength(500);
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });
    }

    // ── Tài chính dòng họ ────────────────────────────────────────────────────
    private void ConfigureFinance(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Fund>(entity =>
        {
            entity.ToTable("finance_funds");
            entity.HasIndex(item => item.FamilyTreeId);
            entity.Property(item => item.Name).HasMaxLength(255).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(1000);
            entity.Property(item => item.CreatedByName).HasMaxLength(255);
            entity.Property(item => item.UpdatedByName).HasMaxLength(255);
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FinancialTransaction>(entity =>
        {
            entity.ToTable("finance_transactions");
            entity.HasIndex(item => new { item.FamilyTreeId, item.Code }).IsUnique();
            entity.HasIndex(item => new { item.FamilyTreeId, item.FundId, item.TransactionDate });
            entity.HasIndex(item => new { item.FamilyTreeId, item.Type, item.Status });
            entity.Property(item => item.Code).HasMaxLength(30).IsRequired();
            entity.Property(item => item.LunarDate).HasMaxLength(50);
            entity.Property(item => item.Category).HasMaxLength(30).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(2000);
            entity.Property(item => item.CounterpartyName).HasMaxLength(255);
            entity.Property(item => item.CounterpartyAddress).HasMaxLength(500);
            entity.Property(item => item.RejectReason).HasMaxLength(1000);
            entity.Property(item => item.CancelReason).HasMaxLength(1000);
            entity.Property(item => item.CreatedByName).HasMaxLength(255);
            entity.Property(item => item.UpdatedByName).HasMaxLength(255);
            entity.Property(item => item.ApprovedByName).HasMaxLength(255);
            entity.Property(item => item.CancelledByName).HasMaxLength(255);
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Fund).WithMany().HasForeignKey(item => item.FundId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Member).WithMany().HasForeignKey(item => item.MemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(item => item.FamilyEvent).WithMany().HasForeignKey(item => item.FamilyEventId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(item => item.AncestralHall).WithMany().HasForeignKey(item => item.AncestralHallId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(item => item.DeceasedProfile).WithMany().HasForeignKey(item => item.DeceasedProfileId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(item => item.Campaign).WithMany().HasForeignKey(item => item.CampaignId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Pledge).WithMany().HasForeignKey(item => item.PledgeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.AdjustsTransaction).WithMany().HasForeignKey(item => item.AdjustsTransactionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FinancialAttachment>(entity =>
        {
            entity.ToTable("finance_attachments");
            entity.HasIndex(item => item.TransactionId);
            entity.Property(item => item.StoredFileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.ContentType).HasMaxLength(255);
            entity.Property(item => item.CreatedByName).HasMaxLength(255);
            entity.HasOne(item => item.Transaction).WithMany(tx => tx.Attachments).HasForeignKey(item => item.TransactionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<ContributionCampaign>(entity =>
        {
            entity.ToTable("finance_campaigns");
            entity.HasIndex(item => item.FamilyTreeId);
            entity.Property(item => item.Name).HasMaxLength(255).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(2000);
            entity.Property(item => item.CreatedByName).HasMaxLength(255);
            entity.Property(item => item.UpdatedByName).HasMaxLength(255);
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Fund).WithMany().HasForeignKey(item => item.FundId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.BranchRootMember).WithMany().HasForeignKey(item => item.BranchRootMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<ContributionPledge>(entity =>
        {
            entity.ToTable("finance_pledges");
            entity.HasIndex(item => new { item.CampaignId, item.MemberId }).IsUnique();
            entity.Property(item => item.Note).HasMaxLength(1000);
            entity.Property(item => item.UpdatedByName).HasMaxLength(255);
            entity.HasOne(item => item.Campaign).WithMany(campaign => campaign.Pledges).HasForeignKey(item => item.CampaignId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Member).WithMany().HasForeignKey(item => item.MemberId).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FinancialPeriodClose>(entity =>
        {
            entity.ToTable("finance_period_closes");
            entity.HasIndex(item => new { item.FamilyTreeId, item.CloseDate });
            entity.Property(item => item.Note).HasMaxLength(1000);
            entity.Property(item => item.BalanceSnapshot).HasColumnType("longtext").IsRequired();
            entity.Property(item => item.ClosedByName).HasMaxLength(255);
            entity.Property(item => item.ReopenedByName).HasMaxLength(255);
            entity.Property(item => item.ReopenReason).HasMaxLength(1000);
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });

        modelBuilder.Entity<FinancialCodeSequence>(entity =>
        {
            entity.ToTable("finance_code_sequences");
            entity.HasIndex(item => new { item.FamilyTreeId, item.Prefix, item.Year }).IsUnique();
            entity.Property(item => item.Prefix).HasMaxLength(10).IsRequired();
            entity.HasOne<FamilyTree>().WithMany().HasForeignKey(item => item.FamilyTreeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(item => item.FamilyTreeId == _currentFamilyTreeService.FamilyTreeId);
        });
    }
}
