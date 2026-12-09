using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LacVietGenealogy.Infrastructure.Data;

public class DbSeeder
{
    private readonly AppDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IConfiguration _configuration;

    public DbSeeder(AppDbContext context, IPasswordHasher passwordHasher, IConfiguration configuration)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
    }

    public async Task SeedAsync()
    {
        await _context.Database.MigrateAsync();

        // 1. Seed System Modules
        var moduleMemberId = Guid.Parse("A0000000-0000-0000-0000-000000000001");
        var moduleTreeId = Guid.Parse("A0000000-0000-0000-0000-000000000002");
        var moduleSystemId = Guid.Parse("A0000000-0000-0000-0000-000000000003");
        var moduleMemorialId = Guid.Parse("A0000000-0000-0000-0000-000000000004");
        var moduleAncestralHallId = Guid.Parse("A0000000-0000-0000-0000-000000000005");
        var moduleFinanceId = Guid.Parse("A0000000-0000-0000-0000-000000000006");
        var moduleMessagingId = Guid.Parse("A0000000-0000-0000-0000-000000000007");

        var modules = new List<SystemModule>
        {
            new() { Id = moduleMemberId, Name = "Quản lý thành viên", Alias = "member" },
            new() { Id = moduleTreeId, Name = "Cây gia phả", Alias = "tree" },
            new() { Id = moduleSystemId, Name = "Hệ thống", Alias = "system" },
            new() { Id = moduleMemorialId, Name = "Người đã mất & Mộ phần", Alias = "memorial" },
            new() { Id = moduleAncestralHallId, Name = "Nhà thờ họ", Alias = "ancestral_hall" },
            new() { Id = moduleFinanceId, Name = "Tài chính dòng họ", Alias = "finance" },
            new() { Id = moduleMessagingId, Name = "Trao đổi nội bộ", Alias = "messaging" }
        };

        foreach (var m in modules)
        {
            if (!await _context.SystemModules.AnyAsync(x => x.Id == m.Id))
                await _context.SystemModules.AddAsync(m);
        }

        // 3. Seed System Menus
        var menuGiaPhaId = Guid.Parse("C0000000-0000-0000-0000-000000000001");
        var menuThanhVienId = Guid.Parse("C0000000-0000-0000-0000-000000000002");
        var menuTuongNhoId = Guid.Parse("C0000000-0000-0000-0000-000000000003");
        var menuQuanTriId = Guid.Parse("C0000000-0000-0000-0000-000000000004");
        var menuTaiChinhId = Guid.Parse("C0000000-0000-0000-0000-000000000005");
        var menuTraoDoiId = Guid.Parse("C0000000-0000-0000-0000-000000000006");

        var menuMemberListId = Guid.Parse("B0000000-0000-0000-0000-000000000001");
        var menuTreeViewId = Guid.Parse("B0000000-0000-0000-0000-000000000002");
        var menuRoleGroupId = Guid.Parse("B0000000-0000-0000-0000-000000000003");
        var menuMembershipId = Guid.Parse("B0000000-0000-0000-0000-000000000004");
        var menuEventId = Guid.Parse("B0000000-0000-0000-0000-000000000005");
        var menuKinshipId = Guid.Parse("B0000000-0000-0000-0000-000000000006");
        var menuGalleryId = Guid.Parse("B0000000-0000-0000-0000-000000000007");
        var menuRelationshipId = Guid.Parse("B0000000-0000-0000-0000-000000000008");
        var menuStatisticsId = Guid.Parse("B0000000-0000-0000-0000-000000000009");
        var menuUserManageId = Guid.Parse("B0000000-0000-0000-0000-000000000010");
        var menuImportExportId = Guid.Parse("B0000000-0000-0000-0000-000000000011");
        var menuFamilyInformationId = Guid.Parse("B0000000-0000-0000-0000-000000000012");
        var menuDeceasedProfileId = Guid.Parse("B0000000-0000-0000-0000-000000000013");
        var menuAncestralHallId = Guid.Parse("B0000000-0000-0000-0000-000000000014");
        var menuTreeBuilderId = Guid.Parse("B0000000-0000-0000-0000-000000000015");
        var menuFamilyHistoryId = Guid.Parse("B0000000-0000-0000-0000-000000000016");
        var menuFamilyDocumentId = Guid.Parse("B0000000-0000-0000-0000-000000000017");
        var menuFinanceFundId = Guid.Parse("B0000000-0000-0000-0000-000000000018");
        var menuFinanceCampaignId = Guid.Parse("B0000000-0000-0000-0000-000000000019");
        var menuFinanceIncomeId = Guid.Parse("B0000000-0000-0000-0000-000000000020");
        var menuFinanceExpenseId = Guid.Parse("B0000000-0000-0000-0000-000000000021");
        var menuFinanceReportId = Guid.Parse("B0000000-0000-0000-0000-000000000022");
        var menuMessagesId = Guid.Parse("B0000000-0000-0000-0000-000000000023");

        var menus = new List<SystemMenu>
        {
            new() { Id = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Gia phả", Alias = "gia_pha", Icon = "tree", SortOrder = 10 },
            new() { Id = menuThanhVienId, ModuleId = moduleMemberId, Name = "Thành viên & Quan hệ", Alias = "thanh_vien", Icon = "users", SortOrder = 20 },
            new() { Id = menuTuongNhoId, ModuleId = moduleMemorialId, Name = "Tưởng nhớ", Alias = "tuong_nho", Icon = "grave", SortOrder = 30 },
            new() { Id = menuQuanTriId, ModuleId = moduleSystemId, Name = "Quản trị dòng họ", Alias = "quan_tri", Icon = "shield", SortOrder = 40 },
            new() { Id = menuMemberListId, ParentId = menuThanhVienId, ModuleId = moduleMemberId, Name = "Danh sách thành viên", Alias = "member_list", Icon = "users", SortOrder = 10 },
            new() { Id = menuTreeViewId, ParentId = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Sơ đồ cây", Alias = "tree_view", Icon = "tree", SortOrder = 10 },
            new() { Id = menuRoleGroupId, ParentId = menuQuanTriId, ModuleId = moduleSystemId, Name = "Nhóm quyền", Alias = "role_group", Icon = "shield", SortOrder = 50 },
            new() { Id = menuMembershipId, ParentId = menuQuanTriId, ModuleId = moduleSystemId, Name = "Yêu cầu tham gia", Alias = "membership", Icon = "user-plus", SortOrder = 40 },
            new() { Id = menuEventId, ParentId = menuQuanTriId, ModuleId = moduleSystemId, Name = "Sự kiện dòng họ", Alias = "events", Icon = "calendar", SortOrder = 30 },
            new() { Id = menuKinshipId, ParentId = menuThanhVienId, ModuleId = moduleMemberId, Name = "Tra cứu danh xưng", Alias = "kinship", Icon = "link", SortOrder = 30 },
            new() { Id = menuGalleryId, ParentId = menuThanhVienId, ModuleId = moduleMemberId, Name = "Thư viện dòng họ", Alias = "gallery", Icon = "images", SortOrder = 40 },
            new() { Id = menuRelationshipId, ParentId = menuThanhVienId, ModuleId = moduleMemberId, Name = "Quản lý quan hệ", Alias = "relationships", Icon = "link", SortOrder = 20 },
            new() { Id = menuStatisticsId, ParentId = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Thống kê dòng họ", Alias = "statistics", Icon = "chart", SortOrder = 20 },
            new() { Id = menuUserManageId, ParentId = menuQuanTriId, ModuleId = moduleSystemId, Name = "Quản lý người dùng", Alias = "user_manage", Icon = "user-shield", SortOrder = 20 },
            new() { Id = menuImportExportId, ParentId = menuQuanTriId, ModuleId = moduleMemberId, Name = "Nhập & Xuất dữ liệu", Alias = "import_export", Icon = "file", SortOrder = 60 },
            new() { Id = menuFamilyInformationId, ParentId = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Thông tin dòng họ", Alias = "family_info", Icon = "users", SortOrder = 30 },
            new() { Id = menuDeceasedProfileId, ParentId = menuTuongNhoId, ModuleId = moduleMemorialId, Name = "Người đã mất & Mộ phần", Alias = "deceased_profile", Icon = "grave", SortOrder = 10 },
            new() { Id = menuAncestralHallId, ParentId = menuTuongNhoId, ModuleId = moduleAncestralHallId, Name = "Nhà thờ họ", Alias = "ancestral_hall", Icon = "building", SortOrder = 20 },
            new() { Id = menuTreeBuilderId, ParentId = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Xây dựng phả hệ", Alias = "family_tree_builder", Icon = "tree", SortOrder = 15 },
            new() { Id = menuFamilyHistoryId, ParentId = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Lịch sử dòng họ", Alias = "family_history", Icon = "history", SortOrder = 40 },
            new() { Id = menuFamilyDocumentId, ParentId = menuGiaPhaId, ModuleId = moduleTreeId, Name = "Tư liệu dòng họ", Alias = "family_document", Icon = "file", SortOrder = 50 },
            new() { Id = menuTaiChinhId, ModuleId = moduleFinanceId, Name = "Tài chính dòng họ", Alias = "tai_chinh", Icon = "wallet", SortOrder = 35 },
            new() { Id = menuFinanceFundId, ParentId = menuTaiChinhId, ModuleId = moduleFinanceId, Name = "Danh mục quỹ", Alias = "finance_funds", Icon = "wallet", SortOrder = 10 },
            new() { Id = menuFinanceCampaignId, ParentId = menuTaiChinhId, ModuleId = moduleFinanceId, Name = "Đợt thu & Đóng góp", Alias = "finance_campaigns", Icon = "gift", SortOrder = 20 },
            new() { Id = menuFinanceIncomeId, ParentId = menuTaiChinhId, ModuleId = moduleFinanceId, Name = "Phiếu thu", Alias = "finance_income", Icon = "file", SortOrder = 30 },
            new() { Id = menuFinanceExpenseId, ParentId = menuTaiChinhId, ModuleId = moduleFinanceId, Name = "Phiếu chi", Alias = "finance_expense", Icon = "file", SortOrder = 40 },
            new() { Id = menuFinanceReportId, ParentId = menuTaiChinhId, ModuleId = moduleFinanceId, Name = "Sổ quỹ & Báo cáo", Alias = "finance_reports", Icon = "chart", SortOrder = 50 },
            new() { Id = menuTraoDoiId, ModuleId = moduleMessagingId, Name = "Trao đổi dòng họ", Alias = "trao_doi", Icon = "chat", SortOrder = 15 },
            new() { Id = menuMessagesId, ParentId = menuTraoDoiId, ModuleId = moduleMessagingId, Name = "Nhắn tin", Alias = "messages", Icon = "chat", SortOrder = 10 }
        };

        foreach (var m in menus)
        {
            var existingMenu = await _context.SystemMenus.FirstOrDefaultAsync(x => x.Id == m.Id);
            if (existingMenu == null)
                await _context.SystemMenus.AddAsync(m);
            else
            {
                existingMenu.Name = m.Name;
                existingMenu.Alias = m.Alias;
                existingMenu.ModuleId = m.ModuleId;
                existingMenu.Icon = m.Icon;
                existingMenu.ParentId = m.ParentId;
                existingMenu.SortOrder = m.SortOrder;
            }
        }

        // 4. Seed Permissions
        var permissions = new List<Permission>
        {
            // member_list
            new() { Id = Guid.NewGuid(), MenuId = menuMemberListId, Code = "member_list.view", Name = "Xem danh sách" },
            new() { Id = Guid.NewGuid(), MenuId = menuMemberListId, Code = "member_list.create", Name = "Thêm thành viên" },
            new() { Id = Guid.NewGuid(), MenuId = menuMemberListId, Code = "member_list.edit", Name = "Sửa thành viên" },
            new() { Id = Guid.NewGuid(), MenuId = menuMemberListId, Code = "member_list.delete", Name = "Xóa thành viên" },
            // tree_view
            new() { Id = Guid.NewGuid(), MenuId = menuTreeViewId, Code = "tree_view.view", Name = "Xem sơ đồ" },
            new() { Id = Guid.NewGuid(), MenuId = menuTreeViewId, Code = "tree_view.export", Name = "Xuất sơ đồ" },
            // role_group
            new() { Id = Guid.NewGuid(), MenuId = menuRoleGroupId, Code = "role_group.view", Name = "Xem nhóm quyền" },
            new() { Id = Guid.NewGuid(), MenuId = menuRoleGroupId, Code = "role_group.manage", Name = "Quản lý phân quyền" },
            // membership
            new() { Id = Guid.NewGuid(), MenuId = menuMembershipId, Code = "membership.view", Name = "Xem yêu cầu" },
            new() { Id = Guid.NewGuid(), MenuId = menuMembershipId, Code = "membership.manage", Name = "Duyệt/Từ chối" },
            new() { Id = Guid.NewGuid(), MenuId = menuMembershipId, Code = "membership.code.view", Name = "Xem và sao chép mã gia tộc" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuEventId, Code = "event.view", Name = "Xem sự kiện" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuEventId, Code = "event.manage", Name = "Quản lý sự kiện" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuKinshipId, Code = "kinship.view", Name = "Tra cứu danh xưng" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuGalleryId, Code = "gallery.view", Name = "Xem thư viện" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuGalleryId, Code = "gallery.manage", Name = "Quản lý thư viện" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuRelationshipId, Code = "relationship.view", Name = "Xem quan hệ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuRelationshipId, Code = "relationship.manage", Name = "Quản lý quan hệ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuStatisticsId, Code = "statistics.view", Name = "Xem thống kê" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuUserManageId, Code = "user.view", Name = "Xem danh sách người dùng" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuUserManageId, Code = "user.manage", Name = "Quản lý người dùng" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuImportExportId, Code = "import_export.view", Name = "Nhập và xuất dữ liệu" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFamilyInformationId, Code = "family_info.view", Name = "Xem thông tin dòng họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFamilyInformationId, Code = "family_info.edit", Name = "Sửa thông tin dòng họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuDeceasedProfileId, Code = "deceased_profile.view", Name = "Xem người đã mất và mộ phần" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuDeceasedProfileId, Code = "deceased_profile.manage", Name = "Quản lý người đã mất và mộ phần" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuAncestralHallId, Code = "ancestral_hall.view", Name = "Xem nhà thờ họ riêng tư" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuAncestralHallId, Code = "ancestral_hall.manage", Name = "Quản lý nhà thờ họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuTreeBuilderId, Code = "tree_builder.view", Name = "Xây dựng phả hệ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFamilyHistoryId, Code = "family_history.view", Name = "Xem lịch sử dòng họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFamilyHistoryId, Code = "family_history.manage", Name = "Quản lý lịch sử dòng họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFamilyDocumentId, Code = "family_document.view", Name = "Xem tư liệu dòng họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFamilyDocumentId, Code = "family_document.manage", Name = "Quản lý tư liệu dòng họ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceFundId, Code = "finance_fund.view", Name = "Xem danh mục quỹ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceFundId, Code = "finance_fund.manage", Name = "Quản lý quỹ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceCampaignId, Code = "finance_campaign.view", Name = "Xem đợt thu" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceCampaignId, Code = "finance_campaign.manage", Name = "Quản lý đợt thu, ghi nhận đóng góp" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceIncomeId, Code = "finance_income.view", Name = "Xem phiếu thu" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceIncomeId, Code = "finance_income.manage", Name = "Lập, sửa, hủy phiếu thu" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceExpenseId, Code = "finance_expense.view", Name = "Xem phiếu chi" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceExpenseId, Code = "finance_expense.manage", Name = "Lập, sửa, hủy phiếu chi" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceExpenseId, Code = "finance_expense.approve", Name = "Duyệt phiếu chi" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceReportId, Code = "finance_report.view", Name = "Xem bảng vàng công đức, báo cáo tổng hợp" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceReportId, Code = "finance_ledger.view", Name = "Xem sổ quỹ chi tiết" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceReportId, Code = "finance_period.close", Name = "Khóa sổ kỳ kế toán" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuFinanceReportId, Code = "finance_period.reopen", Name = "Mở khóa sổ" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuMessagesId, Code = "messaging.use", Name = "Nhắn tin, tạo nhóm trao đổi" }
            ,new() { Id = Guid.NewGuid(), MenuId = menuMessagesId, Code = "messaging.manage", Name = "Quản lý kênh chung, gỡ tin nhắn vi phạm" }
        };

        foreach (var p in permissions)
        {
            var existingPermission = await _context.Permissions.FirstOrDefaultAsync(x => x.Code == p.Code);
            if (existingPermission == null)
                await _context.Permissions.AddAsync(p);
            else
            {
                existingPermission.MenuId = p.MenuId;
                existingPermission.Name = p.Name;
            }
        }

        await _context.SaveChangesAsync();

        var allPermissions = await _context.Permissions.ToListAsync();
        var existingGroups = await _context.RoleGroups
            .IgnoreQueryFilters()
            .Include(group => group.RoleGroupPermissions)
            .Where(group => group.Name == "Quản trị viên" || group.Name == "Người biên tập" || group.Name == "Thành viên thường")
            .ToListAsync();
        foreach (var group in existingGroups)
        {
            var allowedCodes = group.Name == "Thành viên thường"
                ? new[] { "member_list.view", "tree_view.view", "event.view", "kinship.view", "gallery.view", "relationship.view", "statistics.view", "family_info.view", "deceased_profile.view", "family_history.view", "family_document.view", "finance_report.view", "messaging.use" }
                : group.Name == "Người biên tập"
                    ? new[] { "member_list.view", "member_list.create", "member_list.edit", "tree_view.view", "tree_view.export", "event.view", "event.manage", "kinship.view", "gallery.view", "gallery.manage", "relationship.view", "relationship.manage", "statistics.view", "import_export.view", "family_info.view", "family_info.edit", "deceased_profile.view", "deceased_profile.manage", "ancestral_hall.view", "ancestral_hall.manage", "tree_builder.view", "family_history.view", "family_history.manage", "family_document.view", "family_document.manage", "messaging.use" }
                    : allPermissions.Select(permission => permission.Code).ToArray(); // Quản trị viên: tất cả
            foreach (var permission in allPermissions.Where(permission => allowedCodes.Contains(permission.Code) && group.RoleGroupPermissions.All(link => link.PermissionId != permission.Id)))
                group.RoleGroupPermissions.Add(new RoleGroupPermission { RoleGroupId = group.Id, PermissionId = permission.Id });
        }
        await _context.SaveChangesAsync();

        await SeedMasterDataAsync();
        await SeedBootstrapSystemAdminAsync();
    }

    private async Task SeedMasterDataAsync()
    {
        var defaults = new[]
        {
            ("ETHNICITY", "Dân tộc", "Kinh", "KINH"),
            ("ETHNICITY", "Dân tộc", "Tày", "TAY"),
            ("ETHNICITY", "Dân tộc", "Thái", "THAI"),
            ("ETHNICITY", "Dân tộc", "Mường", "MUONG"),
            ("ETHNICITY", "Dân tộc", "Khmer", "KHMER"),
            ("ETHNICITY", "Dân tộc", "Hoa", "HOA"),
            ("ETHNICITY", "Dân tộc", "Nùng", "NUNG"),
            ("ETHNICITY", "Dân tộc", "Mông", "MONG"),
            ("ETHNICITY", "Dân tộc", "Dao", "DAO"),
            ("ETHNICITY", "Dân tộc", "Gia Rai", "GIA_RAI"),
            ("ETHNICITY", "Dân tộc", "Ê Đê", "E_DE"),
            ("ETHNICITY", "Dân tộc", "Ba Na", "BA_NA"),
            ("ETHNICITY", "Dân tộc", "Chăm", "CHAM"),
            ("EVT", "Loại sự kiện", "Sinh nhật", "EVT001"),
            ("EVT", "Loại sự kiện", "Ngày giỗ", "EVT002"),
            ("EVT", "Loại sự kiện", "Sự kiện", "EVT003"),
            ("GRAVE_TYPE", "Loại mộ", "Mộ táng", "GRAVE001"),
            ("GRAVE_TYPE", "Loại mộ", "Mộ hỏa táng", "GRAVE002"),
            ("GRAVE_TYPE", "Loại mộ", "Mộ cát táng", "GRAVE003"),
            ("GRAVE_TYPE", "Loại mộ", "Mộ gió / mộ vọng", "GRAVE004"),
            ("GRAVE_STATUS", "Trạng thái mộ", "Chưa sang cát", "STATUS001"),
            ("GRAVE_STATUS", "Trạng thái mộ", "Đã sang cát", "STATUS002"),
            ("GRAVE_STATUS", "Trạng thái mộ", "Mộ đá nguyên khối", "STATUS003"),
            ("GRAVE_MATERIAL", "Chất liệu mộ", "Đá xanh", "MATERIAL001"),
            ("GRAVE_MATERIAL", "Chất liệu mộ", "Đá granite", "MATERIAL002"),
            ("GRAVE_MATERIAL", "Chất liệu mộ", "Đá nguyên khối", "MATERIAL003"),
            ("GRAVE_MATERIAL", "Chất liệu mộ", "Khác", "MATERIAL004"),
            ("GRAVE_ORIENT", "Hướng mộ", "Đông", "DIR001"),
            ("GRAVE_ORIENT", "Hướng mộ", "Đông Nam", "DIR002"),
            ("GRAVE_ORIENT", "Hướng mộ", "Nam", "DIR003"),
            ("GRAVE_ORIENT", "Hướng mộ", "Tây Nam", "DIR004"),
            ("GRAVE_ORIENT", "Hướng mộ", "Tây", "DIR005"),
            ("GRAVE_ORIENT", "Hướng mộ", "Tây Bắc", "DIR006"),
            ("GRAVE_ORIENT", "Hướng mộ", "Bắc", "DIR007"),
            ("GRAVE_ORIENT", "Hướng mộ", "Đông Bắc", "DIR008"),
            ("GENDER", "Giới tính", "Nam", "0"),
            ("GENDER", "Giới tính", "Nữ", "1"),
            ("GENDER", "Giới tính", "Khác", "2"),
            ("REPEAT", "Kiểu lặp lại", "Không lặp lại", "0"),
            ("REPEAT", "Kiểu lặp lại", "Hàng tháng", "1"),
            ("REPEAT", "Kiểu lặp lại", "Hàng năm", "2"),
            ("CALENDAR", "Loại lịch", "Lịch dương", "0"),
            ("CALENDAR", "Loại lịch", "Lịch âm", "1"),
            ("EVT_STATUS", "Trạng thái sự kiện", "Sắp diễn ra", "upcoming"),
            ("EVT_STATUS", "Trạng thái sự kiện", "Đã diễn ra", "past"),
            ("REL_TYPE", "Loại quan hệ", "Cha/mẹ - con", "parent_child"),
            ("REL_TYPE", "Loại quan hệ", "Con nuôi", "adopted_child"),
            ("REL_TYPE", "Loại quan hệ", "Vợ/chồng", "spouse"),
            ("LIVE_STAT", "Trạng thái thành viên", "Còn sống", "alive"),
            ("LIVE_STAT", "Trạng thái thành viên", "Đã mất", "deceased"),
            ("VISIBILITY", "Chế độ hiển thị", "Công khai", "public"),
            ("VISIBILITY", "Chế độ hiển thị", "Không công khai", "private"),
            ("SOCIAL", "Mạng xã hội", "Facebook", "facebook"),
            ("SOCIAL", "Mạng xã hội", "Zalo", "zalo"),
            ("SOCIAL", "Mạng xã hội", "TikTok", "tiktok"),
            ("SOCIAL", "Mạng xã hội", "YouTube", "youtube"),
            ("SOCIAL", "Mạng xã hội", "Instagram", "instagram"),
            ("SOCIAL", "Mạng xã hội", "LinkedIn", "linkedin"),
            ("SOCIAL", "Mạng xã hội", "Website", "website"),
            ("SOCIAL", "Mạng xã hội", "Khác", "other"),
            ("CAREER", "Loại mốc sự nghiệp", "Sự kiện", "event"),
            ("CAREER", "Loại mốc sự nghiệp", "Giáo dục", "education"),
            ("CAREER", "Loại mốc sự nghiệp", "Nghề nghiệp", "work"),
            ("FIN_IN", "Nguồn thu", "Đóng quỹ định kỳ", "DINH_KY"),
            ("FIN_IN", "Nguồn thu", "Công đức / Tài trợ", "CONG_DUC"),
            ("FIN_IN", "Nguồn thu", "Thu từ đợt vận động", "VAN_DONG"),
            ("FIN_IN", "Nguồn thu", "Nguồn thu khác", "KHAC"),
            ("FIN_IN", "Nguồn thu", "Điều chỉnh", "DIEU_CHINH"),
            ("FIN_OUT", "Mục đích chi", "Tổ chức lễ giỗ / sự kiện", "LE_GIO"),
            ("FIN_OUT", "Mục đích chi", "Tu bổ nhà thờ / mộ phần", "TU_BO"),
            ("FIN_OUT", "Mục đích chi", "Khen thưởng khuyến học", "KHUYEN_HOC"),
            ("FIN_OUT", "Mục đích chi", "Thăm hỏi hiếu hỉ", "HIEU_HI"),
            ("FIN_OUT", "Mục đích chi", "Chi phí quản lý / hành chính", "QUAN_LY"),
            ("FIN_OUT", "Mục đích chi", "Chi khác", "KHAC"),
            ("FIN_OUT", "Mục đích chi", "Điều chỉnh", "DIEU_CHINH")
        };

        foreach (var group in defaults.GroupBy(item => item.Item1))
        {
            if (await _context.MasterData.AnyAsync(item => item.DataKey == group.Key))
                continue;

            var now = DateTime.UtcNow;
            foreach (var item in group)
            {
                _context.MasterData.Add(new MasterData
                {
                    DataKey = item.Item1,
                    TypeName = item.Item2,
                    Name = item.Item3,
                    DataValue = item.Item4,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        await _context.SaveChangesAsync();
    }

    private async Task SeedBootstrapSystemAdminAsync()
    {
        var email = _configuration["SystemAdmin:BootstrapEmail"]?.Trim();
        var password = _configuration["SystemAdmin:BootstrapPassword"];
        if (string.IsNullOrEmpty(email) && string.IsNullOrEmpty(password))
            return;
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            throw new InvalidOperationException("SystemAdmin:BootstrapEmail and SystemAdmin:BootstrapPassword must both be configured.");

        var user = await _context.Users.FirstOrDefaultAsync(item => item.Email == email);
        if (user == null)
        {
            user = new User
            {
                Username = email,
                Email = email,
                FullName = "Quản trị viên hệ thống",
                PasswordHash = _passwordHasher.Hash(password),
                IsActive = true,
                MustChangePassword = true,
                CreatedAt = DateTime.UtcNow
            };
            await _context.Users.AddAsync(user);
        }
        else if (user.SystemRole != "system_admin" && !_passwordHasher.Verify(password, user.PasswordHash))
        {
            throw new InvalidOperationException("The configured bootstrap account exists but its password does not match; the account was not promoted.");
        }
        else if (user.SystemRole == "system_admin" && user.MustChangePassword)
        {
            user.PasswordHash = _passwordHasher.Hash(password);
        }

        user.SystemRole = "system_admin";
        await _context.SaveChangesAsync();
    }
}