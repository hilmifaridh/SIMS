using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Modules.Onboarding;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class SchoolProfileController(ISchoolProfileService schoolProfileService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var profile = await schoolProfileService.GetAsync(cancellationToken);
        return View(profile);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(SchoolProfileRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Index", request);
        }

        try
        {
            await schoolProfileService.UpdateAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Profil sekolah berhasil diperbarui.";
            return RedirectToAction(nameof(Index));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("Index", request);
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("Index", request);
        }
    }
}
