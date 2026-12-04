using System.Net;
using System.Text.RegularExpressions;
using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Services.Storage;
using Ganss.Xss;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.RichText;

/// <summary>Editöre yapıştırılmış, henüz kaydedilmemiş (base64) görsel.</summary>
public sealed record InlineImage(string DataUri, byte[] Bytes, string Extension);

/// <summary>
/// Açıklama editörünün (Quill) ürettiği HTML'i işler:
///   1. İçindeki base64 görselleri ayıklar, doğrular ve bulgunun görsel klasörüne kaydeder,
///   2. Görsel adreslerini /files/{bulgu}/{görsel} ile değiştirir,
///   3. HTML'i izin verilen etiketlerle sınırlar (XSS'e karşı); yalnızca portalın kendi görselleri kalır.
/// </summary>
public sealed partial class RichTextService
{
    private const int MaxInlineImages = 30;

    private readonly HtmlSanitizer _sanitizer;
    private readonly IAttachmentStore _store;
    private readonly StorageOptions _storage;

    public RichTextService(IAttachmentStore store, IOptions<StorageOptions> storage)
    {
        _store = store;
        _storage = storage.Value;

        _sanitizer = new HtmlSanitizer();
        Reset(_sanitizer.AllowedTags,
            "p", "br", "strong", "b", "em", "i", "u", "s", "span", "ol", "ul", "li",
            "a", "img", "h1", "h2", "h3", "blockquote", "pre", "code");
        Reset(_sanitizer.AllowedAttributes, "href", "src", "alt", "class", "style", "target", "rel");
        Reset(_sanitizer.AllowedCssProperties, "color", "background-color", "text-align");
        Reset(_sanitizer.AllowedSchemes, "http", "https", "mailto");
        Reset(_sanitizer.AllowedClasses,
            new[] { "ql-ui", "ql-align-center", "ql-align-right", "ql-align-justify" }
                .Concat(Enumerable.Range(1, 8).Select(i => $"ql-indent-{i}")).ToArray());
        // Quill 2 listeleri <li data-list="bullet|ordered"> olarak yazar.
        _sanitizer.AllowDataAttributes = true;
    }

    // ---------- Yardımcılar ----------

    /// <summary>Kayıt HTML mi, yoksa eski sürümden kalan düz metin mi?</summary>
    public static bool IsHtml(string? s) => !string.IsNullOrWhiteSpace(s) && s.TrimStart().StartsWith('<');

    /// <summary>Düz metni editörün anlayacağı paragraflara çevirir.</summary>
    public static string ToHtml(string? stored)
    {
        if (IsHtml(stored)) return stored!;
        var lines = (stored ?? "").Replace("\r\n", "\n").Split('\n');
        return string.Concat(lines.Select(l => l.Length == 0 ? "<p><br></p>" : $"<p>{WebUtility.HtmlEncode(l)}</p>"));
    }

    /// <summary>Arama, Excel çıktısı ve mail için HTML'den düz metin.</summary>
    public static string ToPlainText(string? stored)
    {
        if (!IsHtml(stored)) return stored ?? "";
        var s = BlockEndRegex().Replace(stored!, "\n");
        s = TagRegex().Replace(s, "");
        s = WebUtility.HtmlDecode(s).Replace(' ', ' ');
        return MultiNewlineRegex().Replace(s, "\n\n").Trim();
    }

    /// <summary>Editör boş değil mi (metin veya en az bir görsel)?</summary>
    public static bool HasContent(string? html) =>
        ToPlainText(html).Length > 0 || (html is not null && ImgTagRegex().IsMatch(html));

    /// <summary>Açıklamada geçen portal görsellerinin kimlikleri.</summary>
    public static HashSet<string> ReferencedAttachmentIds(string? html) =>
        FileRefRegex().Matches(html ?? "").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    // ---------- Görseller ----------

