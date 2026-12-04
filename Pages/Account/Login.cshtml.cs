using BulguPortal.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BulguPortal.Pages.Account;

[AllowAnonymous]
public class LoginModel(
    AdAuthenticator authenticator,
    LoginThrottle throttle,
    SignInService signIn,
    ILogger<LoginModel> logger) : PageModel
{
    [BindProperty] public string? UserName { get; set; }
    [BindProperty] public string? Password { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public string? Error { get; private set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(SafeReturnUrl);
        return Page();
    }

    /// <summary>Kullanıcı adı + şifre ile AD doğrulaması.</summary>
    public async Task<IActionResult> OnPostAsync()
    {
        var user = UserName?.Trim() ?? "";

        if (user.Length > 0 && throttle.IsBlocked(user))
        {
            Error = $"Çok fazla hatalı deneme. Hesabınızın kilitlenmemesi için {LoginThrottle.Window.TotalMinutes:0} dakika sonra tekrar deneyin.";
            return Page();
        }

        var result = authenticator.Validate(user, Password);
        Password = null; // sayfaya geri yazılmasın

        if (!result.Success)
        {
            if (user.Length > 0) throttle.RegisterFailure(user);
            logger.LogWarning("Başarısız giriş denemesi: {User}", user);
            Error = result.Error;
            return Page();
        }

        throttle.Reset(user);
        var groups = result.Groups;
        await signIn.SignInAsync(HttpContext, result.UserName!, g => groups.Contains(g, StringComparer.OrdinalIgnoreCase), "password");
        logger.LogInformation("Giriş yapıldı (şifre): {User}", result.UserName);
        return LocalRedirect(SafeReturnUrl);
    }

    /// <summary>
    /// "Windows oturumumla giriş yap": tarayıcı, bilgisayara giriş yapılan hesabı (Kerberos/NTLM)
    /// şifre sormadan iletir. Domain dışındaki bilgisayarlarda tarayıcı şifre penceresi açabilir.
    /// </summary>
    public async Task<IActionResult> OnGetWindowsAsync()
    {
        var auth = await HttpContext.AuthenticateAsync(NegotiateDefaults.AuthenticationScheme);
        if (!auth.Succeeded || auth.Principal?.Identity?.IsAuthenticated != true)
            return Challenge(NegotiateDefaults.AuthenticationScheme);

        var windowsUser = auth.Principal;
        var name = windowsUser.Identity!.Name!;
        await signIn.SignInAsync(HttpContext, name, g => windowsUser.IsInRole(g), "windows");
        logger.LogInformation("Giriş yapıldı (Windows): {User}", name);
        return LocalRedirect(SafeReturnUrl);
    }

    private string SafeReturnUrl =>
        !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : Url.Content("~/");
}
