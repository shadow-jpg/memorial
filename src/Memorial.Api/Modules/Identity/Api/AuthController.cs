using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Infrastructure.Security;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Identity.Api;

[ApiController]
[Route("api/v1/auth")]
[ServiceFilter(typeof(AuthAccountRateLimitFilter))]
public sealed class AuthController(
    IAntiforgery antiforgery,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    MemorialDbContext dbContext,
    AuthEmailService emailService,
    AuthSessionService sessionService,
    OneTimeTokenService tokenService) : ControllerBase
{
    private const string ConfirmationMessage = "Если адрес можно зарегистрировать, письмо с подтверждением отправлено.";
    private const string ResetMessage = "Если аккаунт существует, письмо для восстановления отправлено.";

    [AllowAnonymous]
    [HttpGet("antiforgery")]
    public ActionResult<AntiforgeryResponse> GetAntiforgeryToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new AntiforgeryResponse(tokens.RequestToken ?? string.Empty));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Проверьте данные регистрации.",
                Detail = "Отображаемое имя обязательно."
            });
        }

        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return RegistrationAccepted();
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            DisplayName = request.DisplayName.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                return RegistrationAccepted();
            }

            return IdentityValidationProblem(result);
        }

        var roleResult = await userManager.AddToRoleAsync(user, MemorialRoles.User);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException("Could not assign the default user role.");
        }

        await emailService.SendConfirmationAsync(user, cancellationToken);
        return RegistrationAccepted();
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            return InvalidEmailToken();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return InvalidEmailToken();
        }

        if (user.EmailConfirmed)
        {
            return Ok(new ConfirmEmailResponse(true, "Email уже подтверждён."));
        }

        var result = await userManager.ConfirmEmailAsync(user, request.Token);
        if (!result.Succeeded)
        {
            return InvalidEmailToken();
        }

        return Ok(new ConfirmEmailResponse(true, "Email подтверждён."));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation(EmailRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null && !user.EmailConfirmed)
        {
            await emailService.SendConfirmationAsync(user, cancellationToken);
        }

        return Accepted(new MessageResponse(ConfirmationMessage));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || await userManager.IsLockedOutAsync(user))
        {
            return InvalidCredentials();
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user);
            return InvalidCredentials();
        }

        await userManager.ResetAccessFailedCountAsync(user);
        if (!user.EmailConfirmed)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Подтвердите email.",
                Detail = "Подтвердите email перед входом в аккаунт.",
                Extensions = { ["code"] = "email_not_confirmed" }
            });
        }

        var roles = await userManager.GetRolesAsync(user);
        if (user.TwoFactorEnabled || roles.Any(MemorialRoles.RequiresMfa))
        {
            var ticket = await tokenService.CreateAsync(
                user.Id,
                OneTimeTokenService.MfaPurpose,
                TimeSpan.FromMinutes(5),
                request.RememberMe ? "rememberMe" : null,
                cancellationToken);
            return Ok(new AuthResponse(
                user.TwoFactorEnabled ? "mfaRequired" : "mfaSetupRequired",
                null,
                ticket.Token,
                ticket.ExpiresAt));
        }

        await sessionService.SignInAsync(user, request.RememberMe, HttpContext, cancellationToken);
        return Ok(new AuthResponse("authenticated", AccountResponse.From(user, roles), null, null));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("mfa")]
    public async Task<IActionResult> Mfa(MfaRequest request, CancellationToken cancellationToken)
    {
        var ticket = await tokenService.FindValidAsync(request.Ticket, OneTimeTokenService.MfaPurpose, cancellationToken);
        if (ticket is null)
        {
            return InvalidMfa();
        }

        var user = await userManager.FindByIdAsync(ticket.UserId.ToString());
        if (user is null || !await userManager.VerifyTwoFactorTokenAsync(
                user,
                TokenOptions.DefaultAuthenticatorProvider,
                request.Code))
        {
            return InvalidMfa();
        }

        return await CompleteMfaSignIn(user, ticket, cancellationToken);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("mfa/recovery")]
    public async Task<IActionResult> MfaRecovery(MfaRecoveryRequest request, CancellationToken cancellationToken)
    {
        var ticket = await tokenService.FindValidAsync(request.Ticket, OneTimeTokenService.MfaPurpose, cancellationToken);
        if (ticket is null)
        {
            return InvalidMfa();
        }

        var user = await userManager.FindByIdAsync(ticket.UserId.ToString());
        if (user is null || !(await userManager.RedeemTwoFactorRecoveryCodeAsync(user, request.RecoveryCode)).Succeeded)
        {
            return InvalidMfa();
        }

        return await CompleteMfaSignIn(user, ticket, cancellationToken);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("mfa/setup")]
    public async Task<IActionResult> MfaSetup(MfaSetupRequest request)
    {
        var subject = await ResolveMfaSubject(request.Ticket);
        if (subject?.User is null)
        {
            return Unauthorized();
        }

        var sharedKey = await userManager.GetAuthenticatorKeyAsync(subject.User);
        if (string.IsNullOrWhiteSpace(sharedKey))
        {
            var resetResult = await userManager.ResetAuthenticatorKeyAsync(subject.User);
            if (!resetResult.Succeeded)
            {
                throw new InvalidOperationException("Could not initialize the authenticator key.");
            }

            sharedKey = await userManager.GetAuthenticatorKeyAsync(subject.User);
        }

        if (string.IsNullOrWhiteSpace(sharedKey))
        {
            throw new InvalidOperationException("The authenticator key was not generated.");
        }

        var label = Uri.EscapeDataString($"Memorial:{subject.User.Email ?? subject.User.Id.ToString()}");
        var otpauthUri = $"otpauth://totp/{label}?secret={sharedKey}&issuer=Memorial&digits=6";
        return Ok(new MfaSetupResponse(sharedKey, otpauthUri));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("mfa/enable")]
    public async Task<IActionResult> MfaEnable(MfaEnableRequest request, CancellationToken cancellationToken)
    {
        var subject = await ResolveMfaSubject(request.Ticket);
        if (subject?.User is null)
        {
            return Unauthorized();
        }

        if (!await userManager.VerifyTwoFactorTokenAsync(
                subject.User,
                TokenOptions.DefaultAuthenticatorProvider,
                request.Code))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Неверный код authenticator."
            });
        }

        var enableResult = await userManager.SetTwoFactorEnabledAsync(subject.User, true);
        if (!enableResult.Succeeded)
        {
            throw new InvalidOperationException("Could not enable two-factor authentication.");
        }

        var recoveryCodes = (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(subject.User, 10))?.ToArray() ?? [];
        var roles = await userManager.GetRolesAsync(subject.User);
        if (subject.Ticket is not null)
        {
            if (!await tokenService.ConsumeAsync(subject.Ticket, cancellationToken))
            {
                return InvalidMfa();
            }

            var rememberMe = subject.Ticket.Payload == "rememberMe";
            await sessionService.SignInAsync(subject.User, rememberMe, HttpContext, cancellationToken, mfaVerified: true);
            return Ok(new MfaEnableResponse(
                "authenticated",
                AccountResponse.From(subject.User, roles),
                recoveryCodes));
        }

        await sessionService.RefreshMfaSignInAsync(subject.User, User);
        return Ok(new MfaEnableResponse("enabled", AccountResponse.From(subject.User, roles), recoveryCodes));
    }

    [Authorize]
    [HttpPost("mfa/disable")]
    public async Task<IActionResult> MfaDisable(MfaDisableRequest request)
    {
        var user = await GetCurrentUser();
        if (user is null)
        {
            return Unauthorized();
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Any(MemorialRoles.RequiresMfa))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Администратор или legal reviewer не может отключить MFA."
            });
        }

        if (!await userManager.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, request.Code))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Неверный код authenticator."
            });
        }

        var disableResult = await userManager.SetTwoFactorEnabledAsync(user, false);
        var resetResult = await userManager.ResetAuthenticatorKeyAsync(user);
        if (!disableResult.Succeeded || !resetResult.Succeeded)
        {
            throw new InvalidOperationException("Could not disable two-factor authentication.");
        }

        return Ok(new MfaStatusResponse("disabled"));
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await sessionService.RevokeCurrentAsync(User, cancellationToken);
        await signInManager.SignOutAsync();
        return NoContent();
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null && user.EmailConfirmed)
        {
            await emailService.SendPasswordResetAsync(user, cancellationToken);
        }

        return Accepted(new MessageResponse(ResetMessage));
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            return InvalidResetPassword();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return InvalidResetPassword();
        }

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            return IdentityValidationProblem(result, "Не удалось сбросить пароль.");
        }

        await sessionService.RevokeAllAsync(user.Id, cancellationToken);
        return Ok(new ResetPasswordResponse(true));
    }

    [AllowAnonymous]
    [HttpGet("session")]
    public async Task<IActionResult> Session()
    {
        var user = await GetCurrentUser();
        if (user is null)
        {
            return Ok(new SessionInfoResponse(false, null));
        }

        var roles = await userManager.GetRolesAsync(user);
        return Ok(new SessionInfoResponse(true, AccountResponse.From(user, roles)));
    }

    [Authorize]
    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        Guid.TryParse(User.FindFirstValue("session_id"), out var currentSessionId);
        var now = DateTimeOffset.UtcNow;
        var sessions = await dbContext.Set<UserSession>()
            .Where(session => session.UserId == userId && session.RevokedAt == null && session.ExpiresAt > now)
            .OrderByDescending(session => session.LastSeenAt)
            .ToArrayAsync(cancellationToken);
        return Ok(sessions.Select(session => new UserSessionResponse(
            session.Id,
            session.CreatedAt,
            session.LastSeenAt,
            session.ExpiresAt,
            session.Id == currentSessionId,
            session.UserAgent)));
    }

    [Authorize]
    [HttpPost("sessions/revoke")]
    public async Task<IActionResult> RevokeSession(RevokeSessionRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.SessionId, out var sessionId) ||
            !Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return NotFound();
        }

        var session = await dbContext.Set<UserSession>().SingleOrDefaultAsync(
            candidate => candidate.Id == sessionId,
            cancellationToken);
        if (session is null || session.UserId != userId)
        {
            return NotFound();
        }

        session.RevokedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        if (User.FindFirstValue("session_id") == sessionId.ToString())
        {
            await signInManager.SignOutAsync();
        }

        return NoContent();
    }

    [Authorize]
    [EnableRateLimiting("auth")]
    [HttpPost("reauthenticate")]
    public async Task<IActionResult> Reauthenticate(ReauthenticateRequest request, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUser();
        if (user is null)
        {
            return Unauthorized();
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Неверный пароль."
            });
        }

        var token = await tokenService.CreateAsync(
            user.Id,
            OneTimeTokenService.ReauthPurpose,
            TimeSpan.FromMinutes(10),
            cancellationToken: cancellationToken);
        return Ok(new ReauthenticateResponse(token.Token, token.ExpiresAt));
    }

    private IActionResult RegistrationAccepted()
    {
        return Accepted(new RegisterResponse(ConfirmationMessage, true));
    }

    private async Task<IActionResult> CompleteMfaSignIn(
        ApplicationUser user,
        AuthOneTimeToken ticket,
        CancellationToken cancellationToken)
    {
        if (!await tokenService.ConsumeAsync(ticket, cancellationToken))
        {
            return InvalidMfa();
        }

        await sessionService.SignInAsync(user, ticket.Payload == "rememberMe", HttpContext, cancellationToken, mfaVerified: true);
        var roles = await userManager.GetRolesAsync(user);
        return Ok(new AuthResponse("authenticated", AccountResponse.From(user, roles), null, null));
    }

    private async Task<MfaSubject?> ResolveMfaSubject(string? rawTicket)
    {
        if (!string.IsNullOrWhiteSpace(rawTicket))
        {
            var ticket = await tokenService.FindValidAsync(rawTicket, OneTimeTokenService.MfaPurpose);
            if (ticket is null)
            {
                return null;
            }

            var ticketUser = await userManager.FindByIdAsync(ticket.UserId.ToString());
            return ticketUser is null ? null : new MfaSubject(ticketUser, ticket);
        }

        if (User.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var currentUser = await GetCurrentUser();
        return currentUser is null ? null : new MfaSubject(currentUser, null);
    }

    private Task<ApplicationUser?> GetCurrentUser()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return userId is null ? Task.FromResult<ApplicationUser?>(null) : userManager.FindByIdAsync(userId);
    }

    private ObjectResult InvalidCredentials()
    {
        return Unauthorized(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Неверный email или пароль.",
            Detail = "Неверный email или пароль."
        });
    }

    private ObjectResult InvalidMfa()
    {
        return Unauthorized(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Неверный код или билет MFA."
        });
    }

    private BadRequestObjectResult InvalidEmailToken()
    {
        return BadRequest(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Недействительная ссылка подтверждения email."
        });
    }

    private BadRequestObjectResult InvalidResetPassword()
    {
        return BadRequest(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Не удалось сбросить пароль.",
            Detail = "Токен сброса недействителен или истёк."
        });
    }

    private BadRequestObjectResult IdentityValidationProblem(IdentityResult result, string title = "Проверьте данные.")
    {
        var errors = result.Errors
            .GroupBy(error => error.Code)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
        return BadRequest(new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = title,
            Detail = string.Join(" ", result.Errors.Select(error => error.Description))
        });
    }

    private sealed record MfaSubject(ApplicationUser User, AuthOneTimeToken? Ticket);
}
