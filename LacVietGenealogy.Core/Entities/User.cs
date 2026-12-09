namespace LacVietGenealogy.Core.Entities;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    // 0 = Nam, 1 = Nữ, 2 = Khác (giống quy ước Member.Gender)
    public int? Gender { get; set; }
    public string? AvatarUrl { get; set; }
    // Bảng màu giao diện người dùng chọn (khóa theme ở FE, vd: "do-son", "nau-go", "xanh-ngoc"). null = mặc định.
    public string? ThemePreference { get; set; }
    public string? SystemRole { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<FamilyTreeMembership> Memberships { get; set; } = new List<FamilyTreeMembership>();
}