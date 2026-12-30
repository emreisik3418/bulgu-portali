using BulguPortal.Models;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Users;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BulguPortal.Pages.Findings;

/// <summary>
/// Sorumlu seçimi (birden fazla kişi seçilebilir). Ayarlar'da bir AD grubu tanımlıysa yalnızca o grubun
/// üyeleri seçilebilir (formda işaretli liste); tanımlı değilse AD'de isimle arama yapılır.
/// </summary>
public sealed class AssigneeHelper(LookupStore lookups, IUserDirectory directory)
{
    private const string Field = "Input.AssigneeUserNames";

    public string? Group => lookups.Current.AssigneeGroup;

    /// <summary>Seçilebilecek kişiler; grup tanımlı değilse veya üyeleri okunamadıysa null.</summary>
    public IReadOnlyList<UserRef>? Options()
    {
        if (string.IsNullOrWhiteSpace(Group)) return null;
        var excluded = lookups.Current.ExcludedAssignees;
        var members = directory.GetGroupMembers(Group)
            .Where(u => !excluded.Contains(u.UserName, StringComparer.OrdinalIgnoreCase))
            .ToList();
        return members.Count > 0 ? members : null;
    }

    /// <summary>
    /// Formdan gelen kullanıcı adlarını doğrular. Geçersiz olanlar için ModelState'e hata ekler.
    /// <paramref name="existing"/>: bulgunun mevcut sorumluları (listeden çıkmış olsalar da korunur).
    /// </summary>
    public List<UserRef> Resolve(IEnumerable<string>? input, IReadOnlyList<UserRef>? options,
        IReadOnlyList<UserRef> existing, ModelStateDictionary ms)
    {
        var result = new List<UserRef>();
        var names = (input ?? [])
            .Select(n => n?.Trim())
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var name in names)
        {
            var user = options?.FirstOrDefault(u => u.Is(name))
                       ?? existing.FirstOrDefault(u => u.Is(name))
                       ?? (options is null ? directory.Find(name) : null);

            if (user is null)
            {
                ms.AddModelError(Field, options is null
                    ? $"'{name}' Active Directory'de bulunamadı."
                    : $"'{name}' sorumlu listesinde değil ({Group} grubunda değil veya Ayarlar'da listeden çıkarılmış).");
                continue;
            }
            if (!result.Any(u => u.Is(user.UserName))) result.Add(user);
        }
        return result;
    }
}
