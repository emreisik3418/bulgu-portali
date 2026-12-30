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

/// <summary>Denetçilerin bulgu bilgilerini, ve sorumluyu düzenlediği sayfa.</summary>
[Authorize(Policy = Policies.Denetci)]
public class EditModel(
    IFindingRepository repository,
    IAttachmentStore attachments,
    IUserDirectory directory,
    AssigneeHelper assignees,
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
        var options = SetViewData();

        Input.ValidateLookups(lookups.Current, ModelState, f);

        var selected = assignees.Resolve(Input.AssigneeUserNames, options, f.Assignees, ModelState);
        if (Input.AssigneeUserNames.All(string.IsNullOrWhiteSpace) && f.Status != FindingStatus.Taslak)
        {
            ModelState.AddModelError("Input.AssigneeUserNames", "Yayınlanmış bir bulguda en az bir sorumlu kalmalı.");
        }

        var description = Input.Description ?? "";
        if (!RichTextService.HasContent(description))
            ModelState.AddModelError("Input.Description", "Açıklama zorunludur.");
        var (images, imageErrors) = richText.ParseInlineImages(description);
        foreach (var e in imageErrors) ModelState.AddModelError("Input.Description", e);

        if (!ModelState.IsValid) return Page();

        var actor = directory.FromPrincipal(User);
        var addedPeople = selected.Where(u => !f.IsAssignee(u.UserName)).ToList();
        var removedPeople = f.Assignees.Where(u => !selected.Any(s => s.Is(u.UserName))).ToList();

        // Yeni yapıştırılan görseller kaydedilir; açıklamadan çıkarılan eski görseller silinir.
        var (html, added) = await richText.StoreInlineImagesAsync(id, description, images, actor, Request.PathBase.Value ?? "", ct);
        var referenced = RichTextService.ReferencedAttachmentIds(html);
        var removed = new List<Attachment>();

        try
        {
            var updated = await repository.UpdateAsync(id, x =>
            {
                var notes = new List<string>();
                if (addedPeople.Count > 0)
                    notes.Add($"Sorumlu eklendi: {string.Join(", ", addedPeople)}");
                if (removedPeople.Count > 0)
                    notes.Add($"Sorumlu çıkarıldı: {string.Join(", ", removedPeople)}");

                Input.ApplyTo(x);
                x.Description = html;
                x.Assignees = selected;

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

            if (addedPeople.Count > 0 && updated.Status != FindingStatus.Taslak)
                notifications.AssigneesAdded(updated, addedPeople, actor);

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

    private IReadOnlyList<UserRef>? SetViewData()
    {
        var options = assignees.Options();
        ViewData["Lookups"] = lookups.Current;
        ViewData["MaxFileSizeMb"] = storage.Value.MaxFileSizeMb;
        ViewData["AssigneeOptions"] = options;
        ViewData["AssigneeGroup"] = assignees.Group;
        ViewData["CurrentAssignees"] = Finding?.Assignees;
        return options;
    }

    private IActionResult Closed(Finding f)
    {
        TempData["Error"] = "Kapanmış veya iptal edilmiş bulgu düzenlenemez.";
        return RedirectToPage("Details", new { id = f.Id });
    }
}
