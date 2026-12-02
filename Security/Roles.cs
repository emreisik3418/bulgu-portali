using System.Security.Claims;
using BulguPortal.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace BulguPortal.Security;

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Denetci = "Denetci";
}

public static class Policies
{
    public const string Admin = "AdminPolicy";
    public const string Denetci = "DenetciPolicy";
}

public static class UserExtensions
{
    /// <summary>DOMAIN\kullanici</summary>
    public static string GetUserName(this ClaimsPrincipal user) => user.Identity?.Name ?? "";

    public static string? GetDomain(this ClaimsPrincipal user)
    {
        var name = user.GetUserName();
        var i = name.IndexOf('\\');
        return i > 0 ? name[..i] : null;
    }

    public static bool IsAdmin(this ClaimsPrincipal user) =>
        user.HasClaim(ClaimTypes.Role, AppRoles.Admin);

    /// <summary>Denetçi (bulgu açan çalışma grubu). Admin de denetçi yetkilerine sahiptir.</summary>
    public static bool IsDenetci(this ClaimsPrincipal user) =>
        user.IsAdmin() || user.HasClaim(ClaimTypes.Role, AppRoles.Denetci);
}

/// <summary>
/// Windows oturumundaki AD grup üyeliklerini uygulama rollerine çevirir.
/// Rol tanımı olmayan her domain kullanıcısı bulguları görebilir, yorum yazabilir
/// ve kendisine atanan bulgularda işlem yapabilir.
/// </summary>
public sealed class AdGroupRoleTransformation(
    IOptionsMonitor<RoleOptions> options,
    ILogger<AdGroupRoleTransformation> logger) : IClaimsTransformation
{
    private const string MarkerClaim = "bulguportal:roles";

    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.HasClaim(c => c.Type == MarkerClaim))
            return Task.FromResult(principal);

        var o = options.CurrentValue;
        var name = principal.Identity.Name ?? "";

        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(MarkerClaim, "1"));

        if (Matches(principal, name, o.AdminGroups, o.AdminUsers))
            identity.AddClaim(new Claim(ClaimTypes.Role, AppRoles.Admin));

        if (Matches(principal, name, o.DenetciGroups, o.DenetciUsers))
            identity.AddClaim(new Claim(ClaimTypes.Role, AppRoles.Denetci));

        principal.AddIdentity(identity);
        return Task.FromResult(principal);
    }

    private bool Matches(ClaimsPrincipal principal, string userName, List<string> groups, List<string> users)
    {
        if (users.Any(u => string.Equals(u, userName, StringComparison.OrdinalIgnoreCase)))
            return true;

        foreach (var group in groups.Where(g => !string.IsNullOrWhiteSpace(g)))
        {
            try
            {
                // Windows kimliğinde grup SID'leri token'da gelir; IsInRole "DOMAIN\Grup" ile kontrol eder.
                if (principal.IsInRole(group))
                    return true;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "AD grubu kontrol edilemedi: {Group}", group);
            }
        }
        return false;
    }
}
