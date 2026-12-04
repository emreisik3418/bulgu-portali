using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
using BulguPortal.Services.RichText;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Storage;
using BulguPortal.Services.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace BulguPortal.Pages.Findings;

/// <summary>Denetçilerin bulgu bilgilerini, sorumluyu ve termini düzenlediği sayfa.</summary>
[Authorize(Policy = Policies.Denetci)]
public class EditModel(
    IFindingRepository repository,
    IAttachmentStore attachments,
    IUserDirectory directory,
    RichTextService richText,
    NotificationService notifications,
    LookupStore lookups,
    IOptions<StorageOptions> storage) : PageModel
{
    [BindProperty] public FindingInput Input { get; set; } = new();
    [BindProperty] public int Version { get; set; }

    public Finding Finding { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(string id)
    {
        var f = await repository.GetAsync(id);
        if (f is null) return NotFound();
        if (f.IsFinished) return Closed(f);

        Finding = f;
        Version = f.Version;
        Input = FindingInput.From(f);
        SetViewData();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string id, CancellationToken ct)
    {
        var f = await repository.GetAsync(id, ct);
        if (f is null) return NotFound();
        if (f.IsFinished) return Closed(f);
        Finding = f;
        SetViewData();

        Input.ValidateLookups(lookups.Current, ModelState, f);

        UserRef? assignee = null;
        if (!string.IsNullOrWhiteSpace(Input.AssigneeUserName))
        {
            assignee = directory.Find(Input.AssigneeUserName);
            if (assignee is null)
                ModelState.AddModelError("Input.AssigneeUserName", "Kullanıcı Active Directory'de bulunamadı.");
        }
        else if (f.Status != FindingStatus.Taslak)
        {
            ModelState.AddModelError("Input.AssigneeUserName", "Yayınlanmış bir bulgunun sorumlusu boş bırakılamaz.");
        }

        var description = Input.Description ?? "";
        if (!RichTextService.HasContent(description))
            ModelState.AddModelError("Input.Description", "Açıklama zorunludur.");
        var (images, imageErrors) = richText.ParseInlineImages(description);
        foreach (var e in imageErrors) ModelState.AddModelError("Input.Description", e);

        if (!ModelState.IsValid) return Page();

        var actor = directory.FromPrincipal(User);
        var assigneeChanged = !(assignee?.UserName ?? "").Equals(f.Assignee?.UserName ?? "", StringComparison.OrdinalIgnoreCase);

        // Yeni yapıştırılan görseller kaydedilir; açıklamadan çıkarılan eski görseller silinir.
        var (html, added) = await richText.StoreInlineImagesAsync(id, description, images, actor, Request.PathBase.Value ?? "", ct);
        var referenced = RichTextService.ReferencedAttachmentIds(html);
        var removed = new List<Attachment>();

        try
        {
            var updated = await repository.UpdateAsync(id, x =>
            {
                var notes = new List<string>();
                if (x.DueDate != Input.DueDate!.Value)
                    notes.Add($"Termin {x.DueDate:dd.MM.yyyy} → {Input.DueDate:dd.MM.yyyy}");
                if (assigneeChanged)
                    notes.Add($"Sorumlu {x.Assignee?.ToString() ?? "-"} → {assignee?.ToString() ?? "-"}");

                Input.ApplyTo(x);
                x.Description = html;
                x.Assignee = assignee;

                removed = x.Attachments.Where(a => a.Inline && !referenced.Contains(a.Id)).ToList();
                x.Attachments.RemoveAll(a => a.Inline && !referenced.Contains(a.Id));
                x.Attachments.AddRange(added);

                x.History.Add(new StatusChange
                {
                    At = DateTime.Now,
                    By = actor,
                    From = x.Status,
                    To = x.Status,
                    Action = "Bulgu bilgileri güncellendi",
                    Note = notes.Count > 0 ? string.Join("; ", notes) : null
                });
            }, Version, ct);

            foreach (var a in removed) attachments.Delete(id, a);

            if (assigneeChanged && updated.Status != FindingStatus.Taslak)
                notifications.AssigneeChanged(updated, actor);

            TempData["Message"] = "Bulgu güncellendi.";
            return RedirectToPage("Details", new { id });
        }
        catch (ConcurrencyException ex)
        {
            foreach (var a in added) attachments.Delete(id, a); // kaydedilmeyen görselleri geri al
            ModelState.AddModelError(string.Empty, ex.Message);
            return Page();
        }
    }

    private void SetViewData()
    {
        ViewData["Lookups"] = lookups.Current;
        ViewData["MaxFileSizeMb"] = storage.Value.MaxFileSizeMb;
    }

    private IActionResult Closed(Finding f)
    {
        TempData["Error"] = "Kapanmış veya iptal edilmiş bulgu düzenlenemez.";
        return RedirectToPage("Details", new { id = f.Id });
    }
}
