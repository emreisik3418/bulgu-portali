using BulguPortal.Options;
using BulguPortal.Services.Mail;
using BulguPortal.Services.Storage;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.Background;

/// <summary>
/// Yarım saatte bir aktif bulguları tarar:
///   - Termine Portal:ReminderDays gün kala (varsayılan 7, 3, 1) sorumluya hatırlatma,
///   - Termin geçtiyse gecikme maili; gecikme sürdükçe haftada bir tekrar.
/// Gönderilen hatırlatma bulgunun SentReminders listesine yazılır, aynı mail iki kez gitmez.
/// Termin uzatılırsa anahtar yeni tarihi içerdiği için hatırlatmalar yeniden başlar.
/// </summary>
public sealed class DeadlineReminderService(
    IFindingRepository repository,
    NotificationService notifications,
    IOptionsMonitor<PortalOptions> options,
    ILogger<DeadlineReminderService> logger) : BackgroundService
{
    private static readonly int[] DefaultDays = [7, 3, 1];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Termin hatırlatma taraması başarısız");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Uygulama kapanıyor.
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        var o = options.CurrentValue;
        if (DateTime.Now.Hour < o.ReminderHour) return;

        var today = DateOnly.FromDateTime(DateTime.Today);
        var days = o.ReminderDays.Count > 0 ? o.ReminderDays.ToArray() : DefaultDays;

        foreach (var f in await repository.GetAllAsync(ct))
        {
            if (!f.IsActive || f.Assignee is null) continue;

            var left = f.DaysLeft(today);
            string? key = null;

            if (left < 0)
            {
                var weeksLate = (-left - 1) / 7; // gecikmenin 1., 8., 15. ... günü
                key = $"gecikme:{f.DueDate:yyyy-MM-dd}:{weeksLate}";
            }
            else if (days.Contains(left))
            {
                key = $"hatirlatma:{left}:{f.DueDate:yyyy-MM-dd}";
            }

            if (key is null || f.SentReminders.Contains(key)) continue;

            var updated = await repository.UpdateAsync(f.Id, x =>
            {
                if (!x.SentReminders.Contains(key)) x.SentReminders.Add(key);
            }, ct: ct);

            if (left < 0) notifications.Overdue(updated, -left);
            else notifications.DueSoon(updated, left);

            logger.LogInformation("Termin bildirimi kuyruğa alındı: {Id} ({Key})", f.Id, key);
        }
    }
}
