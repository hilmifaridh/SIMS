using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core.Identity;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Controllers;

public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    SimsDbContext dbContext,
    IDataProtectionProvider dataProtectionProvider,
    TimeProvider timeProvider) : Controller
{
    private readonly IDataProtector ticketProtector =
        dataProtectionProvider.CreateProtector("SIMS.Auth.SchoolSelection.v1");

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? membership = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        if (membership == "inactive")
        {
            ViewData["StatusMessage"] = "Keanggotaan sekolah tidak aktif. Silakan masuk kembali atau hubungi operator sekolah.";
        }

        return View(new LoginViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.FindByEmailAsync(model.Email.Trim());
        var passwordResult = user is null
            ? null
            : await signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
        if (user is null || passwordResult?.Succeeded != true)
        {
            ModelState.AddModelError(string.Empty, "Email atau password tidak valid.");
            model.Password = string.Empty;
            return View(model);
        }

        var now = timeProvider.GetUtcNow();
        await dbContext.LoginChallenges
            .Where(x => x.UserId == user.Id || x.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(cancellationToken);

        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = WebEncoders.Base64UrlEncode(tokenBytes);
        var challenge = new LoginChallenge
        {
            UserId = user.Id,
            TokenHash = Convert.ToHexString(SHA256.HashData(tokenBytes)),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(5)
        };
        dbContext.LoginChallenges.Add(challenge);
        await dbContext.SaveChangesAsync(cancellationToken);

        var schools = await GetActiveSchoolsAsync(user.Id, cancellationToken);
        if (schools.Count == 0)
        {
            dbContext.LoginChallenges.Remove(challenge);
            await dbContext.SaveChangesAsync(cancellationToken);
            ModelState.AddModelError(string.Empty, "Akun ini belum terhubung ke sekolah aktif. Hubungi operator sekolah.");
            model.Password = string.Empty;
            return View(model);
        }

        var ticket = ticketProtector.Protect($"{challenge.Id:N}:{token}");
        return View("SelectSchool", new SelectSchoolViewModel
        {
            Ticket = ticket,
            Schools = schools
        });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SelectSchool(SelectSchoolViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || !TryReadTicket(model.Ticket, out var challengeId, out var tokenBytes))
        {
            return InvalidTicket();
        }

        var challenge = await dbContext.LoginChallenges
            .SingleOrDefaultAsync(x => x.Id == challengeId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (challenge is null || challenge.ExpiresAtUtc <= now ||
            !CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(challenge.TokenHash),
                SHA256.HashData(tokenBytes)))
        {
            return InvalidTicket();
        }

        var membership = await dbContext.SchoolMemberships
            .IgnoreQueryFilters()
            .Where(x => x.Id == model.MembershipId &&
                        x.UserId == challenge.UserId &&
                        x.IsActive &&
                        x.School.IsActive)
            .Select(x => new
            {
                x.Id,
                x.UserId,
                x.SchoolId,
                SchoolName = x.School.Name
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (membership is null)
        {
            var schools = await GetActiveSchoolsAsync(challenge.UserId, cancellationToken);
            ModelState.AddModelError(string.Empty, "Pilih sekolah yang masih aktif dan terhubung dengan akunmu.");
            return View("SelectSchool", new SelectSchoolViewModel { Ticket = model.Ticket, Schools = schools });
        }

        var user = await userManager.FindByIdAsync(challenge.UserId.ToString());
        if (user is null || await userManager.IsLockedOutAsync(user))
        {
            return InvalidTicket();
        }

        dbContext.LoginChallenges.Remove(challenge);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return InvalidTicket();
        }

        await signInManager.SignInWithClaimsAsync(user, isPersistent: false,
        [
            new Claim("school_id", membership.SchoolId.ToString()),
            new Claim("membership_id", membership.Id.ToString())
        ]);

        return RedirectToAction("Index", "Home");
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    private Task<List<SchoolChoiceViewModel>> GetActiveSchoolsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.SchoolMemberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.IsActive && x.School.IsActive)
            .OrderBy(x => x.School.Name)
            .Select(x => new SchoolChoiceViewModel
            {
                MembershipId = x.Id,
                SchoolName = x.School.Name,
                Npsn = x.School.Npsn
            })
            .ToListAsync(cancellationToken);

    private bool TryReadTicket(string ticket, out Guid challengeId, out byte[] tokenBytes)
    {
        challengeId = Guid.Empty;
        tokenBytes = [];
        try
        {
            var payload = ticketProtector.Unprotect(ticket);
            var parts = payload.Split(':', 2);
            if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out challengeId))
            {
                return false;
            }

            tokenBytes = WebEncoders.Base64UrlDecode(parts[1]);
            return tokenBytes.Length == 32;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private IActionResult InvalidTicket()
    {
        ModelState.AddModelError(string.Empty, "Sesi pemilihan sekolah sudah kedaluwarsa. Silakan masuk kembali.");
        return View("Login", new LoginViewModel());
    }
}