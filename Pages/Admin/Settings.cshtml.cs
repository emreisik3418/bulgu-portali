using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Storage;
using BulguPortal.Services.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BulguPortal.Pages.Admin;

public class ProductForm
{
    public string? Name { get; set; }

    /// <summary>Her satıra bir bileşen.</summary>
    public string? ComponentsText { get; set; }
}

/// <summary>Bulgu formundaki listelerin yönetimi. Yalnızca adminler erişebilir.</summary>
[Authorize(Policy = Policies.Admin)]
public class SettingsModel(LookupStore store, IFindingRepository repository, IUserDirectory directory) : PageModel
{
    private const int MaxLength = 100;

    [BindProperty] public string? IssueTypesText { get; set; }
    [BindProperty] public string? PlatformsText { get; set; }
    [BindProperty] public string? PrioritiesText { get; set; }
    [BindProperty] public string? UnitsText { get; set; }
    [BindProperty] public List<ProductForm> Products { get; set; } = new();

    public LookupSettings Current => store.Current;

    /// <summary>Alan → (değer → bu değeri kullanan bulgu sayısı). Silmeden önce bilgi vermek için.</summary>
    public Dictionary<string, Dictionary<string, int>> Usage { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var s = store.Current;
        IssueTypesText = Join(s.IssueTypes);
        PlatformsText = Join(s.Platforms);
        PrioritiesText = Join(s.Priorities);
        UnitsText = Join(s.Units);
        Products = s.Products.Select(p => new ProductForm { Name = p.Name, ComponentsText = Join(p.Components) }).ToList();
        await LoadUsageAsync();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var settings = new LookupSettings
        {
            IssueTypes = ParseList(IssueTypesText, nameof(IssueTypesText), "Tip"),
            Platforms = ParseList(PlatformsText, nameof(PlatformsText), "Platform"),
            Priorities = ParseList(PrioritiesText, nameof(PrioritiesText), "Öncelik"),
            Units = ParseList(UnitsText, nameof(UnitsText), "Birim")
        };

        // Adı ve bileşeni boş olan satırlar silinmiş kabul edilir.
        Products = Products.Where(p => !string.IsNullOrWhiteSpace(p.Name) || !string.IsNullOrWhiteSpace(p.ComponentsText)).ToList();
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        for (var i = 0; i < Products.Count; i++)
        {
            var p = Products[i];
            var name = p.Name?.Trim() ?? "";
            if (name.Length == 0)
                ModelState.AddModelError($"Products[{i}].Name", "Ürün adı boş olamaz.");
            else if (name.Length > MaxLength)
                ModelState.AddModelError($"Products[{i}].Name", $"Ürün adı en fazla {MaxLength} karakter olabilir.");
            else if (!names.Add(name))
                ModelState.AddModelError($"Products[{i}].Name", $"'{name}' ürünü birden fazla kez tanımlanmış.");

            var components = ParseList(p.ComponentsText, $"Products[{i}].ComponentsText", $"'{name}' bileşenleri", required: false);
            settings.Products.Add(new ProductOption { Name = name, Components = components });
        }
        if (settings.Products.Count == 0)
            ModelState.AddModelError(nameof(Products), "En az bir ürün tanımlayın.");

        if (!ModelState.IsValid)
        {
            await LoadUsageAsync();
            return Page();
        }

        await store.SaveAsync(settings, directory.FromPrincipal(User), ct);
        TempData["Message"] = "Ayarlar kaydedildi. Yeni değerler bulgu formlarında hemen kullanılabilir.";
        return RedirectToPage();
    }

    private List<string> ParseList(string? text, string field, string label, bool required = true)
    {
        var list = new List<string>();
        foreach (var raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var v = raw.Trim();
            if (v.Length == 0) continue;
            if (v.Length > MaxLength)
            {
                ModelState.AddModelError(field, $"{label}: '{v[..20]}…' en fazla {MaxLength} karakter olabilir.");
                continue;
            }
            if (list.Contains(v, StringComparer.CurrentCultureIgnoreCase))
            {
                ModelState.AddModelError(field, $"{label}: '{v}' birden fazla kez yazılmış.");
                continue;
            }
            list.Add(v);
        }
        if (required && list.Count == 0)
            ModelState.AddModelError(field, $"{label} listesi boş olamaz.");
        return list;
    }

    private async Task LoadUsageAsync()
    {
        var all = await repository.GetAllAsync();
        Dictionary<string, int> Count(Func<Finding, string?> selector) => all
            .Select(selector).Where(v => !string.IsNullOrEmpty(v))
            .GroupBy(v => v!).ToDictionary(g => g.Key, g => g.Count());

        Usage = new()
        {
            [nameof(IssueTypesText)] = Count(f => f.IssueType),
            [nameof(PlatformsText)] = Count(f => f.Platform),
            [nameof(PrioritiesText)] = Count(f => f.Priority),
            [nameof(UnitsText)] = Count(f => f.Unit),
            ["Products"] = Count(f => f.Product)
        };
    }

    private static string Join(IEnumerable<string> values) => string.Join("\n", values);
}
