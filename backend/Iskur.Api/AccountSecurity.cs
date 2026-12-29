using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Iskur.Api;

public static class AccountSecurity
{
    public static string NewTemporaryPassword() => "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string? DefaultRole(IEnumerable<string> roles) =>
        new[] { Roles.Student, Roles.Management, Roles.Head, Roles.Deputy, Roles.Advisor }.FirstOrDefault(roles.Contains);

    public static async Task<ClaimsPrincipal> RolePrincipal(SignInManager<User> signIn, User user, string role)
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var claim in identity.FindAll(identity.RoleClaimType).ToArray()) identity.RemoveClaim(claim);
        identity.AddClaim(new Claim(identity.RoleClaimType, role));
        return principal;
    }

    // Bearer tokens carry exactly one active role. Recheck membership and security stamp
    // on each request so removed roles and reset passwords cannot keep granting access.
    public static async Task Guard(HttpContext context, Func<Task> next)
    {
        if (context.User.Identity?.IsAuthenticated != true || context.Request.Path == "/api/auth/login")
        { await next(); return; }
        var users = context.RequestServices.GetRequiredService<UserManager<User>>();
        var user = await users.GetUserAsync(context.User);
        var active = context.User.FindAll(ClaimTypes.Role).Select(x => x.Value).ToArray();
        var stamp = context.User.FindFirstValue(users.Options.ClaimsIdentity.SecurityStampClaimType);
        if (user is null || active.Length != 1 || !Roles.All.Contains(active[0]) ||
            stamp is null || stamp != await users.GetSecurityStampAsync(user) ||
            !await users.IsInRoleAsync(user, active[0]))
        { context.Response.StatusCode = 401; return; }

        if (user.MustChangePassword)
        {
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            if (!user.TemporaryPasswordConsumed || user.TemporaryPasswordExpiresAt is null ||
                user.TemporaryPasswordExpiresAt <= now)
            { context.Response.StatusCode = 401; return; }
            if (context.Request.Path != "/api/me" && context.Request.Path != "/api/auth/change-password")
            {
                context.Response.StatusCode = 403;
                await context.Response.WriteAsJsonAsync(new { message = "Önce geçici parolanızı değiştirin." });
                return;
            }
        }
        await next();
    }
}

public record SwitchRoleInput([Required] string Role);
public record PasswordChangeInput([Required] string CurrentPassword, [Required, MinLength(10), MaxLength(128)] string NewPassword);

[ApiController, Route("api/auth")]
public class AuthController(SignInManager<User> signIn, TimeProvider clock) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IResult> Login(LoginDto input)
    {
        var users = signIn.UserManager;
        var user = await users.FindByEmailAsync(input.Email);
        if (user is null || user.MustChangePassword &&
            (user.TemporaryPasswordConsumed || user.TemporaryPasswordExpiresAt is null ||
             user.TemporaryPasswordExpiresAt <= clock.GetUtcNow())) return Results.Unauthorized();

        var result = await signIn.CheckPasswordSignInAsync(user, input.Password, true);
        if (!result.Succeeded) return Results.Unauthorized();
        var role = AccountSecurity.DefaultRole(await users.GetRolesAsync(user));
        if (role is null) return Results.Unauthorized();

        if (user.MustChangePassword)
        {
            user.TemporaryPasswordConsumed = true;
            // Optimistic concurrency protects against two simultaneous uses.
            if (!(await users.UpdateAsync(user)).Succeeded) return Results.Unauthorized();
        }
        return await Token(user, role);
    }

    [Authorize, HttpPost("switch-role")]
    public async Task<IResult> SwitchRole(SwitchRoleInput input)
    {
        var user = await signIn.UserManager.GetUserAsync(User);
        if (user is null || !Roles.All.Contains(input.Role) ||
            !await signIn.UserManager.IsInRoleAsync(user, input.Role)) return Results.StatusCode(403);
        return await Token(user, input.Role);
    }

    [Authorize, HttpPost("change-password")]
    public async Task<IResult> ChangePassword(PasswordChangeInput input)
    {
        var users = signIn.UserManager;
        var user = await users.GetUserAsync(User);
        if (user is null) return Results.Unauthorized();
        if (input.CurrentPassword == input.NewPassword)
            return Results.BadRequest(new { message = "Yeni parola önceki paroladan farklı olmalıdır." });

        if (!(await signIn.CheckPasswordSignInAsync(user, input.CurrentPassword, true)).Succeeded)
            return Results.BadRequest(new { message = "Mevcut parola yanlış veya hesap geçici olarak kilitli." });

        // Identity persists these flags with the password hash and rotates the security stamp.
        user.MustChangePassword = false;
        user.TemporaryPasswordConsumed = false;
        user.TemporaryPasswordExpiresAt = null;
        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded)
            return Results.BadRequest(new { message = string.Join(" ", result.Errors.Select(x => x.Description)) });

        return await Token(user, User.FindFirstValue(ClaimTypes.Role)!);
    }

    async Task<IResult> Token(User user, string role)
    {
        Response.Headers.CacheControl = "no-store";
        return Results.SignIn(await AccountSecurity.RolePrincipal(signIn, user, role),
            authenticationScheme: IdentityConstants.BearerScheme);
    }
}

public partial class ApiController
{
    [HttpPost("students/{id:int}/reset-password"), Authorize(Roles = Roles.Management)]
    public async Task<IActionResult> ResetStudentPassword(int id)
    {
        if (!await Can(id)) return Forbid();
        var account = await db.Participations.Where(x => x.Id == id).Select(x => x.Student.User).SingleAsync();
        if (!await users.IsInRoleAsync(account, Roles.Student)) return Forbid();
        var password = AccountSecurity.NewTemporaryPassword();
        await using var tx = await db.Database.BeginTransactionAsync();
        account.MustChangePassword = true;
        account.TemporaryPasswordConsumed = false;
        account.TemporaryPasswordExpiresAt = Now.AddHours(24);
        var result = await users.ResetPasswordAsync(account, await users.GeneratePasswordResetTokenAsync(account), password);
        if (!result.Succeeded) return Invalid(string.Join(" ", result.Errors.Select(x => x.Description)));
        if (!(await users.SetLockoutEndDateAsync(account, null)).Succeeded ||
            !(await users.ResetAccessFailedCountAsync(account)).Succeeded) return Invalid("Hesap kilidi kaldırılamadı.");
        Log("StudentPasswordReset", id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Response.Headers.CacheControl = "no-store";
        return Ok(new { temporaryPassword = password, expiresAt = account.TemporaryPasswordExpiresAt });
    }
}
