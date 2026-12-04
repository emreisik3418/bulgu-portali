using System.Text.RegularExpressions;
using BulguPortal.Models;
using BulguPortal.Options;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.Storage;

public interface IAttachmentStore
{
    /// <summary>Dosya geçerli değilse kullanıcıya gösterilecek hata mesajını döner, geçerliyse null.</summary>
    Task<string?> ValidateAsync(IFormFile file, CancellationToken ct = default);

    Task<Attachment> SaveAsync(string findingId, IFormFile file, UserRef uploadedBy, CancellationToken ct = default);

    /// <summary>Editörden gelen (önceden doğrulanmış) görsel baytlarını kaydeder.</summary>
    Task<Attachment> SaveBytesAsync(string findingId, byte[] bytes, string extension, string originalName,
        UserRef uploadedBy, bool inline, CancellationToken ct = default);

    /// <summary>Görselin diskteki yolu; dosya yoksa null.</summary>
    string? GetPhysicalPath(string findingId, Attachment attachment);

    void Delete(string findingId, Attachment attachment);
}

/// <summary>
/// Görselleri Uploads/{BulguNo}/{guid}.uzanti olarak saklar. Orijinal dosya adı yalnızca
/// JSON'da tutulur; diskte kullanıcının verdiği ad kullanılmaz.
/// </summary>
public sealed partial class LocalAttachmentStore : IAttachmentStore
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp"
    };

    private readonly string _root;
    private readonly StorageOptions _options;

    public LocalAttachmentStore(IOptions<StorageOptions> options, IWebHostEnvironment env)
    {
        _options = options.Value;
        _root = PathHelper.Resolve(env.ContentRootPath, _options.UploadPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<string?> ValidateAsync(IFormFile file, CancellationToken ct = default)
    {
        var name = Path.GetFileName(file.FileName);

        if (file.Length == 0)
            return $"'{name}' boş bir dosya.";

        if (file.Length > _options.MaxFileSizeMb * 1024L * 1024L)
            return $"'{name}' {_options.MaxFileSizeMb} MB sınırını aşıyor.";

        var ext = Path.GetExtension(name);
        if (!ContentTypes.ContainsKey(ext))
            return $"'{name}' desteklenmiyor. Yalnızca JPG, PNG, GIF ve WEBP görseller yüklenebilir.";

        // Uzantı değiştirilmiş dosyaları yakalamak için ilk baytlara bakıyoruz.
        var header = new byte[12];
        await using var s = file.OpenReadStream();
        var read = await s.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        if (!LooksLikeImage(header.AsSpan(0, read)))
            return $"'{name}' geçerli bir görsel dosyası değil.";

        return null;
    }

    public async Task<Attachment> SaveAsync(string findingId, IFormFile file, UserRef uploadedBy, CancellationToken ct = default)
    {
        var error = await ValidateAsync(file, ct);
        if (error is not null) throw new InvalidOperationException(error);

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var id = Guid.NewGuid().ToString("N");
        var storedName = id + ext;
        var dir = Path.Combine(_root, SafeSegment(findingId));
        Directory.CreateDirectory(dir);

        await using (var fs = new FileStream(Path.Combine(dir, storedName), FileMode.CreateNew, FileAccess.Write))
        {
            await file.CopyToAsync(fs, ct);
        }

        return new Attachment
        {
            Id = id,
            OriginalName = Path.GetFileName(file.FileName),
            StoredName = storedName,
            ContentType = ContentTypes[ext],
            Size = file.Length,
            UploadedBy = uploadedBy,
            UploadedAt = DateTime.Now
        };
    }

    public async Task<Attachment> SaveBytesAsync(string findingId, byte[] bytes, string extension, string originalName,
        UserRef uploadedBy, bool inline, CancellationToken ct = default)
    {
        extension = extension.ToLowerInvariant();
        if (!ContentTypes.ContainsKey(extension) || !LooksLikeImage(bytes))
            throw new InvalidOperationException("Geçersiz görsel.");

        var id = Guid.NewGuid().ToString("N");
        var dir = Path.Combine(_root, SafeSegment(findingId));
        Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, id + extension), bytes, ct);

        return new Attachment
        {
            Id = id,
            OriginalName = originalName,
            StoredName = id + extension,
            ContentType = ContentTypes[extension],
            Size = bytes.Length,
            UploadedBy = uploadedBy,
            UploadedAt = DateTime.Now,
            Inline = inline
        };
    }

    public string? GetPhysicalPath(string findingId, Attachment attachment)
    {
        var path = Path.GetFullPath(Path.Combine(_root, SafeSegment(findingId), Path.GetFileName(attachment.StoredName)));
        if (!path.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(path) ? path : null;
    }

    public void Delete(string findingId, Attachment attachment)
    {
        var path = GetPhysicalPath(findingId, attachment);
        if (path is not null) File.Delete(path);
    }

    public static bool LooksLikeImage(ReadOnlySpan<byte> h) =>
        (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) ||                       // JPEG
        (h.Length >= 8 && h[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) || // PNG
        (h.Length >= 4 && h[0] == 'G' && h[1] == 'I' && h[2] == 'F' && h[3] == '8') ||           // GIF
        (h.Length >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' &&
                           h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P');           // WEBP

    private static string SafeSegment(string findingId) =>
        SafeIdRegex().IsMatch(findingId) ? findingId : throw new ArgumentException("Geçersiz bulgu numarası.");

    [GeneratedRegex("^[A-Za-z0-9-]+$")]
    private static partial Regex SafeIdRegex();
}
