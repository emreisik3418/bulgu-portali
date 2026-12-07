using System.Text.Json;
using System.Threading.Channels;
using BulguPortal.Options;
using BulguPortal.Services.Storage;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace BulguPortal.Services.Mail;

public sealed record MailItem(
    IReadOnlyList<string> To,
    IReadOnlyList<string> Cc,
    string Subject,
    string HtmlBody,
    string? FindingId);

/// <summary>
/// Mailler isteği bekletmemek için kuyruğa atılır ve arka planda gönderilir.
/// SMTP geçici olarak erişilemezse kullanıcı işlemi yine başarılı olur, hata loglanır.
/// </summary>
public sealed class MailQueue
{
    private readonly Channel<MailItem> _channel = Channel.CreateUnbounded<MailItem>();

    public void Enqueue(MailItem item) => _channel.Writer.TryWrite(item);

    public IAsyncEnumerable<MailItem> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <param name="Mode">"smtp": sunucuya gönderildi, "pickup": gönderilmedi, klasöre .eml olarak yazıldı.</param>
/// <param name="Details">SMTP sunucusunun yanıtı (genellikle kuyruk numarası içerir) veya .eml dosyasının yolu.</param>
public sealed record MailSendResult(string Mode, string? Details);

public interface IMailSender
{
    Task<MailSendResult> SendAsync(MailItem item, CancellationToken ct);
}

public sealed class SmtpMailSender(IOptionsMonitor<SmtpOptions> options, IWebHostEnvironment env) : IMailSender
{
    public async Task<MailSendResult> SendAsync(MailItem item, CancellationToken ct)
    {
        var o = options.CurrentValue;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        foreach (var to in item.To) message.To.Add(MailboxAddress.Parse(to));
        foreach (var cc in item.Cc) message.Cc.Add(MailboxAddress.Parse(cc));
        message.Subject = item.Subject;
        message.Body = new BodyBuilder { HtmlBody = item.HtmlBody }.ToMessageBody();

        // Yerel test: SMTP yerine klasöre .eml yaz (Outlook ile açılabilir).
        if (!string.IsNullOrWhiteSpace(o.PickupDirectory))
        {
            var dir = PathHelper.Resolve(env.ContentRootPath, o.PickupDirectory);
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.eml");
            await message.WriteToAsync(file, ct);
            return new MailSendResult("pickup", file);
        }

        using var client = new SmtpClient { Timeout = 30_000 };
        await client.ConnectAsync(o.Host, o.Port, ParseSecurity(o.Security), ct);
        if (!string.IsNullOrWhiteSpace(o.UserName))
            await client.AuthenticateAsync(o.UserName, o.Password ?? "", ct);
        // Sunucu yanıtı, ör. "2.6.0 <...> Queued mail for delivery" — BT bununla iletiyi izleyebilir.
        var response = await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
        return new MailSendResult("smtp", $"{o.Host}:{o.Port} → {response}");
    }

    /// <summary>
    /// Smtp:Security değeri. "None"/"false"/boş → şifrelemesiz, "true" → Auto (sunucu destekliyorsa TLS),
    /// ayrıca StartTls, StartTlsWhenAvailable, SslOnConnect.
    /// </summary>
    public static SecureSocketOptions ParseSecurity(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "false" or "none" => SecureSocketOptions.None,
        "true" => SecureSocketOptions.Auto,
        _ => Enum.TryParse<SecureSocketOptions>(value, ignoreCase: true, out var s) ? s : SecureSocketOptions.None
    };
}

/// <summary>Gönderilen/başarısız mailleri Data/Logs/mail-yyyy-MM.log dosyasına satır satır yazar.</summary>
public sealed class MailLog
{
    private readonly string _dir;
    private readonly object _sync = new();

    public MailLog(IOptions<StorageOptions> storage, IWebHostEnvironment env)
    {
        _dir = Path.Combine(PathHelper.Resolve(env.ContentRootPath, storage.Value.DataPath), "Logs");
        Directory.CreateDirectory(_dir);
    }

    public void Write(MailItem item, bool success, string? error, MailSendResult? result = null)
    {
        var line = JsonSerializer.Serialize(new
        {
            at = DateTime.Now,
            success,
            findingId = item.FindingId,
            to = item.To,
            cc = item.Cc,
            subject = item.Subject,
            mode = result?.Mode,       // smtp: sunucuya gönderildi · pickup: klasöre yazıldı, gönderilmedi
            details = result?.Details, // sunucu yanıtı / .eml yolu
            error
        }, JsonDefaults.Compact);

        lock (_sync)
        {
            File.AppendAllText(Path.Combine(_dir, $"mail-{DateTime.Now:yyyy-MM}.log"), line + Environment.NewLine);
        }
    }
}

public sealed class MailQueueWorker(
    MailQueue queue,
    IMailSender sender,
    MailLog mailLog,
    IOptionsMonitor<SmtpOptions> options,
    ILogger<MailQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in queue.ReadAllAsync(stoppingToken))
        {
            if (!options.CurrentValue.Enabled)
            {
                mailLog.Write(item, false, "Mail gönderimi kapalı (Smtp:Enabled=false)");
                continue;
            }

            string? lastError = null;
            MailSendResult? result = null;
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    result = await sender.SendAsync(item, stoppingToken);
                    lastError = null;
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                    logger.LogWarning(ex, "Mail gönderilemedi (deneme {Attempt}): {Subject}", attempt, item.Subject);
                    await Task.Delay(TimeSpan.FromSeconds(10 * attempt), stoppingToken);
                }
            }

            mailLog.Write(item, lastError is null, lastError, result);
        }
    }
}
