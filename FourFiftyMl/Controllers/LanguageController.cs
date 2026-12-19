using Microsoft.AspNetCore.Mvc;

namespace FourFiftyMl.Controllers;

public class LanguageController : Controller
{
    [HttpGet]
    public IActionResult Set(string lang, string? returnUrl)
    {
        Response.Cookies.Append("lang", lang == "bn" ? "bn" : "en", new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.AddYears(1),
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}