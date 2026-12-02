using System.DirectoryServices.AccountManagement;
using System.Runtime.Versioning;
using System.Security.Claims;
using System.Text.RegularExpressions;
using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.Users;

public interface IUserDirectory
{
    /// <summary>Oturumdaki kullanıcının adı, görünen adı ve e-postası.</summary>
    UserRef FromPrincipal(ClaimsPrincipal user);

    /// <summary>DOMAIN\kullanici ile kullanıcı bulur; bulunamazsa null.</summary>
    UserRef? Find(string? userName);

    /// <summary>Sorumlu seçimi için ad ile arama.</summary>
    IReadOnlyList<UserRef> Search(string term, string? domain, int max = 15);
}

/// <summary>
/// Kullanıcı bilgilerini Active Directory'den okur (1 saat önbellekli).
/// appsettings'teki StaticUsers önce kontrol edilir; AD'ye erişilemeyen yerel testlerde işe yarar.
/// </summary>
public sealed partial class UserDirectory(
    IOptionsMonitor<DirectoryOptions> options,
    IMemoryCache cache,
    ILogger<UserDirectory> logger) : IUserDirectory
{
    public UserRef FromPrincipal(ClaimsPrincipal user)
    {
        var name = user.GetUserName();
        return Find(name) ?? new UserRef { UserName = name, DisplayName = name };
    }

    public UserRef? Find(string? userName)
    {
        if (string.IsNullOrWhiteSpace(userName)) return null;

        var o = options.CurrentValue;
        userName = userName.Trim();
        if (!userName.Contains('\\') && !string.IsNullOrWhiteSpace(o.DefaultDomain))
            userName = $"{o.DefaultDomain}\\{userName}";

        var st = o.StaticUsers.FirstOrDefault(u => string.Equals(u.UserName, userName, StringComparison.OrdinalIgnoreCase));
        if (st is not null)
            return new UserRef { UserName = st.UserName, DisplayName = st.DisplayName, Email = st.Email };

        if (!o.UseActiveDirectory || !OperatingSystem.IsWindows()) return null;

        var key = "ad:user:" + userName.ToLowerInvariant();
        if (cache.TryGetValue(key, out UserRef? cached)) return cached;

        var found = FindInAd(userName);
        // Bulunamayan/erişilemeyen sonuçları kısa süre önbellekle ki AD geri gelince toparlansın.
        cache.Set(key, found, found is null ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1));
        return found;
    }

    public IReadOnlyList<UserRef> Search(string term, string? domain, int max = 15)
    {
        term = SearchSanitizer().Replace(term ?? "", "").Trim();
        if (term.Length < 2) return [];

        var o = options.CurrentValue;
        var results = o.StaticUsers
            .Where(u => u.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                        u.UserName.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Select(u => new UserRef { UserName = u.UserName, DisplayName = u.DisplayName, Email = u.Email })
            .ToList();

        if (o.UseActiveDirectory && OperatingSystem.IsWindows())
        {
            domain ??= o.DefaultDomain;
            var key = $"ad:search:{domain}:{term.ToLowerInvariant()}";
            if (!cache.TryGetValue(key, out List<UserRef>? ad) || ad is null)
            {
                ad = SearchInAd(term, domain, max);
                cache.Set(key, ad, TimeSpan.FromMinutes(10));
            }
            results.AddRange(ad);
        }

        return results
            .DistinctBy(u => u.UserName, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    [SupportedOSPlatform("windows")]
    private UserRef? FindInAd(string userName)
    {
        try
        {
            using var ctx = new PrincipalContext(ContextType.Domain);
            using var p = UserPrincipal.FindByIdentity(ctx, userName);
            if (p is null) return null;

            var domain = userName.Contains('\\') ? userName[..userName.IndexOf('\\')] : options.CurrentValue.DefaultDomain;
            return new UserRef
            {
                UserName = string.IsNullOrEmpty(domain) ? p.SamAccountName : $"{domain}\\{p.SamAccountName}",
                DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? p.SamAccountName : p.DisplayName,
                Email = p.EmailAddress
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AD'de kullanıcı aranamadı: {User}", userName);
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    private List<UserRef> SearchInAd(string term, string? domain, int max)
    {
        var list = new List<UserRef>();
        try
        {
            using var ctx = new PrincipalContext(ContextType.Domain);
            using var filter = new UserPrincipal(ctx) { DisplayName = $"*{term}*", Enabled = true };
            using var searcher = new PrincipalSearcher(filter);
            foreach (var p in searcher.FindAll().OfType<UserPrincipal>().Take(max))
            {
                using (p)
                {
                    list.Add(new UserRef
                    {
                        UserName = string.IsNullOrEmpty(domain) ? p.SamAccountName : $"{domain}\\{p.SamAccountName}",
                        DisplayName = p.DisplayName ?? p.SamAccountName,
                        Email = p.EmailAddress
                    });
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AD araması başarısız: {Term}", term);
        }
        return list;
    }

    // LDAP filtresine özel karakter girmesin diye yalnızca harf, rakam, boşluk, nokta, tire, alt çizgi.
    [GeneratedRegex(@"[^\p{L}\p{N} ._-]")]
    private static partial Regex SearchSanitizer();
}
