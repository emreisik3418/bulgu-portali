using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
using BulguPortal.Services.RichText;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Storage;
using BulguPortal.Services.Users;
using BulguPortal.Services.Workflow;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace BulguPortal.Pages.Findings;

[Authorize(Policy = Policies.Denetci)]
public class CreateModel(
    IFindingRepository repository,
    IUserDirectory directory,
    AssigneeHelper assignees,
    FindingWorkflow workflow,
    RichTextService richText,
    NotificationService notifications,
    LookupStore lookups,
    IOptions<StorageOptions> storage) : PageModel
{
    [BindProperty] public FindingInput Input { get; set; } = new();

    /// <summary>İşaretliyse bulgu doğrudan sorumluya atanır ve mail gider; değilse taslak kalır.</summary>
    [BindProperty] public bool Publish { get; set; } = true;

    public void OnGet()
    {
        SetViewData();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var options = SetViewData();

        Input.ValidateLookups(lookups.Current, ModelState);

        var selected = assignees.Resolve(Input.AssigneeUserNames, options, [], ModelState);
        if (Input.AssigneeUserNames.All(string.IsNullOrWhiteSpace) && Publish)
        {
            ModelState.AddModelError("Input.AssigneeUserNames", "Yayınlamak için en az bir sorumlu seçin veya taslak olarak kaydedin.");
        }

        var description = Input.Description ?? "";
        if (!RichTextService.HasContent(description))
            ModelState.AddModelError("Input.Description", "Açıklama zorunludur.");
        var (images, imageErrors) = richText.ParseInlineImages(description);
        foreach (var e in imageErrors) ModelState.AddModelError("Input.Description", e);

        if (!ModelState.IsValid) return Page();

        var actor = directory.FromPrincipal(User);
        var now = DateTime.Now;

        var finding = new Finding
        {
            Assignees = selected,
            CreatedBy = actor,
            CreatedAt = now,
            Status = FindingStatus.Taslak,
            History = { new StatusChange { At = now, By = actor, To = FindingStatus.Taslak, Action = "Bulgu oluşturuldu" } }
        };
        Input.ApplyTo(finding);
        var created = await repository.CreateAsync(finding, ct);

        // Bulgu numarası belli olduktan sonra editördeki görseller bulgunun klasörüne taşınır.
        var (html, inline) = await richText.StoreInlineImagesAsync(
            created.Id, description, images, actor, Request.PathBase.Value ?? "", ct);
        created = await repository.UpdateAsync(created.Id, f =>
        {
            f.Description = html;
            f.Attachments.AddRange(inline);
        }, ct: ct);

        if (Publish)
        {
            StatusChange? change = null;
            created = await repository.UpdateAsync(created.Id,
                f => change = workflow.Apply(f, new WorkflowInput { Action = WorkflowAction.Yayinla }, actor, DateTime.Now), ct: ct);
            notifications.StatusChanged(created, change!);
        }

        TempData["Message"] = Publish
            ? $"{created.Id} oluşturuldu ve {created.AssigneeNames} adlı {(created.Assignees.Count > 1 ? "kişilere" : "kişiye")} atandı."
            : $"{created.Id} taslak olarak kaydedildi.";
        return RedirectToPage("Details", new { id = created.Id });
    }

    private IReadOnlyList<UserRef>? SetViewData()
    {
        var options = assignees.Options();
        ViewData["Lookups"] = lookups.Current;
        ViewData["MaxFileSizeMb"] = storage.Value.MaxFileSizeMb;
        ViewData["AssigneeOptions"] = options;
        ViewData["AssigneeGroup"] = assignees.Group;
        ViewData["CurrentAssignees"] = null;
        return options;
    }
}
