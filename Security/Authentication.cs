using System.DirectoryServices.AccountManagement;
using System.Runtime.Versioning;
using System.Security.Claims;
using BulguPortal.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BulguPortal.Security;

public sealed record AdLoginResult(bool Success, string? UserName, IReadOnlyCollection<string> Groups, string? Error)
{
    public static AdLoginResult Fail(string error) => new(false, null, Array.Empty<string>(), error);
}

/// <summary>
/// Giriş sayfasındaki kullanıcı adı / şifreyi Active Directory'ye doğrulatır.
/// Şifre hiçbir yerde saklanmaz veya loglanmaz; yalnızca AD'ye iletilir.
/// </summary>
public sealed class AdAuthenticator(IOptionsMonitor<DirectoryOptions> options, ILogger<AdAuthenticator> logger)
{
    public AdLoginResult Validate(string? input, string? password)
    {
        input = input?.Trim() ?? "";
        if (input.Length == 0 || string.IsNullOrEmpty(password))
            return AdLoginResult.Fail("Kullanıcı adı ve şifre girin.");

        var o = options.CurrentValue;
        string? domain = o.DefaultDomain;
        var sam = input;
        var slash = input.IndexOf('\\');
        if (slash > 0)
        {
            domain = input[..slash];
            sam = input[(slash + 1)..];
        }

        if (!o.UseActiveDirectory || !OperatingSystem.IsWindows())
            return AdLoginResult.Fail("Active Directory doğrulaması bu sunucuda kullanılamıyor. 'Windows oturumumla giriş yap' seçeneğini deneyin.");

        return ValidateWindows(domain, sam, password);
    }

    [SupportedOSPlatform("windows")]
    private AdLoginResult ValidateWindows(string? domain, string sam, string password)
    {
        try
        {
            using var ctx = new PrincipalContext(ContextType.Domain);
            if (!ctx.ValidateCredentials(sam, password, ContextOptions.Negotiate))
                return AdLoginResult.Fail("Kullanıcı adı veya şifre hatalı.");

            using var user = UserPrincipal.FindByIdentity(ctx, sam);
            if (user is null || user.Enabled == false)
                return AdLoginResult.Fail("Hesap bulunamadı veya devre dışı.");

            var prefix = string.IsNullOrWhiteSpace(domain) ? "" : domain + "\\";
            var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                // İç içe (nested) gruplar dahil
                foreach (var g in user.GetAuthorizationGroups())
                    using (g) { if (!string.IsNullOrEmpty(g.SamAccountName)) groups.Add(prefix + g.SamAccountName); }
            }
            catch (Exception ex)
            {
                // Bazı ortamlarda GetAuthorizationGroups hata verebilir; doğrudan üyeliklere düş.
                logger.LogWarning(ex, "Yetki grupları okunamadı, doğrudan gruplar kullanılıyor: {User}", sam);
                foreach (var g in user.GetGroups())
                    using (g) { if (!string.IsNullOrEmpty(g.SamAccountName)) groups.Add(prefix + g.SamAccountName); }
            }

            return new AdLoginResult(true, prefix + user.SamAccountName, groups, null);
        }
        catch (PrincipalServerDownException ex)
        {
            logger.LogError(ex, "AD sunucusuna ulaşılamadı");
            return AdLoginResult.Fail("Active Directory'ye şu an ulaşılamıyor. Biraz sonra tekrar deneyin.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AD girişi başarısız: {User}", sam);
            return AdLoginResult.Fail("Giriş sırasında bir hata oluştu.");
        }
    }
}

/// <summary>
/// Hatalı şifre denemelerini sınırlar. Böylece portal üzerinden yapılan denemeler,
/// kullanıcının AD hesabını kilitlemeden önce durdurulur.
/// </summary>
public sealed class LoginThrottle(IMemoryCache cache)
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private static string Key(string user) => "login:fail:" + user.Trim().ToLowerInvariant();

    public bool IsBlocked(string user) => cache.TryGetValue(Key(user), out int n) && n >= MaxAttempts;

    public void RegisterFailure(string user)
    {
        var key = Key(user);
        var n = cache.TryGetValue(key, out int current) ? current + 1 : 1;
        cache.Set(key, n, Window);
    }

    public void Reset(string user) => cache.Remove(Key(user));
}

/// <summary>Doğrulanmış kullanıcı için oturum çerezini oluşturur.</summary>
public sealed class SignInService(RoleResolver roles)
{
    public async Task SignInAsync(HttpContext http, string userName, Func<string, bool> isInGroup, string method)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, userName),
            new("bulguportal:auth_method", method)
        };
        claims.AddRange(roles.Resolve(userName, isInGroup).Select(r => new Claim(ClaimTypes.Role, r)));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false, IssuedUtc = DateTimeOffset.UtcNow });
    }
}
