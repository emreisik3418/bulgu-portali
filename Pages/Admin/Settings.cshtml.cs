using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Storage;
using BulguPortal.Services.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace BulguPortal.Pages.Admin;

public class ProductForm
{
    public string? Name { get; set; }

    /// <summary>Her satıra bir bileşen.</summary>
    public string? ComponentsText { get; set; }
}

/// <summary>Bulgu formundaki listelerin yönetimi. Yalnızca adminler erişebilir.</summary>
[Authorize(Policy = Policies.Admin)]
public class SettingsModel(
    LookupStore store,
    IFindingRepository repository,
    IUserDirectory directory,
    IMailSender mailSender,
    MailLog mailLog,
    IOptionsMonitor<SmtpOptions> smtp,
    ILogger<SettingsModel> logger) : PageModel
{
    private const int MaxLength = 100;

    [BindProperty] public string? IssueTypesText { get; set; }
    [BindProperty] public string? PlatformsText { get; set; }
    [BindProperty] public string? PrioritiesText { get; set; }
    [BindProperty] public string? UnitsText { get; set; }
    [BindProperty] public string? AssigneeGroup { get; set; }

    /// <summary>Sorumlu grubunun şu anki üyeleri (önizleme).</summary>
    public IReadOnlyList<UserRef> GroupMembers { get; private set; } = [];

    /// <summary>Üye listesinde işaretli bırakılan (sorumlu olarak seçilebilecek) kullanıcılar.</summary>
    [BindProperty] public List<string> IncludedMembers { get; set; } = new();

    /// <summary>Üye listesi hangi grup için gösterildi; grup değiştiyse işaretler yok sayılır.</summary>
    [BindProperty] public string? MembersShownForGroup { get; set; }

    public bool IsExcluded(UserRef u)
    {
        // Hatalı kayıt sonrası sayfa yeniden gösterilirken kullanıcının işaretleri korunur.
        if (HttpMethods.IsPost(Request.Method) && MembersShownForGroup is not null)
            return !IncludedMembers.Contains(u.UserName, StringComparer.OrdinalIgnoreCase);
        return Current.ExcludedAssignees.Contains(u.UserName, StringComparer.OrdinalIgnoreCase);
    }
    [BindProperty] public List<ProductForm> Products { get; set; } = new();

    public LookupSettings Current => store.Current;

    // ---------- SMTP testi ----------
    public SmtpOptions Smtp => smtp.CurrentValue;
    [BindProperty] public string? TestMailTo { get; set; }
    public bool? TestOk { get; private set; }
    public string? TestResult { get; private set; }
    public string? TestHint { get; private set; }

    /// <summary>Alan → (değer → bu değeri kullanan bulgu sayısı). Silmeden önce bilgi vermek için.</summary>
    public Dictionary<string, Dictionary<string, int>> Usage { get; private set; } = new();

    public async Task OnGetAsync()
    {
        TestMailTo ??= directory.FromPrincipal(User).Email;
        FillForm();
        await LoadUsageAsync();
    }

    /// <summary>Kuyruğu beklemeden, doğrudan SMTP'ye test maili gönderir ve sonucu ekranda gösterir.</summary>
    public async Task<IActionResult> OnPostTestMailAsync(CancellationToken ct)
    {
        FillForm();
        await LoadUsageAsync();
        ModelState.Clear();

        var to = TestMailTo?.Trim();
        if (string.IsNullOrEmpty(to) || !to.Contains('@') || to.Contains(' '))
        {
            TestOk = false;
            TestResult = "Geçerli bir e-posta adresi girin.";
            return Page();
        }

        var o = smtp.CurrentValue;
        var me = directory.FromPrincipal(User);
        var body = $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;font-size:14px">
            <p>Bu, Bulgu Portalı'ndan gönderilen bir <b>test mailidir</b>.</p>
            <p>Gönderen: {System.Net.WebUtility.HtmlEncode(me.ToString())}<br>
            Sunucu: {System.Net.WebUtility.HtmlEncode(o.Host)}:{o.Port} · Güvenlik: {System.Net.WebUtility.HtmlEncode(o.Security)}<br>
            Zaman: {DateTime.Now:dd.MM.yyyy HH:mm:ss}</p></div>
            """;

        try
        {
            var item = new MailItem([to], [], "Bulgu Portalı – SMTP test maili", body, null);
            var result = await mailSender.SendAsync(item, ct);
            mailLog.Write(item, true, null, result);
            TestOk = true;
            if (result.Mode == "pickup")
            {
                TestResult = $"Smtp:PickupDirectory dolu olduğu için mail GÖNDERİLMEDİ, klasöre yazıldı: {result.Details}";
                TestHint = "Gerçek gönderim için PickupDirectory değerini boşaltın. Yerelde appsettings.Development.json dosyasındaki değer appsettings.json'dakini geçersiz kılar.";
            }
            else
            {
                TestResult = $"Sunucu maili kabul etti ({to}). Sunucu yanıtı: {result.Details}";
                TestHint = "Mail gelmezse Gereksiz klasörünü kontrol edin; BT ekibi yukarıdaki sunucu yanıtı ve saatle ileti izlemesi (message trace) yapabilir.";
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP testi başarısız");
            TestOk = false;
            var inner = ex.InnerException is null ? "" : $" → {ex.InnerException.Message}";
            TestResult = $"{ex.GetType().Name}: {ex.Message}{inner}";
            TestHint = Hint(ex);
        }
        return Page();
    }

    private static string? Hint(Exception ex)
    {
        var all = (ex.GetType().Name + " " + ex.Message + " " + ex.InnerException?.GetType().Name + " " + ex.InnerException?.Message).ToLowerInvariant();
        if (all.Contains("socket") || all.Contains("timed out") || all.Contains("timeout") || all.Contains("refused") || all.Contains("no such host"))
            return "Sunucuya bağlanılamadı. Host ve Port değerlerini, ayrıca bu makineden SMTP sunucusuna ağ erişimi (firewall) olup olmadığını kontrol edin.";
        if (all.Contains("ssl") || all.Contains("tls") || all.Contains("certificate") || all.Contains("handshake"))
            return "Şifreli bağlantı kurulamadı. Port 25 için Security'yi 'None', 587 için 'StartTls', 465 için 'SslOnConnect' deneyin.";
        if (all.Contains("relay") || all.Contains("5.7.1") || all.Contains("not permitted") || all.Contains("unable to relay"))
            return "Sunucu bu makineden kimlik doğrulamasız gönderime (relay) izin vermiyor. BT ekibinden bu makinenin/sunucunun IP adresini SMTP relay izin listesine eklemelerini isteyin.";
        if (all.Contains("authentication") || all.Contains("5.7.57") || all.Contains("5.7.0"))
            return "Sunucu kimlik doğrulama istiyor. Smtp:UserName ve Password değerleri gerekebilir.";
        if (all.Contains("sender") || all.Contains("5.1.") || all.Contains("from"))
            return "Gönderen (FromAddress) veya alıcı adresi sunucu tarafından reddedildi. FromAddress'in relay'de izinli bir adres olduğunu kontrol edin.";
        return null;
    }

    private void FillForm()
    {
        var s = store.Current;
        IssueTypesText = Join(s.IssueTypes);
        PlatformsText = Join(s.Platforms);
        PrioritiesText = Join(s.Priorities);
        UnitsText = Join(s.Units);
        AssigneeGroup = s.AssigneeGroup;
        GroupMembers = directory.GetGroupMembers(s.AssigneeGroup);
        Products = s.Products.Select(p => new ProductForm { Name = p.Name, ComponentsText = Join(p.Components) }).ToList();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var settings = new LookupSettings
        {
            IssueTypes = ParseList(IssueTypesText, nameof(IssueTypesText), "Tip"),
            Platforms = ParseList(PlatformsText, nameof(PlatformsText), "Platform"),
            Priorities = ParseList(PrioritiesText, nameof(PrioritiesText), "Öncelik"),
            Units = ParseList(UnitsText, nameof(UnitsText), "Birim"),
            AssigneeGroup = string.IsNullOrWhiteSpace(AssigneeGroup) ? null : AssigneeGroup.Trim()
        };

        // Grup değiştiyse veya yeniden kontrol isteniyorsa önbelleği temizleyip üyeleri yeniden oku.
        if (settings.AssigneeGroup is not null)
        {
            directory.InvalidateGroup(settings.AssigneeGroup);
            GroupMembers = directory.GetGroupMembers(settings.AssigneeGroup);
            if (GroupMembers.Count == 0)
                ModelState.AddModelError(nameof(AssigneeGroup),
                    $"'{settings.AssigneeGroup}' grubu AD'de bulunamadı veya aktif üyesi yok. Grup adını DOMAIN\\GrupAdı biçiminde kontrol edin ya da alanı boş bırakın.");

            // İşaretler yalnızca bu grubun üye listesi sayfada gösterilmişse dikkate alınır.
            var listed = string.Equals(MembersShownForGroup?.Trim(), settings.AssigneeGroup, StringComparison.OrdinalIgnoreCase);
            var sameAsSaved = string.Equals(store.Current.AssigneeGroup, settings.AssigneeGroup, StringComparison.OrdinalIgnoreCase);
            if (listed && GroupMembers.Count > 0)
            {
                // İşareti kaldırılan üyeler listeden çıkarılır; gruptan ayrılmış eski kayıtlar temizlenir.
                settings.ExcludedAssignees = GroupMembers
                    .Where(m => !IncludedMembers.Contains(m.UserName, StringComparer.OrdinalIgnoreCase))
                    .Select(m => m.UserName).ToList();
                if (settings.ExcludedAssignees.Count == GroupMembers.Count)
                    ModelState.AddModelError(nameof(IncludedMembers), "Sorumlu listesinde en az bir kişi kalmalı.");
            }
            else if (sameAsSaved)
            {
                settings.ExcludedAssignees = store.Current.ExcludedAssignees.ToList(); // liste gösterilemedi: mevcut seçim korunur
            }
            // grup değiştiyse liste sıfırlanır (yeni grubun herkesi seçilebilir)
        }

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
