using BulguPortal.Models;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Users;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BulguPortal.Pages.Findings;

/// <summary>
/// Sorumlu seçimi. Ayarlar'da bir AD grubu tanımlıysa yalnızca o grubun üyeleri seçilebilir
/// (formda açılır liste); tanımlı değilse AD'de isimle arama yapılır.
/// </summary>
public sealed class AssigneeHelper(LookupStore lookups, IUserDirectory directory)
{
    public string? Group => lookups.Current.AssigneeGroup;

    /// <summary>Açılır listede gösterilecek kişiler; grup tanımlı değilse veya üyeleri okunamadıysa null.</summary>
    public IReadOnlyList<UserRef>? Options()
    {
        if (string.IsNullOrWhiteSpace(Group)) return null;
        var excluded = lookups.Current.ExcludedAssignees;
        var members = directory.GetGroupMembers(Group)
            .Where(u => !excluded.Contains(u.UserName, StringComparer.OrdinalIgnoreCase))
            .ToList();
        return members.Count > 0 ? members : null;
    }

    /// <summary>Formdan gelen kullanıcı adını doğrular. Hata varsa ModelState'e ekleyip null döner.</summary>
    public UserRef? Resolve(string? input, IReadOnlyList<UserRef>? options, UserRef? existing, ModelStateDictionary ms)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        if (options is not null)
        {
            var member = options.FirstOrDefault(u => u.Is(input.Trim()));
            if (member is not null) return member;
            if (existing?.Is(input.Trim()) == true) return existing; // gruptan çıkmış eski sorumlu korunur
            ms.AddModelError("Input.AssigneeUserName", $"Seçilen kişi sorumlu listesinde değil ({Group} grubunda değil veya Ayarlar'da listeden çıkarılmış).");
            return null;
        }

        var found = directory.Find(input);
        if (found is null)
            ms.AddModelError("Input.AssigneeUserName", "Kullanıcı Active Directory'de bulunamadı.");
        return found;
    }
}
