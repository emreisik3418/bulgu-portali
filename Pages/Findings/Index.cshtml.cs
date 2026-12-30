using System.Globalization;
using System.Text;
using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.RichText;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace BulguPortal.Pages.Findings;

public class IndexModel(IFindingRepository repository, LookupStore lookups) : PageModel
{
    private static readonly CompareInfo TrCompare = new CultureInfo("tr-TR").CompareInfo;

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    /// <summary>Boş: aktif bulgular, "all": tümü, ya da bir aşama adı.</summary>
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }

    [BindProperty(SupportsGet = true)] public string? Type { get; set; }
    [BindProperty(SupportsGet = true)] public string? Product { get; set; }
    [BindProperty(SupportsGet = true)] public string? Platform { get; set; }
    [BindProperty(SupportsGet = true)] public string? Priority { get; set; }
    [BindProperty(SupportsGet = true)] public bool Mine { get; set; }

    /// <summary>Sorumlu kullanıcı adı (DOMAIN\kullanici); "-" atanmamış bulgular.</summary>
    [BindProperty(SupportsGet = true)] public string? Assignee { get; set; }

    public List<Finding> Items { get; private set; } = new();

    /// <summary>Sorumlu filtresinde gösterilecek kişiler (kayıtlarda geçenler).</summary>
    public List<UserRef> AssigneeOptions { get; private set; } = new();

    /// <summary>Tablonun üstünde kaldırılabilir etiket olarak gösterilen etkin filtreler.</summary>
    public List<(string Label, string[] Keys)> ActiveFilters
    {
        get
        {
            var list = new List<(string, string[])>();
            if (!string.IsNullOrWhiteSpace(Q)) list.Add(($"Arama: \"{Q}\"", ["q"]));
            if (!string.IsNullOrWhiteSpace(Type)) list.Add(($"Tip: {Type}", ["type"]));
            if (!string.IsNullOrWhiteSpace(Product)) list.Add(($"Sayfa: {Product}", ["product"]));
            if (!string.IsNullOrWhiteSpace(Platform)) list.Add(($"Platform: {Platform}", ["platform"]));
            if (!string.IsNullOrWhiteSpace(Priority)) list.Add(($"Öncelik: {Priority}", ["priority"]));
            if (Status == "all") list.Add(("Aşama: tümü", ["status"]));
            else if (Enum.TryParse<FindingStatus>(Status, out var st)) list.Add(($"Aşama: {st.ToDisplay()}", ["status"]));
            if (Mine) list.Add(("Bana ait", ["mine"]));
            if (Assignee == "-") list.Add(("Sorumlu: atanmamış", ["assignee"]));
            else if (!string.IsNullOrWhiteSpace(Assignee))
                list.Add(($"Sorumlu: {AssigneeOptions.FirstOrDefault(u => u.Is(Assignee))?.ToString() ?? Assignee}", ["assignee"]));
            return list;
        }
    }

    /// <summary>Verilen filtreler çıkarılmış adres parametreleri.</summary>
    public Dictionary<string, string> Without(params string[] keys)
    {
        var d = RouteValues;
        foreach (var k in keys) d.Remove(k);
        return d.Where(kv => kv.Value.Length > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
    }
    public LookupSettings Lookups => lookups.Current;

    public Dictionary<string, string> RouteValues => new()
    {
        ["q"] = Q ?? "",
        ["status"] = Status ?? "",
        ["type"] = Type ?? "",
        ["product"] = Product ?? "",
        ["platform"] = Platform ?? "",
        ["priority"] = Priority ?? "",
        ["mine"] = Mine ? "true" : "",
        ["assignee"] = Assignee ?? ""
    };

    public async Task OnGetAsync() => Items = await QueryAsync();

    /// <summary>Filtrelenmiş listeyi Excel'in Türkçe ayarlarıyla açılan CSV olarak indirir.</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var items = await QueryAsync();
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', new[] { "Bulgu No", "Başlık", "Açıklama", "Tip", "Sayfa", "Bileşen", "Platform", "Öncelik", "Aşama", "Sorumlular", "Sorumlu e-postaları", "Açan", "Açılış", "Açık kalma (gün)", "Aksiyon Planı", "Kapanış" }.Select(Csv)));

        var now = DateTime.Now;
        foreach (var f in items)
        {
            sb.AppendLine(string.Join(';', new[]
            {
                f.Id, f.Title, RichTextService.ToPlainText(f.Description),
                f.IssueType ?? "", f.Product ?? "", f.Component ?? "", f.Platform ?? "", f.Priority ?? "", f.Status.ToDisplay(),
                f.AssigneeNames, string.Join(", ", f.Assignees.Select(u => u.Email).Where(e => !string.IsNullOrEmpty(e))), f.CreatedBy.ToString(),
                f.CreatedAt.ToString("dd.MM.yyyy"), f.Status == FindingStatus.Taslak ? "" : f.AgeDays(now).ToString(),
                f.ActionPlan ?? "", f.ClosedAt?.ToString("dd.MM.yyyy") ?? ""
            }.Select(Csv)));
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"bulgular-{DateTime.Now:yyyyMMdd-HHmm}.csv");
    }

    private async Task<List<Finding>> QueryAsync()
    {
        var me = User.GetUserName();
        var all = await repository.GetAllAsync();
        AssigneeOptions = all.SelectMany(f => f.Assignees)
            .DistinctBy(u => u.UserName, StringComparer.OrdinalIgnoreCase)
            .OrderBy(u => u.ToString(), StringComparer.Create(new CultureInfo("tr-TR"), true)).ToList();
        IEnumerable<Finding> q = all;

        if (string.IsNullOrEmpty(Status))
            q = q.Where(f => !f.IsFinished);
        else if (Enum.TryParse<FindingStatus>(Status, out var st))
            q = q.Where(f => f.Status == st);
        // "all" → filtre yok

        if (!string.IsNullOrWhiteSpace(Type)) q = q.Where(f => f.IssueType == Type);
        if (!string.IsNullOrWhiteSpace(Product)) q = q.Where(f => f.Product == Product);
        if (!string.IsNullOrWhiteSpace(Platform)) q = q.Where(f => f.Platform == Platform);
        if (!string.IsNullOrWhiteSpace(Priority)) q = q.Where(f => f.Priority == Priority);
        if (Mine) q = q.Where(f => f.IsAssignee(me) || f.CreatedBy.Is(me));
        if (Assignee == "-") q = q.Where(f => f.Assignees.Count == 0);
        else if (!string.IsNullOrWhiteSpace(Assignee)) q = q.Where(f => f.IsAssignee(Assignee));

        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Q.Trim();
            q = q.Where(f => Contains(f.Id, term) || Contains(f.Title, term) || Contains(RichTextService.ToPlainText(f.Description), term) ||
                             Contains(f.Product, term) || Contains(f.Component, term) ||
                             Contains(f.AssigneeNames, term));
        }

        return q.OrderBy(f => f.IsFinished)
                .ThenByDescending(f => f.CreatedAt)
                .ThenBy(f => f.Id)
                .ToList();
    }

    // Türkçe büyük/küçük harf duyarsız arama (İ/i, I/ı doğru eşleşir).
    private static bool Contains(string? text, string term) =>
        !string.IsNullOrEmpty(text) && TrCompare.IndexOf(text, term, CompareOptions.IgnoreCase) >= 0;

    private static string Csv(string value)
    {
        value = value.Replace("\r", " ").Replace("\n", " ");
        // Excel formül enjeksiyonuna karşı
        if (value.Length > 0 && "=+-@".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
