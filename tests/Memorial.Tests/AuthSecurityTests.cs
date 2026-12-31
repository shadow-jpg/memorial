using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Api;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Identity.Infrastructure;
using Memorial.Api.Shared.Email;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Memorial.Tests;

public sealed class AuthSecurityTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    private const string Password = "Correct-Horse-42-Blue!";
    private const string NewPassword = "New-Horse-93-Green!";

    [Fact]
    public async Task RegistrationDuplicateReturnsIdenticalAcceptedResponseAndSendsNoSecondEmail()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();

        using var first = await Register(client, email);
        using var duplicate = await Register(client, email);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, duplicate.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await duplicate.Content.ReadAsStringAsync());
        Assert.Single(await GetEmails(client, email));
    }

    [Theory]
    [InlineData("Aa1!short")]
    [InlineData("password1234567")]
    [InlineData("aaaaaaaaaaaaaaa")]
    [InlineData("This-Password-Is-Long-But-Still-Uses-One-Character-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public async Task RegistrationRejectsWeakOrExcessivePasswords(string password)
    {
        using var client = ApiClient.Create(factory);
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = NewEmail(),
            password,
            displayName = "Читатель"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("errors", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RegistrationRejectsInvalidEmail()
    {
        using var client = ApiClient.Create(factory);
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = "not-an-email",
            password = Password,
            displayName = "Читатель"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RegistrationStoresArgon2idPhcHashAndVerifiesOnlyCorrectPassword()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.NotNull(user);
        Assert.StartsWith("$argon2id$", user.PasswordHash);
        Assert.Contains("m=19456", user.PasswordHash);
        Assert.Contains("t=2", user.PasswordHash);
        Assert.Contains("p=1", user.PasswordHash);
        Assert.True(await userManager.CheckPasswordAsync(user, Password));
        Assert.False(await userManager.CheckPasswordAsync(user, "Wrong-Horse-42-Blue!"));
        Assert.True(await userManager.IsInRoleAsync(user, MemorialRoles.User));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-password-hash")]
    [InlineData("AQAAAAIAAYagAAAAEH7mC5r6y4N2z1j3fPbkdf2NotAccepted==")]
    public void Argon2VerifierRejectsMalformedOrForeignHashFormats(string hash)
    {
        var hasher = new Argon2PasswordHasher();
        var result = hasher.VerifyHashedPassword(new ApplicationUser(), hash, Password);
        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public async Task CorrectPasswordWithUnconfirmedEmailReturns403AndNoAuthCookie()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        using var registration = await Register(client, email);

        using var response = await Login(client, email, Password);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(HasAuthCookie(response));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("email_not_confirmed", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/account/me")).StatusCode);
    }

    [Fact]
    public async Task ConfirmationLoginCookieMeAndLogoutCompleteAccountLifecycle()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);

        using var loginResponse = await Login(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Equal("authenticated", auth.Status);
        Assert.Equal(userId, auth.Account!.UserId);
        Assert.Null(auth.MfaTicket);
        var cookie = AuthCookie(loginResponse);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);

        using var meResponse = await client.GetAsync("/api/v1/account/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<AccountResponse>();
        Assert.NotNull(me);
        Assert.True(me.EmailConfirmed);
        Assert.Contains(MemorialRoles.User, me.Roles);
        Assert.False(me.TwoFactorEnabled);

        using var logoutResponse = await client.PostAsync("/api/v1/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);
        using var afterLogout = await client.GetAsync("/api/v1/account/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task InvalidPasswordHasSameProblemForKnownAndUnknownEmail()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);

        using var known = await Login(client, email, "Wrong-Horse-42-Blue!");
        using var unknown = await Login(client, NewEmail(), "Wrong-Horse-42-Blue!");

        Assert.Equal(HttpStatusCode.Unauthorized, known.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        using var knownJson = JsonDocument.Parse(await known.Content.ReadAsStringAsync());
        using var unknownJson = JsonDocument.Parse(await unknown.Content.ReadAsStringAsync());
        Assert.Equal(knownJson.RootElement.GetProperty("title").GetString(), unknownJson.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task FiveFailedPasswordsLockAccountWithoutServerError()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await Login(client, email, "Wrong-Horse-42-Blue!");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await Login(client, email, Password);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.False(HasAuthCookie(locked));
    }

    [Fact]
    public async Task ResendConfirmationAlwaysReturnsSameAcceptedMessage()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        using var registration = await Register(client, email);

        using var existing = await client.PostAsJsonAsync("/api/v1/auth/resend-confirmation", new { email });
        using var missing = await client.PostAsJsonAsync("/api/v1/auth/resend-confirmation", new { email = NewEmail() });

        Assert.Equal(HttpStatusCode.Accepted, existing.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, missing.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await missing.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task InvalidConfirmationTokenReturns400()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        using var registration = await Register(client, email);
        var captured = await LatestEmail(client, email, "Подтверждение");
        var link = ParseLink(captured, "/confirm-email");

        using var response = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new
        {
            userId = link.UserId,
            token = "invalid-token"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ForgotPasswordDoesNotRevealWhetherEmailExists()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);

        using var existing = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        using var missing = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = NewEmail() });

        Assert.Equal(HttpStatusCode.Accepted, existing.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, missing.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await missing.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PasswordResetRevokesSessionsChangesPasswordAndConsumesToken()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);
        using var loginResponse = await Login(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        using var forgot = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        var captured = await LatestEmail(client, email, "Восстановление");
        var link = ParseLink(captured, "/reset-password");

        using var reset = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new
        {
            userId = link.UserId,
            token = link.Token,
            newPassword = NewPassword
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True((await reset.Content.ReadFromJsonAsync<ResetPasswordResponse>())!.Reset);
        Assert.Equal(userId, link.UserId);
        using var oldSession = await client.GetAsync("/api/v1/account/me");
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);

        using var oldPassword = await Login(client, email, Password);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        using var newPassword = await Login(client, email, NewPassword);
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
        using var repeated = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new
        {
            userId = link.UserId,
            token = link.Token,
            newPassword = Password
        });
        Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
    }

    [Fact]
    public async Task MfaRequiresTotpIssuesNoCookieBeforeVerificationAndConsumesTicket()
    {
        using var enrollmentClient = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(enrollmentClient, email);
        using var initialLogin = await Login(enrollmentClient, email, Password);
        Assert.Equal(HttpStatusCode.OK, initialLogin.StatusCode);
        var enrollment = await EnableMfa(enrollmentClient);
        Assert.Equal("enabled", enrollment.Response.Status);
        Assert.Equal(10, enrollment.Response.RecoveryCodes!.Length);
        using var logout = await enrollmentClient.PostAsync("/api/v1/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var mfaClient = ApiClient.Create(factory);
        using var passwordResponse = await Login(mfaClient, email, Password);
        var pending = await passwordResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal("mfaRequired", pending!.Status);
        Assert.NotNull(pending.MfaTicket);
        Assert.Null(pending.Account);
        Assert.False(HasAuthCookie(passwordResponse));
        Assert.Equal(HttpStatusCode.Unauthorized, (await mfaClient.GetAsync("/api/v1/account/me")).StatusCode);

        var wrongCode = WrongTotp(enrollment.SharedKey);
        using var wrong = await mfaClient.PostAsJsonAsync("/api/v1/auth/mfa", new { ticket = pending.MfaTicket, code = wrongCode });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        using var valid = await mfaClient.PostAsJsonAsync("/api/v1/auth/mfa", new
        {
            ticket = pending.MfaTicket,
            code = Totp(enrollment.SharedKey)
        });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal("authenticated", (await valid.Content.ReadFromJsonAsync<AuthResponse>())!.Status);
        Assert.Contains(valid.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("Memorial.Auth="));
        Assert.Equal(HttpStatusCode.OK, (await mfaClient.GetAsync("/api/v1/account/me")).StatusCode);

        using var replay = await mfaClient.PostAsJsonAsync("/api/v1/auth/mfa", new
        {
            ticket = pending.MfaTicket,
            code = Totp(enrollment.SharedKey)
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Fact]
    public async Task RecoveryCodeAuthenticatesOnlyOnce()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var initialLogin = await Login(client, email, Password);
        var enrollment = await EnableMfa(client);
        var recoveryCode = enrollment.Response.RecoveryCodes!.First();
        using var logout = await client.PostAsync("/api/v1/auth/logout");

        using var firstLogin = await Login(client, email, Password);
        var firstTicket = (await firstLogin.Content.ReadFromJsonAsync<AuthResponse>())!.MfaTicket;
        using var recovered = await client.PostAsJsonAsync("/api/v1/auth/mfa/recovery", new
        {
            ticket = firstTicket,
            recoveryCode
        });
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/account/me")).StatusCode);
        using var secondLogout = await client.PostAsync("/api/v1/auth/logout");

        using var secondLogin = await Login(client, email, Password);
        var secondTicket = (await secondLogin.Content.ReadFromJsonAsync<AuthResponse>())!.MfaTicket;
        using var replay = await client.PostAsJsonAsync("/api/v1/auth/mfa/recovery", new
        {
            ticket = secondTicket,
            recoveryCode
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Theory]
    [InlineData(MemorialRoles.Admin)]
    [InlineData(MemorialRoles.LegalReviewer)]
    public async Task PrivilegedRoleMustEnrollMfaBeforeCookieAndCannotDisableIt(string role)
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);
        await AddRole(userId, role);

        using var loginResponse = await Login(client, email, Password);
        var pending = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal("mfaSetupRequired", pending!.Status);
        Assert.False(HasAuthCookie(loginResponse));

        var enrollment = await EnableMfa(client, pending.MfaTicket);
        Assert.Equal("authenticated", enrollment.Response.Status);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/account/me")).StatusCode);
        using var disable = await client.PostAsJsonAsync("/api/v1/auth/mfa/disable", new
        {
            code = Totp(enrollment.SharedKey)
        });
        Assert.Equal(HttpStatusCode.Forbidden, disable.StatusCode);
    }

    [Theory]
    [InlineData(MemorialRoles.Admin)]
    [InlineData(MemorialRoles.LegalReviewer)]
    public async Task PrivilegedRoleWithoutMfaCannotAccessAccountApi(string role)
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await AddRole(userId, role);

        using var me = await client.GetAsync("/api/v1/account/me");
        using var confirmedProfile = await client.GetAsync("/api/v1/account/confirmed-profile");

        Assert.Equal(HttpStatusCode.Forbidden, me.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, confirmedProfile.StatusCode);
    }

    [Fact]
    public async Task PasswordOnlySessionIssuedBeforeMfaEnrollmentCannotUseMfaProtectedApi()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId.ToString());
            user!.TwoFactorEnabled = true;
            Assert.True((await users.UpdateAsync(user)).Succeeded);
        }

        using var protectedResponse = await client.GetAsync("/api/v1/account/me");
        Assert.Equal(HttpStatusCode.Forbidden, protectedResponse.StatusCode);
        using var logout = await client.PostAsync("/api/v1/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    [Fact]
    public async Task RegularUserCanDisableMfaWithValidCode()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var initialLogin = await Login(client, email, Password);
        var enrollment = await EnableMfa(client);

        using var disable = await client.PostAsJsonAsync("/api/v1/auth/mfa/disable", new
        {
            code = Totp(enrollment.SharedKey)
        });
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);
        Assert.Equal("disabled", (await disable.Content.ReadFromJsonAsync<MfaStatusResponse>())!.Status);
        using var logout = await client.PostAsync("/api/v1/auth/logout");
        using var loginAgain = await Login(client, email, Password);
        Assert.Equal("authenticated", (await loginAgain.Content.ReadFromJsonAsync<AuthResponse>())!.Status);
    }

    [Fact]
    public async Task MfaSetupRejectsGuestWithoutTicket()
    {
        using var client = ApiClient.Create(factory);
        using var response = await client.PostAsJsonAsync("/api/v1/auth/mfa/setup", new { ticket = (string?)null });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TwoSessionsAreListedAndRevokingOtherClientTakesEffectImmediately()
    {
        var email = NewEmail();
        using var first = ApiClient.Create(factory);
        using var second = ApiClient.Create(factory);
        await RegisterConfirmed(first, email);
        using var firstLogin = await Login(first, email, Password);
        using var secondLogin = await Login(second, email, Password);
        Assert.Equal(HttpStatusCode.OK, firstLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondLogin.StatusCode);

        var secondSessions = await ReadSessions(second);
        var secondSession = Assert.Single(secondSessions, session => session.Current);
        var firstSessions = await ReadSessions(first);
        Assert.True(firstSessions.Length >= 2);
        Assert.Single(firstSessions, session => session.Current);
        Assert.All(firstSessions, session => Assert.True(session.UserAgent is null || session.UserAgent.Length <= 200));

        using var revoke = await first.PostAsJsonAsync("/api/v1/auth/sessions/revoke", new { sessionId = secondSession.Id });
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/v1/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/account/me")).StatusCode);
    }

    [Fact]
    public async Task UserCannotRevokeAnotherUsersSession()
    {
        using var first = ApiClient.Create(factory);
        using var second = ApiClient.Create(factory);
        var firstEmail = NewEmail();
        await RegisterConfirmed(first, firstEmail);
        var secondEmail = NewEmail();
        await RegisterConfirmed(second, secondEmail);
        using var firstLogin = await Login(first, firstEmail, Password);
        using var secondLogin = await Login(second, secondEmail, Password);
        var secondSession = Assert.Single(await ReadSessions(second));

        using var revoke = await first.PostAsJsonAsync("/api/v1/auth/sessions/revoke", new { sessionId = secondSession.Id });

        Assert.Equal(HttpStatusCode.NotFound, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/v1/account/me")).StatusCode);
    }

    [Fact]
    public async Task RevokingCurrentSessionSignsOutImmediately()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);
        var current = Assert.Single(await ReadSessions(client));

        using var revoke = await client.PostAsJsonAsync("/api/v1/auth/sessions/revoke", new { sessionId = current.Id });

        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/account/me")).StatusCode);
    }

    [Fact]
    public async Task ExpiredServerSessionRejectsStillPresentCookie()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);
        var current = Assert.Single(await ReadSessions(client));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var session = await db.Set<UserSession>().SingleAsync(candidate => candidate.Id == current.Id);
            session.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/account/me")).StatusCode);
    }

    [Fact]
    public async Task ReauthenticationIssuesRandomTokenAndStoresOnlyItsHash()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);

        using var response = await client.PostAsJsonAsync("/api/v1/auth/reauthenticate", new { password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ReauthenticateResponse>();
        Assert.NotNull(payload);
        Assert.True(payload.ReauthToken.Length >= 32);
        Assert.True(payload.ExpiresAt > DateTimeOffset.UtcNow);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var stored = await db.Set<AuthOneTimeToken>().SingleAsync(token =>
            token.UserId == userId && token.Purpose == OneTimeTokenService.ReauthPurpose);
        Assert.Equal(64, stored.TokenHash.Length);
        Assert.DoesNotContain(payload.ReauthToken, stored.TokenHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReauthenticationWithWrongPasswordReturns403()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);

        using var response = await client.PostAsJsonAsync("/api/v1/auth/reauthenticate", new { password = NewPassword });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ConfirmedProfileRequiresGuestAuthenticationAndConfirmedEmail()
    {
        using var client = ApiClient.Create(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/account/confirmed-profile")).StatusCode);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);

        using var response = await client.GetAsync("/api/v1/account/confirmed-profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<AccountResponse>())!.EmailConfirmed);
    }

    [Fact]
    public async Task SessionEndpointReturns200ForGuestAndAuthenticatedAccount()
    {
        using var client = ApiClient.Create(factory);
        var guest = await client.GetAsync("/api/v1/auth/session");
        Assert.Equal(HttpStatusCode.OK, guest.StatusCode);
        Assert.False((await guest.Content.ReadFromJsonAsync<SessionInfoResponse>())!.Authenticated);
        var email = NewEmail();
        await RegisterConfirmed(client, email);
        using var login = await Login(client, email, Password);

        var authenticated = await client.GetAsync("/api/v1/auth/session");

        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
        Assert.True((await authenticated.Content.ReadFromJsonAsync<SessionInfoResponse>())!.Authenticated);
    }

    [Fact]
    public async Task AuthRateLimitReturns429WithRetryAfterButDoesNotLimitGetEndpoints()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var limitedFactory = isolated.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:AuthPermitLimit", "3"));
        using var client = ApiClient.Create(limitedFactory);
        var email = NewEmail();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await Login(client, email, NewPassword);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var limited = await Login(client, email, NewPassword);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(limited.Headers.GetValues("Retry-After").Single()));
        using var getClient = ApiClient.Create(limitedFactory);
        Assert.False(string.IsNullOrWhiteSpace(await getClient.GetAntiforgeryTokenAsync()));
        Assert.Equal(HttpStatusCode.OK, (await getClient.GetAsync("/api/v1/auth/session")).StatusCode);
    }

    [Fact]
    public async Task AuthAccountRateLimitReturns429ForRepeatedRequestsForSameEmail()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var limitedFactory = isolated.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:AccountPermitLimit", "3"));
        using var client = ApiClient.Create(limitedFactory);
        var email = NewEmail();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await Login(client, email, NewPassword);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var limited = await Login(client, email, NewPassword);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(limited.Headers.GetValues("Retry-After").Single()));
    }

    [Fact]
    public async Task GlobalRateLimitReturns429()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var limitedFactory = isolated.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:GlobalPermitLimit", "2"));
        using var client = limitedFactory.CreateClient();

        using var first = await client.GetAsync("/health/live");
        using var second = await client.GetAsync("/health/live");
        using var limited = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
    }

    [Fact]
    public async Task ProductionReturns404ForDevEmailAndRoleGrantEndpoints()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var productionFactory = isolated.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = ApiClient.Create(productionFactory);

        using var emails = await client.GetAsync("/api/v1/dev/captured-emails?to=user%40example.test");
        using var grant = await client.PostAsJsonAsync("/api/v1/dev/test-role-grant", new
        {
            email = "user@example.test",
            role = MemorialRoles.Admin
        });

        Assert.Equal(HttpStatusCode.NotFound, emails.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, grant.StatusCode);
    }

    [Fact]
    public async Task ForwardedHeadersTrustOnlyLoopbackWhenNoProxyIsConfigured()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var forwardedFactory = isolated.WithWebHostBuilder(builder =>
            builder.UseSetting("ForwardedHeaders:Enabled", "true"));
        var options = forwardedFactory.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Contains(IPAddress.Loopback, options.KnownProxies);
        Assert.Contains(IPAddress.IPv6Loopback, options.KnownProxies);
        Assert.Equal(2, options.KnownProxies.Count);
        Assert.Empty(options.KnownIPNetworks);
    }

    [Fact]
    public async Task DevRoleGrantAssignsAllowedRoleToExistingUser()
    {
        using var client = ApiClient.Create(factory);
        var email = NewEmail();
        var userId = await RegisterConfirmed(client, email);

        using var grant = await client.PostAsJsonAsync("/api/v1/dev/test-role-grant", new
        {
            email,
            role = MemorialRoles.Moderator
        });

        Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.True(await userManager.IsInRoleAsync(user!, MemorialRoles.Moderator));
    }

    private static async Task<MemorialApiFactory> CreateIsolatedFactory()
    {
        var isolated = new MemorialApiFactory();
        await isolated.InitializeAsync();
        return isolated;
    }

    private async Task<HttpResponseMessage> Register(ApiClient client, string email)
    {
        return await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password = Password,
            displayName = "Тестовый читатель"
        });
    }

    private async Task<Guid> RegisterConfirmed(ApiClient client, string email)
    {
        using var registration = await Register(client, email);
        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
        var captured = await LatestEmail(client, email, "Подтверждение");
        var link = ParseLink(captured, "/confirm-email");
        using var confirmation = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new
        {
            userId = link.UserId,
            token = link.Token
        });
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        return link.UserId;
    }

    private static Task<HttpResponseMessage> Login(ApiClient client, string email, string password)
    {
        return client.PostAsJsonAsync("/api/v1/auth/login", new { email, password, rememberMe = false });
    }

    private static async Task<CapturedEmail[]> GetEmails(ApiClient client, string email)
    {
        using var response = await client.GetAsync($"/api/v1/dev/captured-emails?to={Uri.EscapeDataString(email)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<CapturedEmail[]>() ?? [];
    }

    private static async Task<CapturedEmail> LatestEmail(ApiClient client, string email, string subject)
    {
        var emails = await GetEmails(client, email);
        return emails.First(email => email.Subject.Contains(subject, StringComparison.Ordinal));
    }

    private static (Guid UserId, string Token) ParseLink(CapturedEmail email, string expectedPath)
    {
        var url = email.TextBody.Split('\n', StringSplitOptions.RemoveEmptyEntries).Single(line => line.StartsWith("http", StringComparison.Ordinal));
        var uri = new Uri(url);
        Assert.Equal(expectedPath, uri.AbsolutePath);
        var query = QueryHelpers.ParseQuery(uri.Query);
        return (Guid.Parse(query["userId"].ToString()), query["token"].ToString());
    }

    private static async Task<UserSessionResponse[]> ReadSessions(ApiClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/sessions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<UserSessionResponse[]>() ?? [];
    }

    private static async Task<MfaEnrollment> EnableMfa(ApiClient client, string? ticket = null)
    {
        using var setupResponse = await client.PostAsJsonAsync("/api/v1/auth/mfa/setup", new { ticket });
        Assert.Equal(HttpStatusCode.OK, setupResponse.StatusCode);
        var setup = await setupResponse.Content.ReadFromJsonAsync<MfaSetupResponse>();
        Assert.NotNull(setup);
        Assert.StartsWith("otpauth://totp/", setup.OtpauthUri);
        using var enableResponse = await client.PostAsJsonAsync("/api/v1/auth/mfa/enable", new
        {
            code = Totp(setup.SharedKey),
            ticket
        });
        Assert.Equal(HttpStatusCode.OK, enableResponse.StatusCode);
        var enabled = await enableResponse.Content.ReadFromJsonAsync<MfaEnableResponse>();
        Assert.NotNull(enabled);
        return new MfaEnrollment(enabled, setup.SharedKey);
    }

    private async Task AddRole(Guid userId, string role)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.NotNull(user);
        var result = await userManager.AddToRoleAsync(user, role);
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Description)));
    }

    private static string Totp(string base32Key, DateTimeOffset? timestamp = null)
    {
        var key = DecodeBase32(base32Key);
        var counter = (timestamp ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 30;
        Span<byte> counterBytes = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counterBytes, counter);
        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes.ToArray());
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) |
                     (hash[offset + 1] << 16) |
                     (hash[offset + 2] << 8) |
                     hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string WrongTotp(string base32Key)
    {
        var valid = Totp(base32Key);
        return ((int.Parse(valid, System.Globalization.CultureInfo.InvariantCulture) + 1) % 1_000_000)
            .ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] DecodeBase32(string value)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = new StringBuilder();
        foreach (var character in value.TrimEnd('=').ToUpperInvariant())
        {
            var index = alphabet.IndexOf(character);
            Assert.True(index >= 0, "Invalid base32 authenticator key.");
            bits.Append(Convert.ToString(index, 2).PadLeft(5, '0'));
        }

        var bytes = new byte[bits.Length / 8];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = Convert.ToByte(bits.ToString(index * 8, 8), 2);
        }

        return bytes;
    }

    private static string NewEmail()
    {
        return $"auth-{Guid.NewGuid():N}@example.test";
    }

    private static bool HasAuthCookie(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Set-Cookie", out var cookies) &&
               cookies.Any(cookie => cookie.StartsWith("Memorial.Auth=", StringComparison.Ordinal));
    }

    private static string AuthCookie(HttpResponseMessage response)
    {
        return response.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("Memorial.Auth="));
    }

    private sealed record MfaEnrollment(MfaEnableResponse Response, string SharedKey);
}
