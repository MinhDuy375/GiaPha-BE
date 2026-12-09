namespace LacVietGenealogy.API.Services;

// Quy tắc mật khẩu chung toàn hệ thống. FE dùng cùng quy tắc tại src/utils/passwordRules.js.
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 100;

    public static string? Validate(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            return $"Mật khẩu phải có ít nhất {MinLength} ký tự.";
        if (password.Length > MaxLength)
            return $"Mật khẩu tối đa {MaxLength} ký tự.";
        return null;
    }
}
