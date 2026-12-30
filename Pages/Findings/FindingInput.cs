using System.ComponentModel.DataAnnotations;
using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Services.RichText;
using BulguPortal.Services.Settings;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BulguPortal.Pages.Findings;

/// <summary>Yeni bulgu ve düzenleme formlarının ortak alanları.</summary>
public class FindingInput
{
    [Required(ErrorMessage = "Başlık zorunludur.")]
    [StringLength(200, ErrorMessage = "Başlık en fazla 200 karakter olabilir.")]
    [Display(Name = "Başlık")]
    public string Title { get; set; } = "";

    /// <summary>Editörün HTML çıktısı (yapıştırılan görseller base64 olarak gelir).</summary>
    [Display(Name = "Açıklama")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Tip seçin.")]
    [Display(Name = "Tip")]
    public string? IssueType { get; set; }

    [Required(ErrorMessage = "Platform seçin.")]
    [Display(Name = "Platform")]
    public string? Platform { get; set; }

    /// <summary>Arayüzde "Sayfa" (değerler Ayarlar → Sayfalar ve bileşenler).</summary>
    [Required(ErrorMessage = "Sayfa seçin.")]
    [Display(Name = "Sayfa")]
    public string? Product { get; set; }

    [Display(Name = "Bileşen")]
    public string? Component { get; set; }

    [Required(ErrorMessage = "Öncelik seçin.")]
    [Display(Name = "Öncelik")]
    public string? Priority { get; set; }

    [Display(Name = "Sorumlular")]
    public List<string> AssigneeUserNames { get; set; } = new();

    public static FindingInput From(Finding f) => new()
    {
        Title = f.Title,
        Description = RichTextService.ToHtml(f.Description),
        IssueType = f.IssueType,
        Platform = f.Platform,
        Product = f.Product,
        Component = f.Component,
        Priority = f.Priority,
        AssigneeUserNames = f.Assignees.Select(u => u.UserName).ToList()
    };

    public void ApplyTo(Finding f)
    {
        f.Title = Title.Trim();
        f.IssueType = IssueType;
        f.Platform = Platform;
        f.Product = Product;
        f.Component = string.IsNullOrWhiteSpace(Component) ? null : Component;
        f.Priority = Priority;
    }

    /// <summary>
    /// Seçilen değerlerin ayar listelerinde olduğunu ve bileşenin sayfaya ait olduğunu kontrol eder.
    /// Düzenlemede, listeden sonradan kaldırılmış eski değerler kabul edilir.
    /// </summary>
    public void ValidateLookups(LookupSettings o, ModelStateDictionary ms, Finding? existing = null)
    {
        Check(ms, nameof(IssueType), IssueType, o.IssueTypes, existing?.IssueType, "tip");
        Check(ms, nameof(Platform), Platform, o.Platforms, existing?.Platform, "platform");
        Check(ms, nameof(Priority), Priority, o.Priorities, existing?.Priority, "öncelik");
        Check(ms, nameof(Product), Product, o.Products.Select(p => p.Name).ToList(), existing?.Product, "sayfa");

        var product = o.Products.FirstOrDefault(p => p.Name == Product);
        if (product is null) return;

        if (product.Components.Count == 0)
        {
            Component = null;
        }
        else if (string.IsNullOrWhiteSpace(Component))
        {
            ms.AddModelError($"Input.{nameof(Component)}", "Bileşen seçin.");
        }
        else if (!product.Components.Contains(Component) &&
                 !(existing?.Product == Product && existing?.Component == Component))
        {
            ms.AddModelError($"Input.{nameof(Component)}", "Bileşen seçilen sayfaya ait değil.");
        }
    }

    private static void Check(ModelStateDictionary ms, string field, string? value, List<string> allowed, string? existing, string label)
    {
        if (string.IsNullOrEmpty(value) || allowed.Count == 0 || allowed.Contains(value) || value == existing) return;
        ms.AddModelError($"Input.{field}", $"Geçersiz {label}.");
    }
}
