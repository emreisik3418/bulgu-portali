using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
using BulguPortal.Services.RichText;
using BulguPortal.Services.Storage;
using BulguPortal.Services.Users;
using BulguPortal.Services.Workflow;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace BulguPortal.Pages.Findings;

public class WorkflowForm
{
    public WorkflowAction Action { get; set; }
    public string? Note { get; set; }
    public string? ActionPlan { get; set; }
    public DateOnly? NewDueDate { get; set; }
}

public class DetailsModel(
    IFindingRepository repository,
    IAttachmentStore attachments,
    IUserDirectory directory,
    FindingWorkflow workflow,
    NotificationService notifications,
    RichTextService richText,
    IOptions<StorageOptions> storage) : PageModel
{
    public Finding Finding { get; private set; } = null!;
    public IReadOnlyList<ActionDefinition> Actions { get; private set; } = [];
    public bool CanUpload { get; private set; }
    public bool CanEdit { get; private set; }
    public StorageOptions Storage => storage.Value;

    /// <summary>Gösterim için yeniden temizlenmiş açıklama HTML'i (eski düz metin kayıtlar paragraflara çevrilir).</summary>
    public string DescriptionHtml => richText.Sanitize(RichTextService.ToHtml(Finding.Description), Request.PathBase.Value ?? "");

    /// <summary>Galeride gösterilecek görseller (açıklamaya gömülü olanlar hariç).</summary>
    public IEnumerable<Attachment> GalleryImages => Finding.Attachments.Where(a => !a.Inline).OrderBy(a => a.UploadedAt);

    [BindProperty] public int Version { get; set; }
    [BindProperty] public WorkflowForm Wf { get; set; } = new();
    [BindProperty] public string? CommentText { get; set; }
    [BindProperty] public List<IFormFile> Images { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(string id)
    {
        if (!await LoadAsync(id)) return NotFound();
        return Page();
    }

    /// <summary>Aşama geçişi (aksiyon planı, doğrulamaya gönder, kapat, uzatma vb.).</summary>
    public async Task<IActionResult> OnPostActionAsync(string id, CancellationToken ct)
    {
        if (!await LoadAsync(id)) return NotFound();

        var input = new WorkflowInput
        {
            Action = Wf.Action,
            Note = Wf.Note?.Trim(),
            ActionPlan = Wf.ActionPlan?.Trim(),
            NewDueDate = Wf.NewDueDate
        };

        var errors = workflow.Validate(Finding, User, input, DateOnly.FromDateTime(DateTime.Today));
        if (errors.Count > 0)
        {
            TempData["Error"] = string.Join(" ", errors);
            return RedirectToPage(new { id });
        }

        var actor = directory.FromPrincipal(User);
        try
        {
            StatusChange? change = null;
            var updated = await repository.UpdateAsync(id, f => change = workflow.Apply(f, input, actor, DateTime.Now), Version, ct);
            notifications.StatusChanged(updated, change!);
            TempData["Message"] = $"İşlem kaydedildi: {change!.Action}.";
        }
        catch (ConcurrencyException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostCommentAsync(string id, CancellationToken ct)
    {
        if (!await LoadAsync(id)) return NotFound();

        var text = CommentText?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 2000)
        {
            TempData["Error"] = "Yorum boş olamaz ve en fazla 2000 karakter olabilir.";
            return RedirectToPage(new { id });
        }

        var comment = new Comment { Author = directory.FromPrincipal(User), CreatedAt = DateTime.Now, Text = text };
        var updated = await repository.UpdateAsync(id, f => f.Comments.Add(comment), ct: ct);
        notifications.CommentAdded(updated, comment);

        TempData["Message"] = "Yorum eklendi.";
        return RedirectToPage(null, null, new { id }, "yorumlar");
    }

    public async Task<IActionResult> OnPostUploadAsync(string id, CancellationToken ct)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!CanUpload) return Forbid();

        var files = Images.Where(i => i.Length > 0).ToList();
        var errors = new List<string>();
        if (files.Count == 0) errors.Add("Görsel seçin.");
        if (files.Count > Storage.MaxFilesPerUpload) errors.Add($"En fazla {Storage.MaxFilesPerUpload} görsel yükleyebilirsiniz.");
        foreach (var file in files)
        {
            var e = await attachments.ValidateAsync(file, ct);
            if (e is not null) errors.Add(e);
        }
        if (errors.Count > 0)
        {
            TempData["Error"] = string.Join(" ", errors);
            return RedirectToPage(new { id });
        }

        var actor = directory.FromPrincipal(User);
        var saved = new List<Attachment>();
        foreach (var file in files)
            saved.Add(await attachments.SaveAsync(id, file, actor, ct));

        await repository.UpdateAsync(id, f => f.Attachments.AddRange(saved), ct: ct);
        TempData["Message"] = $"{saved.Count} görsel yüklendi.";
        return RedirectToPage(null, null, new { id }, "gorseller");
    }

    public async Task<IActionResult> OnPostDeleteImageAsync(string id, string attachmentId, CancellationToken ct)
    {
        if (!await LoadAsync(id)) return NotFound();

        var att = Finding.Attachments.FirstOrDefault(a => a.Id == attachmentId);
        if (att is null) return NotFound();
        if (Finding.IsFinished || !(User.IsDenetci() || att.UploadedBy.Is(User.GetUserName()))) return Forbid();

        await repository.UpdateAsync(id, f => f.Attachments.RemoveAll(a => a.Id == attachmentId), ct: ct);
        attachments.Delete(id, att);

        TempData["Message"] = "Görsel silindi.";
        return RedirectToPage(null, null, new { id }, "gorseller");
    }

    public bool CanDeleteImage(Attachment a) =>
        !Finding.IsFinished && (User.IsDenetci() || a.UploadedBy.Is(User.GetUserName()));

    private async Task<bool> LoadAsync(string id)
    {
        var f = await repository.GetAsync(id);
        if (f is null) return false;

        var me = User.GetUserName();
        Finding = f;
        Actions = workflow.GetAvailable(f, User);
        CanEdit = User.IsDenetci() && !f.IsFinished;
        CanUpload = !f.IsFinished && (User.IsDenetci() || f.Assignee?.Is(me) == true || f.CreatedBy.Is(me));
        return true;
    }
}