    /// <summary>HTML'deki base64 görselleri çözer ve doğrular. Hata varsa kayıt yapılmamalı.</summary>
    public (List<InlineImage> Images, List<string> Errors) ParseInlineImages(string? html)
    {
        var images = new List<InlineImage>();
        var errors = new List<string>();
        if (string.IsNullOrEmpty(html)) return (images, errors);

        var maxBytes = _storage.MaxFileSizeMb * 1024L * 1024L;
        var index = 0;

        foreach (Match m in DataImageRegex().Matches(html))
        {
            var dataUri = m.Groups["uri"].Value;
            if (images.Any(i => i.DataUri == dataUri)) continue; // aynı görsel iki kez yapıştırılmış
            index++;

            var ext = m.Groups["type"].Value.ToLowerInvariant() switch
            {
                "png" => ".png",
                "jpeg" or "jpg" => ".jpg",
                "gif" => ".gif",
                "webp" => ".webp",
                _ => null
            };
            if (ext is null)
            {
                errors.Add($"Açıklamadaki {index}. görselin türü desteklenmiyor (JPG, PNG, GIF, WEBP).");
                continue;
            }

            byte[] bytes;
            try { bytes = Convert.FromBase64String(m.Groups["data"].Value); }
            catch (FormatException)
            {
                errors.Add($"Açıklamadaki {index}. görsel okunamadı.");
                continue;
            }

            if (bytes.Length > maxBytes)
                errors.Add($"Açıklamadaki {index}. görsel {_storage.MaxFileSizeMb} MB sınırını aşıyor.");
            else if (!LocalAttachmentStore.LooksLikeImage(bytes))
                errors.Add($"Açıklamadaki {index}. görsel geçerli bir görsel değil.");
            else
                images.Add(new InlineImage(dataUri, bytes, ext));
        }

        if (images.Count > MaxInlineImages)
            errors.Add($"Açıklamaya en fazla {MaxInlineImages} görsel eklenebilir.");

        return (images, errors);
    }

    /// <summary>
    /// Görselleri bulgunun klasörüne kaydeder, HTML'deki adresleri değiştirir ve HTML'i temizler.
    /// </summary>
    public async Task<(string Html, List<Attachment> Added)> StoreInlineImagesAsync(
        string findingId, string html, IReadOnlyList<InlineImage> images, UserRef by, string pathBase, CancellationToken ct)
    {
        var added = new List<Attachment>();
        var n = 1;
        foreach (var img in images)
        {
            var att = await _store.SaveBytesAsync(findingId, img.Bytes, img.Extension,
                $"aciklama-gorsel-{n++}{img.Extension}", by, inline: true, ct);
            added.Add(att);
            html = html.Replace(img.DataUri, $"{pathBase}/files/{findingId}/{att.Id}");
        }
        return (Sanitize(html, pathBase), added);
    }

    /// <summary>İzin verilmeyen etiket/öznitelikleri ve portal dışı görselleri atar.</summary>
    public string Sanitize(string? html, string pathBase)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var clean = _sanitizer.Sanitize(html);

        var allowedSrc = new Regex($"^{Regex.Escape(pathBase ?? "")}/files/[A-Za-z0-9-]+/[a-f0-9]{{32}}$");
        clean = ImgTagRegex().Replace(clean, m =>
        {
            var src = SrcAttrRegex().Match(m.Value);
            return src.Success && allowedSrc.IsMatch(WebUtility.HtmlDecode(src.Groups[1].Value)) ? m.Value : "";
        });

        return HasContent(clean) ? clean : "";
    }

    private static void Reset(ISet<string> set, params string[] values)
    {
        set.Clear();
        foreach (var v in values) set.Add(v);
    }

    [GeneratedRegex("""src\s*=\s*["'](?<uri>data:image/(?<type>[a-zA-Z0-9.+-]+);base64,(?<data>[A-Za-z0-9+/=\s]+))["']""")]
    private static partial Regex DataImageRegex();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ImgTagRegex();

    [GeneratedRegex("""\bsrc\s*=\s*"([^"]*)"|\bsrc\s*=\s*'([^']*)'""", RegexOptions.IgnoreCase)]
    private static partial Regex SrcAttrRegex();

    [GeneratedRegex(@"/files/[A-Za-z0-9-]+/([a-f0-9]{32})")]
    private static partial Regex FileRefRegex();

    [GeneratedRegex(@"<br\s*/?>|</(p|li|h[1-6]|blockquote|pre)>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEndRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex MultiNewlineRegex();
}
