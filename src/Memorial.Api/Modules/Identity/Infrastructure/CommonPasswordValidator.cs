using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;

namespace Memorial.Api.Modules.Identity.Infrastructure;

public sealed class CommonPasswordValidator : IPasswordValidator<ApplicationUser>
{
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password123456", "123456789012345", "qwertyuiop12345", "passwordpassword",
        "111111111111111", "adminadminadmin", "123456789abcdef", "123456789123456",
        "qwertyqwerty123", "qwerty123456789", "password1234567", "password12345678",
        "iloveyouiloveyou", "letmeinletmein123", "welcome12345678", "welcome123456789",
        "administrator123", "admin1234567890", "rootrootrootroot", "toortoortoortoor",
        "abc123abc123abc", "abcd1234abcd123", "aaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbb",
        "000000000000000", "987654321098765", "123443211234321", "qazwsxqazwsxqaz",
        "qazwsxedcrfv123", "1q2w3e4r5t6y7u8", "1qaz2wsx3edc4rf", "zaq12wsxzaq12wsx",
        "passw0rdpassw0rd", "p@ssw0rdp@ssw0rd", "password!password!", "changeme1234567",
        "changeme12345678", "secretsecret123", "secret123456789", "memorial1234567",
        "memorial12345678", "default12345678", "defaultpassword", "testtesttest123",
        "testing123456789", "useruseruser123", "loginlogin12345", "master123456789",
        "dragon123456789", "monkey123456789", "football1234567", "baseball1234567",
        "sunshine1234567", "princess1234567", "trustno1trustno1", "whatever1234567",
        "freedom12345678", "superman1234567", "computer1234567", "internet1234567",
        "helloworld12345", "correcthorsebatt", "qwertyuiopasdfg", "asdfghjkl12345"
    };

    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        if (password is null)
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordRequired",
                Description = "Пароль обязателен."
            }));
        }

        var errors = new List<IdentityError>();
        if (password.Length > 128)
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordTooLong",
                Description = "Пароль не должен превышать 128 символов."
            });
        }

        if (CommonPasswords.Contains(password.Trim()))
        {
            errors.Add(new IdentityError
            {
                Code = "CommonPassword",
                Description = "Этот распространённый пароль нельзя использовать."
            });
        }

        if (password.Distinct().Count() < 5)
        {
            errors.Add(new IdentityError
            {
                Code = "PasswordInsufficientVariety",
                Description = "Пароль должен содержать не менее пяти разных символов."
            });
        }

        return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray()));
    }
}
