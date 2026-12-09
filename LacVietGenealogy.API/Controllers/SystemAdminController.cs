using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LacVietGenealogy.API.Controllers;

[ApiController]
[Route("api/system-admin")]
[Authorize(Policy = "system_admin")]
public class SystemAdminController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IConfiguration _configuration;

    public SystemAdminController(AppDbContext context, IPasswordHasher passwordHasher, IConfiguration configuration)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var familyTrees = await _context.FamilyTrees.CountAsync();
        var members = await _context.Members.IgnoreQueryFilters().LongCountAsync();
        var users = await _context.Users.LongCountAsync();
        return Ok(new { familyTrees, members, users });
    }

    [HttpGet("accounts")]
    public async Task<IActionResult> GetAccounts()
    {
        var accounts = await _context.Users
            .Where(user => user.SystemRole == "system_admin")
            .OrderBy(user => user.Email)
            .Select(user => new
            {
                user.Id,
                user.Email,
                user.FullName,
                user.IsActive,
                user.MustChangePassword,
                user.CreatedAt
            })
            .ToListAsync();

        return Ok(accounts);
    }

    public sealed class SystemAdminAccountRequest
    {
        [Required, EmailAddress, StringLength(255)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string FullName { get; set; } = string.Empty;

        [StringLength(100)]
        public string? Password { get; set; }

        public bool IsActive { get; set; } = true;
    }

    [HttpPost("accounts")]
    public async Task<IActionResult> CreateAccount([FromBody] SystemAdminAccountRequest request)
    {
        var email = request.Email.Trim();
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            return BadRequest(new { message = "Mật khẩu phải có ít nhất 8 ký tự." });
        if (await _context.Users.AnyAsync(user => user.Email.ToLower() == email.ToLower()))
            return Conflict(new { message = "Email đã được sử dụng." });

        var account = new User
        {
            Username = email,
            Email = email,
            FullName = request.FullName.Trim(),
            PasswordHash = _passwordHasher.Hash(request.Password),
            SystemRole = "system_admin",
            IsActive = request.IsActive,
            MustChangePassword = true,
            CreatedAt = DateTime.UtcNow
        };
        _context.Users.Add(account);
        await _context.SaveChangesAsync();

        return Ok(new { account.Id, account.Email, account.FullName, account.IsActive, account.MustChangePassword, account.CreatedAt });
    }

    [HttpPut("accounts/{id:guid}")]
    public async Task<IActionResult> UpdateAccount(Guid id, [FromBody] SystemAdminAccountRequest request)
    {
        var account = await _context.Users.FirstOrDefaultAsync(user => user.Id == id && user.SystemRole == "system_admin");
        if (account == null) return NotFound();

        var email = request.Email.Trim();
        var bootstrapEmail = _configuration["SystemAdmin:BootstrapEmail"];
        if (string.Equals(account.Email, bootstrapEmail, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(account.Email, email, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Hãy cập nhật email bootstrap trong cấu hình hệ thống trước khi đổi email tài khoản này." });
        if (await _context.Users.AnyAsync(user => user.Id != id && user.Email.ToLower() == email.ToLower()))
            return Conflict(new { message = "Email đã được sử dụng." });

        if (!request.IsActive && id.ToString() == User.FindFirstValue(ClaimTypes.NameIdentifier))
            return BadRequest(new { message = "Không thể vô hiệu hóa tài khoản đang đăng nhập." });
        if (!string.IsNullOrWhiteSpace(request.Password) && request.Password.Length < 8)
            return BadRequest(new { message = "Mật khẩu mới phải có ít nhất 8 ký tự." });

        if (!request.IsActive)
        {
            var activeAdmins = await _context.Users.CountAsync(user => user.SystemRole == "system_admin" && user.IsActive);
            if (account.IsActive && activeAdmins <= 1)
                return BadRequest(new { message = "Không thể vô hiệu hóa quản trị viên hệ thống cuối cùng." });
        }

        account.Email = email;
        account.Username = email;
        account.FullName = request.FullName.Trim();
        account.IsActive = request.IsActive;
        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            account.PasswordHash = _passwordHasher.Hash(request.Password);
            account.MustChangePassword = true;
        }

        await _context.SaveChangesAsync();
        return Ok(new { account.Id, account.Email, account.FullName, account.IsActive, account.MustChangePassword, account.CreatedAt });
    }

    [HttpGet("families")]
    public async Task<IActionResult> GetFamilies()
    {
        var families = await _context.FamilyTrees
            .OrderBy(tree => tree.Name)
            .Select(tree => new { tree.Id, tree.Name, tree.CreatedAt })
            .ToListAsync();
        var memberCounts = await _context.Members
            .IgnoreQueryFilters()
            .GroupBy(member => member.FamilyTreeId)
            .Select(group => new { FamilyTreeId = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(item => item.FamilyTreeId, item => item.Count);
        var userCounts = await _context.FamilyTreeMemberships
            .IgnoreQueryFilters()
            .Where(membership => membership.Status == MembershipStatus.Active)
            .GroupBy(membership => membership.FamilyTreeId)
            .Select(group => new { FamilyTreeId = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(item => item.FamilyTreeId, item => item.Count);

        return Ok(families.Select(tree => new
        {
            tree.Id,
            tree.Name,
            tree.CreatedAt,
            MemberCount = memberCounts.GetValueOrDefault(tree.Id),
            UserCount = userCounts.GetValueOrDefault(tree.Id)
        }));
    }

    [HttpGet("permission-matrix")]
    public async Task<IActionResult> GetPermissionMatrix()
    {
        var modules = await _context.SystemModules
            .Include(module => module.Menus)
            .ThenInclude(menu => menu.Permissions)
            .OrderBy(module => module.Name)
            .Select(module => new
            {
                module.Id,
                module.Name,
                Menus = module.Menus.Where(menu => menu.ParentId != null).OrderBy(menu => menu.SortOrder).ThenBy(menu => menu.Name).Select(menu => new
                {
                    menu.Id,
                    menu.Name,
                    Permissions = menu.Permissions.Select(permission => new
                    {
                        permission.Id,
                        permission.Name,
                        permission.Code
                    }).ToList()
                }).ToList()
            })
            .ToListAsync();
        return Ok(modules);
    }

    [HttpGet("menus")]
    public async Task<IActionResult> GetMenus()
    {
        var menus = await _context.SystemMenus
            .Include(menu => menu.Module)
            .Include(menu => menu.Permissions)
            .Include(menu => menu.Children)
            .OrderBy(menu => menu.SortOrder)
            .ThenBy(menu => menu.Name)
            .Select(menu => new
            {
                menu.Id,
                menu.Name,
                menu.Alias,
                menu.Icon,
                menu.ParentId,
                menu.SortOrder,
                menu.ModuleId,
                ModuleName = menu.Module.Name,
                PermissionCount = menu.Permissions.Count,
                ChildCount = menu.Children.Count
            })
            .ToListAsync();

        return Ok(menus);
    }

    [HttpGet("menu-modules")]
    public async Task<IActionResult> GetMenuModules()
    {
        var modules = await _context.SystemModules
            .OrderBy(module => module.Name)
            .Select(module => new { module.Id, module.Name, module.Alias })
            .ToListAsync();
        return Ok(modules);
    }

    public sealed class MenuRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Alias { get; set; } = string.Empty;
        public string Icon { get; set; } = "menu";
        public Guid ModuleId { get; set; }
        public Guid? ParentId { get; set; }
        public int SortOrder { get; set; }
    }

    [HttpPost("menus")]
    public async Task<IActionResult> CreateMenu([FromBody] MenuRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { message = "Tên menu không được để trống." });
        if (!await _context.SystemModules.AnyAsync(module => module.Id == request.ModuleId))
            return BadRequest(new { message = "Module không tồn tại." });
        if (request.ParentId.HasValue)
        {
            var parent = await _context.SystemMenus.FindAsync(request.ParentId.Value);
            if (parent == null)
                return BadRequest(new { message = "Menu cha không tồn tại." });
            if (parent.ParentId.HasValue)
                return BadRequest(new { message = "Chỉ hỗ trợ cấu trúc hai tầng." });
        }

        var menu = new SystemMenu
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Alias = request.Alias?.Trim() ?? string.Empty,
            Icon = string.IsNullOrWhiteSpace(request.Icon) ? "menu" : request.Icon.Trim(),
            ModuleId = request.ModuleId,
            ParentId = request.ParentId,
            SortOrder = request.SortOrder
        };
        _context.SystemMenus.Add(menu);
        await _context.SaveChangesAsync();
        return Ok(menu);
    }

    [HttpPut("menus/{id:guid}")]
    public async Task<IActionResult> UpdateMenu(Guid id, [FromBody] MenuRequest request)
    {
        var menu = await _context.SystemMenus.FindAsync(id);
        if (menu == null) return NotFound();
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { message = "Tên menu không được để trống." });
        if (!await _context.SystemModules.AnyAsync(module => module.Id == request.ModuleId))
            return BadRequest(new { message = "Module không tồn tại." });
        if (request.ParentId == id)
            return BadRequest(new { message = "Menu không thể là cha của chính nó." });
        if (request.ParentId.HasValue)
        {
            if (await _context.SystemMenus.AnyAsync(item => item.ParentId == id))
                return BadRequest(new { message = "Menu đang có menu con, không thể chuyển thành menu con." });
            var parent = await _context.SystemMenus.FindAsync(request.ParentId.Value);
            if (parent == null)
                return BadRequest(new { message = "Menu cha không tồn tại." });
            if (parent.ParentId.HasValue)
                return BadRequest(new { message = "Chỉ hỗ trợ cấu trúc hai tầng." });
        }

        menu.Name = request.Name.Trim();
        menu.Alias = request.Alias?.Trim() ?? string.Empty;
        menu.Icon = string.IsNullOrWhiteSpace(request.Icon) ? "menu" : request.Icon.Trim();
        menu.ModuleId = request.ModuleId;
        menu.ParentId = request.ParentId;
        menu.SortOrder = request.SortOrder;
        await _context.SaveChangesAsync();
        return Ok(menu);
    }

    [HttpDelete("menus/{id:guid}")]
    public async Task<IActionResult> DeleteMenu(Guid id)
    {
        var menu = await _context.SystemMenus
            .Include(item => item.Children)
            .Include(item => item.Permissions)
            .FirstOrDefaultAsync(item => item.Id == id);
        if (menu == null) return NotFound();
        if (menu.Children.Count > 0)
            return BadRequest(new { message = "Không thể xóa menu cha đang có menu con." });
        if (menu.Permissions.Count > 0)
            return BadRequest(new { message = "Menu đang gắn quyền. Hãy chỉnh quyền trước khi xóa menu." });

        _context.SystemMenus.Remove(menu);
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã xóa menu." });
    }

    [HttpGet("families/{familyTreeId:guid}/role-groups")]
    public async Task<IActionResult> GetFamilyRoleGroups(Guid familyTreeId)
    {
        if (!await _context.FamilyTrees.AnyAsync(tree => tree.Id == familyTreeId))
            return NotFound();

        var groups = await _context.RoleGroups
            .IgnoreQueryFilters()
            .Where(group => group.FamilyTreeId == familyTreeId)
            .Include(group => group.RoleGroupPermissions)
            .ThenInclude(link => link.Permission)
            .OrderBy(group => group.Name)
            .Select(group => new
            {
                group.Id,
                group.Name,
                group.Description,
                Permissions = group.RoleGroupPermissions.Select(link => link.Permission.Code).ToList()
            })
            .ToListAsync();
        return Ok(groups);
    }

    public sealed class UpdatePermissionsRequest
    {
        public List<string> PermissionCodes { get; set; } = new();
    }

    [HttpPut("families/{familyTreeId:guid}/role-groups/{groupId:guid}/permissions")]
    public async Task<IActionResult> UpdateFamilyRolePermissions(Guid familyTreeId, Guid groupId, [FromBody] UpdatePermissionsRequest request)
    {
        var group = await _context.RoleGroups
            .IgnoreQueryFilters()
            .Include(item => item.RoleGroupPermissions)
            .FirstOrDefaultAsync(item => item.Id == groupId && item.FamilyTreeId == familyTreeId);
        if (group == null) return NotFound();

        var permissionCodes = request.PermissionCodes.Distinct(StringComparer.Ordinal).ToList();
        var permissions = await _context.Permissions
            .Where(permission => permissionCodes.Contains(permission.Code))
            .ToListAsync();
        if (permissions.Count != permissionCodes.Count)
            return BadRequest(new { message = "Danh sách quyền chứa mã không hợp lệ." });

        _context.RoleGroupPermissions.RemoveRange(group.RoleGroupPermissions);
        foreach (var permission in permissions)
            group.RoleGroupPermissions.Add(new RoleGroupPermission { RoleGroupId = group.Id, PermissionId = permission.Id });

        await _context.SaveChangesAsync();
        return Ok(new { group.Id, Permissions = permissionCodes });
    }

    [HttpGet("master-data")]
    public async Task<IActionResult> GetMasterData()
    {
        var rows = await _context.MasterData
            .Where(item => item.DeletedAt == null)
            .OrderBy(item => item.DataKey)
            .ThenBy(item => item.Name)
            .Select(item => new
            {
                item.Id,
                item.DataKey,
                item.TypeName,
                item.Name,
                item.DataValue,
                item.DataDescription
            })
            .ToListAsync();
        return Ok(rows);
    }

    public sealed class CreateMasterDataTypeRequest
    {
        [Required, StringLength(10, MinimumLength = 1)]
        public string DataKey { get; set; } = string.Empty;

        [Required, StringLength(30, MinimumLength = 1)]
        public string TypeName { get; set; } = string.Empty;

        [Required]
        public MasterDataValueRequest FirstValue { get; set; } = new();
    }

    public sealed class MasterDataValueRequest
    {
        [Required, StringLength(30, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        [Required, StringLength(30, MinimumLength = 1)]
        public string DataValue { get; set; } = string.Empty;

        [StringLength(191)]
        public string? DataDescription { get; set; }
    }

    [HttpPost("master-data/types")]
    public async Task<IActionResult> CreateMasterDataType([FromBody] CreateMasterDataTypeRequest request)
    {
        var key = request.DataKey.Trim().ToUpperInvariant();
        if (!Regex.IsMatch(key, "^[A-Z0-9_]{1,10}$"))
            return BadRequest(new { message = "Mã loại chỉ gồm chữ in hoa, số và dấu gạch dưới, tối đa 10 ký tự." });
        if (await _context.MasterData.AnyAsync(item => item.DataKey == key && item.DeletedAt == null))
            return Conflict(new { message = "Mã loại đã tồn tại." });

        var now = DateTime.UtcNow;
        _context.MasterData.Add(new MasterData
        {
            DataKey = key,
            TypeName = request.TypeName.Trim(),
            Name = request.FirstValue.Name.Trim(),
            DataValue = request.FirstValue.DataValue.Trim(),
            DataDescription = Normalize(request.FirstValue.DataDescription),
            CreatedAt = now,
            UpdatedAt = now
        });
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã tạo loại dữ liệu." });
    }

    public sealed class RenameMasterDataTypeRequest
    {
        [Required, StringLength(30, MinimumLength = 1)]
        public string TypeName { get; set; } = string.Empty;
    }

    [HttpPut("master-data/types/{dataKey}")]
    public async Task<IActionResult> RenameMasterDataType(string dataKey, [FromBody] RenameMasterDataTypeRequest request)
    {
        var rows = await _context.MasterData
            .Where(item => item.DataKey == dataKey && item.DeletedAt == null)
            .ToListAsync();
        if (rows.Count == 0) return NotFound();

        foreach (var row in rows)
        {
            row.TypeName = request.TypeName.Trim();
            row.UpdatedAt = DateTime.UtcNow;
        }
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã cập nhật tên loại dữ liệu." });
    }

    [HttpDelete("master-data/types/{dataKey}")]
    public async Task<IActionResult> DeleteMasterDataType(string dataKey)
    {
        var rows = await _context.MasterData
            .Where(item => item.DataKey == dataKey && item.DeletedAt == null)
            .ToListAsync();
        if (rows.Count == 0) return NotFound();

        var now = DateTime.UtcNow;
        foreach (var row in rows)
        {
            row.DeletedAt = now;
            row.UpdatedAt = now;
        }
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã xóa loại dữ liệu." });
    }

    [HttpPost("master-data/types/{dataKey}/values")]
    public async Task<IActionResult> AddMasterDataValue(string dataKey, [FromBody] MasterDataValueRequest request)
    {
        var group = await _context.MasterData
            .Where(item => item.DataKey == dataKey && item.DeletedAt == null)
            .Select(item => new { item.TypeName })
            .FirstOrDefaultAsync();
        if (group == null) return NotFound();
        var value = request.DataValue.Trim();
        if (await _context.MasterData.AnyAsync(item => item.DataKey == dataKey && item.DataValue == value && item.DeletedAt == null))
            return Conflict(new { message = "Giá trị đã tồn tại trong loại dữ liệu này." });

        var now = DateTime.UtcNow;
        _context.MasterData.Add(new MasterData
        {
            DataKey = dataKey,
            TypeName = group.TypeName,
            Name = request.Name.Trim(),
            DataValue = value,
            DataDescription = Normalize(request.DataDescription),
            CreatedAt = now,
            UpdatedAt = now
        });
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã thêm giá trị." });
    }

    [HttpPut("master-data/values/{id:long}")]
    public async Task<IActionResult> UpdateMasterDataValue(long id, [FromBody] MasterDataValueRequest request)
    {
        var row = await _context.MasterData.FirstOrDefaultAsync(item => item.Id == (ulong)id && item.DeletedAt == null);
        if (row == null) return NotFound();
        var value = request.DataValue.Trim();
        if (await _context.MasterData.AnyAsync(item => item.DataKey == row.DataKey && item.Id != row.Id && item.DataValue == value && item.DeletedAt == null))
            return Conflict(new { message = "Giá trị đã tồn tại trong loại dữ liệu này." });

        row.Name = request.Name.Trim();
        if (row.DataValue != value)
        {
            if (row.DataKey == "EVT")
            {
                var events = await _context.FamilyEvents
                    .IgnoreQueryFilters()
                    .Where(item => item.EventType == row.DataValue)
                    .ToListAsync();
                foreach (var eventItem in events)
                    eventItem.EventType = value;
            }
            else if (row.DataKey == "ETHNICITY")
            {
                var families = await _context.FamilyTrees
                    .Where(item => item.Ethnicity == row.DataValue)
                    .ToListAsync();
                foreach (var family in families)
                    family.Ethnicity = value;
            }
        }
        row.DataValue = value;
        row.DataDescription = Normalize(request.DataDescription);
        row.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã cập nhật giá trị." });
    }

    [HttpDelete("master-data/values/{id:long}")]
    public async Task<IActionResult> DeleteMasterDataValue(long id)
    {
        var row = await _context.MasterData.FirstOrDefaultAsync(item => item.Id == (ulong)id && item.DeletedAt == null);
        if (row == null) return NotFound();

        row.DeletedAt = DateTime.UtcNow;
        row.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã xóa giá trị." });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
