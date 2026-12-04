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

    [BindProperty(SupportsGet = true)] public string? Unit { get; set; }
    [BindProperty(SupportsGet = true)] public string? Type { get; set; }
    [BindProperty(SupportsGet = true)] public string? Product { get; set; }
    [BindProperty(SupportsGet = true)] public string? Platform { get; set; }
    [BindProperty(SupportsGet = true)] public string? Priority { get; set; }
    [BindProperty(SupportsGet = true)] public RiskLevel? Risk { get; set; }
    [BindProperty(SupportsGet = true)] public bool Mine { get; set; }
    [BindProperty(SupportsGet = true)] public bool Overdue { get; set; }

    public List<Finding> Items { get; private set; } = new();
    public IReadOnlyList<string> Units => lookups.Current.Units;
    public LookupSettings Lookups => lookups.Current;

    public Dictionary<string, string> RouteValues => new()
    {
        ["q"] = Q ?? "",
        ["status"] = Status ?? "",
        ["unit"] = Unit ?? "",
        ["type"] = Type ?? "",
        ["product"] = Product ?? "",
        ["platform"] = Platform ?? "",
        ["priority"] = Priority ?? "",
        ["risk"] = Risk?.ToString() ?? "",
        ["mine"] = Mine ? "true" : "",
        ["overdue"] = Overdue ? "true" : ""
    };

    public async Task OnGetAsync() => Items = await QueryAsync();

    /// <summary>Filtrelenmiş listeyi Excel'in Türkçe ayarlarıyla açılan CSV olarak indirir.</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var items = await QueryAsync();
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', new[] { "Bulgu No", "Başlık", "Açıklama", "Tip", "Ürün", "Bileşen", "Platform", "Öncelik", "Birim", "Risk", "Aşama", "Sorumlu", "Sorumlu E-posta", "Açan", "Açılış", "Termin", "Gecikme (gün)", "Aksiyon Planı", "Kapanış" }.Select(Csv)));

        var today = DateOnly.FromDateTime(DateTime.Today);
        foreach (var f in items)
        {
            var late = f.IsOverdue(today) ? (-f.DaysLeft(today)).ToString() : "";
            sb.AppendLine(string.Join(';', new[]
            {
                f.Id, f.Title, RichTextService.ToPlainText(f.Description),
                f.IssueType ?? "", f.Product ?? "", f.Component ?? "", f.Platform ?? "", f.Priority ?? "", f.Unit, f.Risk.ToDisplay(), f.Status.ToDisplay(),
                f.Assignee?.ToString() ?? "", f.Assignee?.Email ?? "", f.CreatedBy.ToString(),
                f.CreatedAt.ToString("dd.MM.yyyy"), f.DueDate.ToString("dd.MM.yyyy"), late,
                f.ActionPlan ?? "", f.ClosedAt?.ToString("dd.MM.yyyy") ?? ""
            }.Select(Csv)));
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"bulgular-{DateTime.Now:yyyyMMdd-HHmm}.csv");
    }

    private async Task<List<Finding>> QueryAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var me = User.GetUserName();
        IEnumerable<Finding> q = await repository.GetAllAsync();

        if (string.IsNullOrEmpty(Status))
            q = q.Where(f => !f.IsFinished);
        else if (Enum.TryParse<FindingStatus>(Status, out var st))
            q = q.Where(f => f.Status == st);
        // "all" → filtre yok

        if (!string.IsNullOrWhiteSpace(Unit)) q = q.Where(f => f.Unit == Unit);
        if (!string.IsNullOrWhiteSpace(Type)) q = q.Where(f => f.IssueType == Type);
        if (!string.IsNullOrWhiteSpace(Product)) q = q.Where(f => f.Product == Product);
        if (!string.IsNullOrWhiteSpace(Platform)) q = q.Where(f => f.Platform == Platform);
        if (!string.IsNullOrWhiteSpace(Priority)) q = q.Where(f => f.Priority == Priority);
        if (Risk is { } r) q = q.Where(f => f.Risk == r);
        if (Mine) q = q.Where(f => f.Assignee?.Is(me) == true || f.CreatedBy.Is(me));
        if (Overdue) q = q.Where(f => f.IsOverdue(today));

        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Q.Trim();
            q = q.Where(f => Contains(f.Id, term) || Contains(f.Title, term) || Contains(RichTextService.ToPlainText(f.Description), term) ||
                             Contains(f.Product, term) || Contains(f.Component, term) ||
                             Contains(f.Assignee?.DisplayName, term) || Contains(f.Unit, term));
        }

        return q.OrderBy(f => f.IsFinished)
                .ThenBy(f => f.DueDate)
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
