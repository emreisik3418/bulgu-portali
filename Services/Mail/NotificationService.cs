using System.Net;
using System.Text;
using BulguPortal.Models;
using BulguPortal.Options;
using Microsoft.Extensions.Options;

namespace BulguPortal.Services.Mail;

/// <summary>
/// Hangi olayda kime mail gideceğini belirler. Şablonları değiştirmek için bu sınıfı düzenleyin.
///   - Yayınlama / aşama değişikliği → sorumlu + bulguyu açan (işlemi yapan hariç)
///   - Yorum → sorumlu + bulguyu açan (yorumu yazan hariç)
///   - Sorumlu değişikliği → yeni sorumlu
///   - Termine N gün kala → sorumlu
///   - Termin geçti → sorumlu, bilgi: bulguyu açan + Portal:OverdueCcEmails
/// </summary>
public sealed class NotificationService(MailQueue queue, IOptionsMonitor<PortalOptions> portal)
{
    public void StatusChanged(Finding f, StatusChange change)
    {
        var headline = change.To == FindingStatus.Acik && change.From == FindingStatus.Taslak
            ? "Size yeni bir bulgu atandı"
            : $"{change.Action} (aşama: {change.To.ToDisplay()})";

        Send(f,
            to: [f.Assignee],
            cc: [f.CreatedBy],
            exclude: change.By,
            subject: headline,
            intro: $"<b>{Enc(change.By.ToString())}</b> bulguda şu işlemi yaptı: <b>{Enc(change.Action)}</b>.",
            note: change.Note);
    }

    public void CommentAdded(Finding f, Comment c) =>
        Send(f,
            to: [f.Assignee, f.CreatedBy],
            cc: [],
            exclude: c.Author,
            subject: "Yeni yorum",
            intro: $"<b>{Enc(c.Author.ToString())}</b> bulguya yorum yazdı.",
            note: c.Text);

    public void AssigneeChanged(Finding f, UserRef actor) =>
        Send(f,
            to: [f.Assignee],
            cc: [],
            exclude: actor,
            subject: "Size bir bulgu atandı",
            intro: $"<b>{Enc(actor.ToString())}</b> bu bulgunun sorumlusu olarak sizi atadı.",
            note: null);

    public void DueSoon(Finding f, int daysLeft) =>
        Send(f,
            to: [f.Assignee],
            cc: [],
            exclude: null,
            subject: daysLeft == 0 ? "Termin bugün" : $"Termine {daysLeft} gün kaldı",
            intro: $"Bu bulgunun termini <b>{f.DueDate:dd.MM.yyyy}</b>. Lütfen aşamasını güncelleyin.",
            note: null);

    public void Overdue(Finding f, int daysLate) =>
        Send(f,
            to: [f.Assignee],
            cc: [f.CreatedBy],
            exclude: null,
            subject: $"Termin {daysLate} gün gecikti",
            intro: $"Bu bulgunun termini <b>{f.DueDate:dd.MM.yyyy}</b> tarihinde doldu. Lütfen aksiyon alın veya termin uzatma talep edin.",
            note: null,
            extraCc: portal.CurrentValue.OverdueCcEmails);

    private void Send(Finding f, UserRef?[] to, UserRef?[] cc, UserRef? exclude,
        string subject, string intro, string? note, IEnumerable<string>? extraCc = null)
    {
        static IEnumerable<string> Emails(IEnumerable<UserRef?> users, UserRef? exclude) => users
            .Where(u => u is not null && !string.IsNullOrWhiteSpace(u.Email) && (exclude is null || !u.Is(exclude.UserName)))
            .Select(u => u!.Email!.Trim());

        var toList = Emails(to, exclude).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var ccList = Emails(cc, exclude)
            .Concat(extraCc ?? [])
            .Where(e => e.Contains('@'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(e => !toList.Contains(e, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (toList.Count == 0)
        {
            if (ccList.Count == 0) return;
            toList = ccList;
            ccList = [];
        }

        queue.Enqueue(new MailItem(toList, ccList, $"[{f.Id}] {subject} – {f.Title}", BuildBody(f, intro, note), f.Id));
    }

    private string BuildBody(Finding f, string intro, string? note)
    {
        var url = $"{portal.CurrentValue.BaseUrl.TrimEnd('/')}/Findings/Details/{Uri.EscapeDataString(f.Id)}";
        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#222\">");
        sb.Append($"<p>{intro}</p>");
        if (!string.IsNullOrWhiteSpace(note))
            sb.Append($"<blockquote style=\"border-left:3px solid #1f4e79;margin:8px 0;padding:6px 12px;background:#f4f7fb;white-space:pre-wrap\">{Enc(note)}</blockquote>");

        sb.Append("<table cellpadding=\"6\" style=\"border-collapse:collapse;margin-top:8px\">");
        Row(sb, "Bulgu No", f.Id);
        Row(sb, "Başlık", f.Title);
        Row(sb, "Tip", f.IssueType ?? "-");
        Row(sb, "Ürün / Bileşen", (f.Product ?? "-") + (string.IsNullOrEmpty(f.Component) ? "" : " / " + f.Component));
        Row(sb, "Platform", f.Platform ?? "-");
        Row(sb, "Öncelik", f.Priority ?? "-");
        Row(sb, "Birim", f.Unit);
        Row(sb, "Risk", f.Risk.ToDisplay());
        Row(sb, "Aşama", f.Status.ToDisplay());
        Row(sb, "Sorumlu", f.Assignee?.ToString() ?? "-");
        Row(sb, "Termin", f.DueDate.ToString("dd.MM.yyyy"));
        sb.Append("</table>");

        sb.Append($"<p style=\"margin-top:16px\"><a href=\"{Enc(url)}\" style=\"background:#1f4e79;color:#fff;padding:8px 14px;text-decoration:none;border-radius:4px\">Bulguyu aç</a></p>");
        sb.Append("<p style=\"color:#888;font-size:12px\">Bu mail Bulgu Portalı tarafından otomatik gönderilmiştir.</p></div>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string label, string value) =>
        sb.Append($"<tr><td style=\"color:#666;border-bottom:1px solid #eee\">{label}</td><td style=\"border-bottom:1px solid #eee\"><b>{Enc(value)}</b></td></tr>");

    private static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");
}
