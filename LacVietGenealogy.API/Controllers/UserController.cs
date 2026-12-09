using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.API.Services.Messaging;
using System.Security.Claims;
using System.Threading.Tasks;

namespace LacVietGenealogy.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class UserController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ICurrentFamilyTreeService _familyTreeService;

        public UserController(AppDbContext context, ICurrentFamilyTreeService familyTreeService)
        {
            _context = context;
            _familyTreeService = familyTreeService;
        }

        private Guid? GetCurrentUserId()
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(userIdStr, out var userId) ? userId : null;
        }

        private async Task<object> BuildProfileAsync(User user)
        {
            var activeTreeCount = await _context.FamilyTreeMemberships
                .IgnoreQueryFilters()
                .CountAsync(m => m.UserId == user.Id && m.Status == MembershipStatus.Active);

            return new
            {
                user.Id,
                user.Username,
                user.Email,
                user.FullName,
                user.PhoneNumber,
                user.Gender,
                user.AvatarUrl,
                user.SystemRole,
                user.ThemePreference,
                user.CreatedAt,
                ActiveTreeCount = activeTreeCount
            };
        }

        // Lấy thông tin người dùng hiện tại
        [HttpGet("me")]
        public async Task<IActionResult> GetCurrentUser()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            return Ok(await BuildProfileAsync(user));
        }

        // Cập nhật hồ sơ cá nhân
        public class UpdateProfileRequest
        {
            public string FullName { get; set; } = string.Empty;
            public string? PhoneNumber { get; set; }
            public int? Gender { get; set; }
        }

        [HttpPut("me")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            var fullName = request.FullName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(fullName))
                return BadRequest(new { message = "Họ và tên không được để trống." });
            if (fullName.Length > 150)
                return BadRequest(new { message = "Họ và tên tối đa 150 ký tự." });

            var phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
            if (phone != null && !System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\+?[0-9 .\-]{8,20}$"))
                return BadRequest(new { message = "Số điện thoại không hợp lệ." });

            if (request.Gender is not null and not (0 or 1 or 2))
                return BadRequest(new { message = "Giới tính không hợp lệ." });

            user.FullName = fullName;
            user.PhoneNumber = phone;
            user.Gender = request.Gender;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Cập nhật hồ sơ thành công.",
                user = await BuildProfileAsync(user)
            });
        }

        // Tùy chọn giao diện cá nhân (bảng màu). Khóa theme do FE định nghĩa, BE chỉ kiểm tra định dạng.
        public class UpdatePreferencesRequest
        {
            public string? Theme { get; set; }
        }

        [HttpPut("me/preferences")]
        public async Task<IActionResult> UpdatePreferences([FromBody] UpdatePreferencesRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            var theme = string.IsNullOrWhiteSpace(request.Theme) ? null : request.Theme.Trim().ToLowerInvariant();
            if (theme != null && !System.Text.RegularExpressions.Regex.IsMatch(theme, @"^[a-z0-9-]{1,30}$"))
                return BadRequest(new { message = "Giao diện không hợp lệ." });

            user.ThemePreference = theme;
            await _context.SaveChangesAsync();

            return Ok(new { message = "Đã lưu giao diện.", themePreference = user.ThemePreference });
        }

        // Tải ảnh đại diện của tài khoản
        [HttpPost("me/avatar")]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public async Task<IActionResult> UploadAvatar(IFormFile file, [FromServices] IFileStorage storage)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");
            if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });

            var extensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["image/jpeg"] = ".jpg",
                ["image/png"] = ".png",
                ["image/webp"] = ".webp"
            };
            if (!extensions.TryGetValue(file.ContentType, out var extension))
                return BadRequest(new { message = "Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP." });

            // Ảnh tài khoản không thuộc dòng họ nào nên lưu theo userId
            var relativeFolder = Path.Combine("uploads", "user-avatars", user.Id.ToString());
            var folderKey = relativeFolder.Replace('\\', '/');
            await storage.DeletePrefixAsync(folderKey + "/", HttpContext.RequestAborted);

            // Tên file mới mỗi lần tải để trình duyệt không dùng ảnh cũ trong cache
            var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmss}{extension}";
            await using (var stream = file.OpenReadStream())
                await storage.SaveAsync($"{folderKey}/{fileName}", stream, file.ContentType, HttpContext.RequestAborted);

            user.AvatarUrl = $"/{relativeFolder.Replace('\\', '/')}/{fileName}";
            await _context.SaveChangesAsync();
            return Ok(new { avatarUrl = user.AvatarUrl });
        }

        // Lấy danh sách người dùng trong dòng họ hiện tại
        [HttpGet]
        [Authorize(Policy = "user.view")]
        public async Task<IActionResult> GetUsers()
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            if (familyTreeId == Guid.Empty) return BadRequest("FamilyTree context missing.");

            var users = await _context.FamilyTreeMemberships
                .Where(m => m.FamilyTreeId == familyTreeId && m.Status == MembershipStatus.Active)
                .Include(m => m.User)
                .Include(m => m.RoleGroup)
                .Select(m => new
                {
                    m.Id,
                    UserId = m.UserId,
                    m.User.Username,
                    m.User.Email,
                    m.User.FullName,
                    m.User.IsActive,
                    m.User.CreatedAt,
                    RoleGroupId = m.RoleGroupId,
                    RoleGroupName = m.RoleGroup.Name,
                    LinkedMemberId = m.LinkedMemberId,
                    JoinedAt = m.CreatedAt
                })
                .ToListAsync();

            return Ok(users);
        }

        // Đổi nhóm quyền của người dùng trong dòng họ
        public class UpdateRoleRequest { public Guid RoleGroupId { get; set; } }

        [HttpPut("{membershipId:guid}/role")]
        [Authorize(Policy = "user.manage")]
        public async Task<IActionResult> UpdateUserRole(Guid membershipId, [FromBody] UpdateRoleRequest request)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            if (familyTreeId == Guid.Empty) return BadRequest("FamilyTree context missing.");

            var membership = await _context.FamilyTreeMemberships
                .FirstOrDefaultAsync(m => m.Id == membershipId && m.FamilyTreeId == familyTreeId);
            if (membership == null) return NotFound(new { message = "Không tìm thấy thành viên." });

            var roleExists = await _context.RoleGroups.AnyAsync(r => r.Id == request.RoleGroupId);
            if (!roleExists) return BadRequest(new { message = "Nhóm quyền không hợp lệ." });

            membership.RoleGroupId = request.RoleGroupId;
            await _context.SaveChangesAsync();

            return Ok(new { message = "Cập nhật vai trò thành công." });
        }

        // Kích hoạt / Khóa tài khoản người dùng
        public class UpdateStatusRequest { public bool IsActive { get; set; } }

        [HttpPut("{userId:guid}/status")]
        [Authorize(Policy = "user.manage")]
        public async Task<IActionResult> UpdateUserStatus(Guid userId, [FromBody] UpdateStatusRequest request, [FromServices] MessagingService messaging)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            if (familyTreeId == Guid.Empty) return BadRequest("FamilyTree context missing.");

            // Đảm bảo user thuộc dòng họ này
            var inTree = await _context.FamilyTreeMemberships
                .AnyAsync(m => m.UserId == userId && m.FamilyTreeId == familyTreeId && m.Status == MembershipStatus.Active);
            if (!inTree) return NotFound(new { message = "Không tìm thấy người dùng trong dòng họ." });

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound(new { message = "Người dùng không tồn tại." });

            // Không cho phép khóa chính mình
            var currentUserIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (Guid.TryParse(currentUserIdStr, out var currentUserId) && currentUserId == userId)
                return BadRequest(new { message = "Không thể thay đổi trạng thái tài khoản của chính mình." });

            user.IsActive = request.IsActive;
            await _context.SaveChangesAsync();
            // Tài khoản bị khóa: ngắt kết nối nhắn tin real-time (vẫn giữ trong các nhóm để mở khóa lại được)
            if (!request.IsActive) await messaging.RevokeMemberAsync(familyTreeId, userId, leaveConversations: false, HttpContext.RequestAborted);

            return Ok(new { message = request.IsActive ? "Đã kích hoạt tài khoản." : "Đã khóa tài khoản." });
        }

        // Xóa người dùng khỏi dòng họ (xóa membership, không xóa tài khoản)
        [HttpDelete("{membershipId:guid}")]
        [Authorize(Policy = "user.manage")]
        public async Task<IActionResult> RemoveUserFromTree(Guid membershipId, [FromServices] MessagingService messaging)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            if (familyTreeId == Guid.Empty) return BadRequest("FamilyTree context missing.");

            var membership = await _context.FamilyTreeMemberships
                .Include(m => m.User)
                .FirstOrDefaultAsync(m => m.Id == membershipId && m.FamilyTreeId == familyTreeId);
            if (membership == null) return NotFound(new { message = "Không tìm thấy thành viên." });

            // Không cho phép tự xóa mình
            var currentUserIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (Guid.TryParse(currentUserIdStr, out var currentUserId) && currentUserId == membership.UserId)
                return BadRequest(new { message = "Không thể xóa chính mình khỏi dòng họ." });

            _context.FamilyTreeMemberships.Remove(membership);
            await _context.SaveChangesAsync();
            // Rời mọi cuộc trò chuyện của dòng họ và ngắt kết nối real-time
            await messaging.RevokeMemberAsync(familyTreeId, membership.UserId, leaveConversations: true, HttpContext.RequestAborted);

            return Ok(new { message = $"Đã xóa {membership.User.FullName} khỏi dòng họ." });
        }
    }
}

