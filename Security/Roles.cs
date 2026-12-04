using System.Security.Claims;
using BulguPortal.Options;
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
/// Kullanıcının AD gruplarını uygulama rollerine çevirir. Giriş anında bir kez çalışır;
/// roller oturum çerezine yazılır. Grup değişikliği bir sonraki girişte geçerli olur.
/// Rol tanımı olmayan her domain kullanıcısı bulguları görebilir, yorum yazabilir
/// ve kendisine atanan bulgularda işlem yapabilir.
/// </summary>
public sealed class RoleResolver(IOptionsMonitor<RoleOptions> options, ILogger<RoleResolver> logger)
{
    /// <param name="userName">DOMAIN\kullanici</param>
    /// <param name="isInGroup">"DOMAIN\Grup" adını alıp kullanıcının o grupta olup olmadığını döner.</param>
    public List<string> Resolve(string userName, Func<string, bool> isInGroup)
    {
        var o = options.CurrentValue;
        var roles = new List<string>();
        if (Matches(userName, isInGroup, o.AdminGroups, o.AdminUsers)) roles.Add(AppRoles.Admin);
        if (Matches(userName, isInGroup, o.DenetciGroups, o.DenetciUsers)) roles.Add(AppRoles.Denetci);
        return roles;
    }

    private bool Matches(string userName, Func<string, bool> isInGroup, List<string> groups, List<string> users)
    {
        // "DOMAIN\sicil" tam eşleşir; domain yazılmadıysa ("sicil") yalnızca kullanıcı adı karşılaştırılır.
        var sam = userName.Contains('\\') ? userName[(userName.IndexOf('\\') + 1)..] : userName;
        if (users.Select(u => u.Trim()).Any(u =>
                string.Equals(u, userName, StringComparison.OrdinalIgnoreCase) ||
                (!u.Contains('\\') && string.Equals(u, sam, StringComparison.OrdinalIgnoreCase))))
            return true;

        foreach (var group in groups.Where(g => !string.IsNullOrWhiteSpace(g)))
        {
            try
            {
                if (isInGroup(group)) return true;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "AD grubu kontrol edilemedi: {Group}", group);
            }
        }
        return false;
    }
}
