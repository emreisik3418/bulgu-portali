using System.Text.Json;
using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Services.Storage;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.Settings;

/// <summary>Bulgu formundaki açılır listelerin güncel değerleri (Ayarlar sayfasından yönetilir).</summary>
public class LookupSettings
{
    /// <summary>Sorumlu olarak seçilebilecek kişilerin AD grubu. Boşsa herkes isimle aranabilir.</summary>
    public string? AssigneeGroup { get; set; }

    /// <summary>Grupta olduğu hâlde sorumlu listesinde gösterilmeyecek kullanıcılar (DOMAIN\kullanici).</summary>
    public List<string> ExcludedAssignees { get; set; } = new();

    public List<string> IssueTypes { get; set; } = new();
    public List<string> Platforms { get; set; } = new();
    public List<string> Priorities { get; set; } = new();
    public List<string> Units { get; set; } = new();
    public List<ProductOption> Products { get; set; } = new();

    public DateTime? UpdatedAt { get; set; }
    public UserRef? UpdatedBy { get; set; }
}

/// <summary>
/// Listeleri Data/Settings/lookups.json dosyasında saklar.
/// Dosya yoksa ilk değerler appsettings.json → Lookups bölümünden alınır.
/// Okumalar bellekten yapılır; kayıtta nesne bütünüyle değiştirilir (okuyanlar yarım liste görmez).
/// </summary>
public sealed class LookupStore
{
    private readonly string _path;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ILogger<LookupStore> _logger;
    private volatile LookupSettings _current;

    public LookupStore(IOptions<LookupOptions> seed, IOptions<StorageOptions> storage, IWebHostEnvironment env, ILogger<LookupStore> logger)
    {
        _logger = logger;
        var dir = Path.Combine(PathHelper.Resolve(env.ContentRootPath, storage.Value.DataPath), "Settings");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "lookups.json");
        _current = Load() ?? FromSeed(seed.Value);
    }

    public LookupSettings Current => _current;

    public async Task SaveAsync(LookupSettings settings, UserRef by, CancellationToken ct = default)
    {
        settings.UpdatedAt = DateTime.Now;
        settings.UpdatedBy = by;

        await _lock.WaitAsync(ct);
        try
        {
            var tmp = _path + ".tmp";
            await using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(fs, settings, JsonDefaults.Options, ct);
            }
            File.Move(tmp, _path, overwrite: true);
            _current = settings;
            _logger.LogInformation("Liste ayarları {User} tarafından güncellendi", by.UserName);
        }
        finally { _lock.Release(); }
    }

    private LookupSettings? Load()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            return JsonSerializer.Deserialize<LookupSettings>(File.ReadAllText(_path), JsonDefaults.Options);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ayar dosyası okunamadı, appsettings değerleri kullanılıyor: {Path}", _path);
            return null;
        }
    }

    private static LookupSettings FromSeed(LookupOptions o) => new()
    {
        AssigneeGroup = string.IsNullOrWhiteSpace(o.AssigneeGroup) ? null : o.AssigneeGroup.Trim(),
        IssueTypes = o.IssueTypes.ToList(),
        Platforms = o.Platforms.ToList(),
        Priorities = o.Priorities.ToList(),
        Units = o.Units.ToList(),
        Products = o.Products.Select(p => new ProductOption { Name = p.Name, Components = p.Components.ToList() }).ToList()
    };
}
