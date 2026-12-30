using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BulguPortal.Models;
using BulguPortal.Options;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.Storage;

public interface IFindingRepository
{
    Task<IReadOnlyList<Finding>> GetAllAsync(CancellationToken ct = default);
    Task<Finding?> GetAsync(string id, CancellationToken ct = default);
    Task<Finding> CreateAsync(Finding finding, CancellationToken ct = default);

    /// <summary>
    /// Bulgunun güncel kopyası üzerinde <paramref name="mutate"/> çalıştırır ve kaydeder.
    /// <paramref name="expectedVersion"/> verilirse ve bulgu bu arada başkası tarafından
    /// değiştirildiyse <see cref="ConcurrencyException"/> fırlatır.
    /// </summary>
    Task<Finding> UpdateAsync(string id, Action<Finding> mutate, int? expectedVersion = null, CancellationToken ct = default);
}

public sealed class ConcurrencyException(string message) : Exception(message);

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Türkçe karakterler dosyada okunur kalsın (ç yerine ç).
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Tek satırlık log kayıtları için.</summary>
    public static readonly JsonSerializerOptions Compact = new(Options) { WriteIndented = false };
}

/// <summary>
/// Her bulguyu ayrı JSON dosyasında saklar. Açılışta tüm bulgular belleğe alınır,
/// okumalar bellekten yapılır. Yazmalar tek kilit altında, önce geçici dosyaya yazılıp
/// sonra yer değiştirerek (atomik) yapılır; böylece yarım kalmış dosya oluşmaz.
/// Veri büyürse yalnızca bu sınıf bir SQL implementasyonuyla değiştirilir.
/// </summary>
public sealed class JsonFindingRepository : IFindingRepository, IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, Finding> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _dir;
    private readonly string _prefix;
    private readonly ILogger<JsonFindingRepository> _logger;
    private bool _loaded;

    public JsonFindingRepository(
        IOptions<StorageOptions> storage,
        IOptions<PortalOptions> portal,
        IWebHostEnvironment env,
        ILogger<JsonFindingRepository> logger)
    {
        _dir = Path.Combine(PathHelper.Resolve(env.ContentRootPath, storage.Value.DataPath), "Findings");
        _prefix = string.IsNullOrWhiteSpace(portal.Value.IdPrefix) ? "BLG" : portal.Value.IdPrefix.Trim();
        _logger = logger;
        Directory.CreateDirectory(_dir);
    }

    public async Task<IReadOnlyList<Finding>> GetAllAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            return _items.Values.Select(Clone).ToList();
        }
        finally { _lock.Release(); }
    }

    public async Task<Finding?> GetAsync(string id, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        await _lock.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            return _items.TryGetValue(id, out var f) ? Clone(f) : null;
        }
        finally { _lock.Release(); }
    }

    public async Task<Finding> CreateAsync(Finding finding, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            var copy = Clone(finding);
            copy.Id = NextId();
            copy.Version = 1;
            if (copy.CreatedAt == default) copy.CreatedAt = DateTime.Now;
            copy.UpdatedAt = copy.CreatedAt;

            await WriteAsync(copy, ct);
            _items[copy.Id] = copy;
            return Clone(copy);
        }
        finally { _lock.Release(); }
    }

    public async Task<Finding> UpdateAsync(string id, Action<Finding> mutate, int? expectedVersion = null, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            if (!_items.TryGetValue(id, out var current))
                throw new KeyNotFoundException($"Bulgu bulunamadı: {id}");

            if (expectedVersion.HasValue && current.Version != expectedVersion.Value)
                throw new ConcurrencyException("Bulgu siz düzenlerken başka biri tarafından güncellendi. Sayfayı yenileyip tekrar deneyin.");

            var copy = Clone(current);
            mutate(copy);
            copy.Id = current.Id;
            copy.Version = current.Version + 1;
            copy.UpdatedAt = DateTime.Now;

            await WriteAsync(copy, ct);
            _items[copy.Id] = copy;
            return Clone(copy);
        }
        finally { _lock.Release(); }
    }

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (_loaded) return;

        foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
        {
            try
            {
                await using var fs = File.OpenRead(file);
                var f = await JsonSerializer.DeserializeAsync<Finding>(fs, JsonDefaults.Options, ct);
                if (f is not null && !string.IsNullOrWhiteSpace(f.Id))
                {
                    // Tek sorumlulu eski kayıtlar sorumlu listesine taşınır.
                    if (f.Assignee is not null)
                    {
                        if (!f.IsAssignee(f.Assignee.UserName)) f.Assignees.Insert(0, f.Assignee);
                        f.Assignee = null;
                    }

                    // "Aksiyon planı" aşaması kaldırıldı: bu aşamadaki kayıtlar "Çalışılıyor"a geçer.
                    if (f.Status == FindingStatus.AksiyonPlani) f.Status = FindingStatus.Cozumde;

                    // Termin uzatma aşaması kaldırıldı: bu aşamadaki eski kayıtlar önceki aşamalarına döner.
                    if (f.Status == FindingStatus.TerminUzatmaTalebi)
                    {
                        f.Status = f.StatusBeforeExtension ?? FindingStatus.Acik;
                        f.StatusBeforeExtension = null;
                    }
                    _items[f.Id] = f;
                }
            }
            catch (Exception ex)
            {
                // Bozuk bir dosya portalın tamamını durdurmasın; loglayıp devam ediyoruz.
                _logger.LogError(ex, "Bulgu dosyası okunamadı: {File}", file);
            }
        }

        _loaded = true;
        _logger.LogInformation("{Count} bulgu yüklendi ({Dir})", _items.Count, _dir);
    }

    private string NextId()
    {
        var head = $"{_prefix}-{DateTime.Now.Year}-";
        var max = _items.Keys
            .Where(k => k.StartsWith(head, StringComparison.OrdinalIgnoreCase))
            .Select(k => int.TryParse(k[head.Length..], out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"{head}{max + 1:0000}";
    }

    private async Task WriteAsync(Finding finding, CancellationToken ct)
    {
        var path = Path.Combine(_dir, finding.Id + ".json");
        var tmp = path + ".tmp";

        await using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await JsonSerializer.SerializeAsync(fs, finding, JsonDefaults.Options, ct);
            await fs.FlushAsync(ct);
            fs.Flush(flushToDisk: true);
        }

        File.Move(tmp, path, overwrite: true);
    }

    private static Finding Clone(Finding f) =>
        JsonSerializer.Deserialize<Finding>(JsonSerializer.SerializeToUtf8Bytes(f, JsonDefaults.Options), JsonDefaults.Options)!;

    public void Dispose() => _lock.Dispose();
}
