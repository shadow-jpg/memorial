using System.ComponentModel.DataAnnotations;
using Memorial.Api.Modules.Identity.Domain;

namespace Memorial.Api.Modules.Identity.Api;

public sealed record AntiforgeryResponse(string Token);

public sealed record AccountResponse(
    Guid UserId,
    string? Email,
    string DisplayName,
    string[] Roles,
    bool EmailConfirmed,
    bool TwoFactorEnabled)
{
    public static AccountResponse From(ApplicationUser user, IEnumerable<string> roles)
    {
        return new AccountResponse(
            user.Id,
            user.Email,
            user.DisplayName,
            roles.ToArray(),
            user.EmailConfirmed,
            user.TwoFactorEnabled);
    }
}

public sealed class RegisterRequest
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;

    [Required, StringLength(100)]
    public string DisplayName { get; init; } = string.Empty;
}

public sealed record RegisterResponse(string Message, bool RequiresEmailConfirmation);

public sealed class ConfirmEmailRequest
{
    [Required]
    public string UserId { get; init; } = string.Empty;

    [Required]
    public string Token { get; init; } = string.Empty;
}

public sealed record ConfirmEmailResponse(bool Confirmed, string Message);

public sealed class EmailRequest
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; init; } = string.Empty;
}

public sealed record MessageResponse(string Message);

public sealed class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

public sealed record AuthResponse(
    string Status,
    AccountResponse? Account,
    string? MfaTicket,
    DateTimeOffset? ExpiresAt);

public sealed class MfaRequest
{
    [Required]
    public string Ticket { get; init; } = string.Empty;

    [Required, StringLength(6, MinimumLength = 6)]
    public string Code { get; init; } = string.Empty;
}

public sealed class MfaRecoveryRequest
{
    [Required]
    public string Ticket { get; init; } = string.Empty;

    [Required]
    public string RecoveryCode { get; init; } = string.Empty;
}

public sealed class MfaSetupRequest
{
    public string? Ticket { get; init; }
}

public sealed record MfaSetupResponse(string SharedKey, string OtpauthUri);

public sealed class MfaEnableRequest
{
    [Required, StringLength(6, MinimumLength = 6)]
    public string Code { get; init; } = string.Empty;

    public string? Ticket { get; init; }
}

public sealed record MfaEnableResponse(string Status, AccountResponse Account, string[]? RecoveryCodes);

public sealed class MfaDisableRequest
{
    [Required, StringLength(6, MinimumLength = 6)]
    public string Code { get; init; } = string.Empty;
}

public sealed record MfaStatusResponse(string Status);

public sealed class ResetPasswordRequest
{
    [Required]
    public string UserId { get; init; } = string.Empty;

    [Required]
    public string Token { get; init; } = string.Empty;

    [Required]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed record ResetPasswordResponse(bool Reset);

public sealed record SessionInfoResponse(bool Authenticated, AccountResponse? Account);

public sealed record UserSessionResponse(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt,
    bool Current,
    string? UserAgent);

public sealed class RevokeSessionRequest
{
    [Required]
    public string SessionId { get; init; } = string.Empty;
}

public sealed class ReauthenticateRequest
{
    [Required]
    public string Password { get; init; } = string.Empty;
}

public sealed record ReauthenticateResponse(string ReauthToken, DateTimeOffset ExpiresAt);

public sealed class TestRoleGrantRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Role { get; init; } = string.Empty;
}
