using System.Text.RegularExpressions;

namespace SKCheckin.Application.Common;

public static partial class PasswordPolicy
{
    public const int MinLength = 8;

    // Must contain: 1 uppercase, 1 lowercase, 1 digit, 1 special char
    private static readonly Regex ComplexityRegex = new(
        @"^(?=.*[A-Z])(?=.*[a-z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{8,}$",
        RegexOptions.Compiled);

    public static (bool IsValid, string? Error) Validate(string password)
    {
        if (string.IsNullOrWhiteSpace(password))
            return (false, "Mật khẩu không được để trống.");

        if (password.Length < MinLength)
            return (false, $"Mật khẩu phải có ít nhất {MinLength} ký tự.");

        if (!ComplexityRegex.IsMatch(password))
            return (false, "Mật khẩu phải chứa ít nhất 1 chữ hoa, 1 chữ thường, 1 chữ số và 1 ký tự đặc biệt.");

        return (true, null);
    }
}
