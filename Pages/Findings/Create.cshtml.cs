using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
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
    IAttachmentStore attachments,
    IUserDirectory directory,
    FindingWorkflow workflow,
    NotificationService notifications,
    IOptions<PortalOptions> portal,
    IOptions<StorageOptions> storage) : PageModel
{
    [BindProperty] public FindingInput Input { get; set; } = new();
    [BindProperty] public List<IFormFile> Images { get; set; } = new();

    /// <summary>İşaretliyse bulgu doğrudan sorumluya atanır ve mail gider; değilse taslak kalır.</summary>
    [BindProperty] public bool Publish { get; set; } = true;

    public StorageOptions Storage => storage.Value;

    public void OnGet()
    {
        Input.DueDate = DateOnly.FromDateTime(DateTime.Today.AddDays(30));
        ViewData["Units"] = portal.Value.Units;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        ViewData["Units"] = portal.Value.Units;
        var today = DateOnly.FromDateTime(DateTime.Today);

        if (Input.DueDate is { } due && due < today)
            ModelState.AddModelError("Input.DueDate", "Termin geçmiş bir tarih olamaz.");

        UserRef? assignee = null;
        if (!string.IsNullOrWhiteSpace(Input.AssigneeUserName))
        {
            assignee = directory.Find(Input.AssigneeUserName);
            if (assignee is null)
                ModelState.AddModelError("Input.AssigneeUserName", "Kullanıcı Active Directory'de bulunamadı.");
        }
        else if (Publish)
        {
            ModelState.AddModelError("Input.AssigneeUserName", "Yayınlamak için sorumlu seçin veya taslak olarak kaydedin.");
        }

        Images = Images.Where(i => i.Length > 0).ToList();
        if (Images.Count > Storage.MaxFilesPerUpload)
            ModelState.AddModelError(nameof(Images), $"En fazla {Storage.MaxFilesPerUpload} görsel yükleyebilirsiniz.");
        foreach (var img in Images)
        {
            var error = await attachments.ValidateAsync(img, ct);
            if (error is not null) ModelState.AddModelError(nameof(Images), error);
        }

        if (!ModelState.IsValid) return Page();

        var actor = directory.FromPrincipal(User);
        var now = DateTime.Now;

        var created = await repository.CreateAsync(new Finding
        {
            Title = Input.Title.Trim(),
            Description = Input.Description.Trim(),
            Unit = Input.Unit,
            Risk = Input.Risk,
            DueDate = Input.DueDate!.Value,
            Assignee = assignee,
            CreatedBy = actor,
            CreatedAt = now,
            Status = FindingStatus.Taslak,
            History = { new StatusChange { At = now, By = actor, To = FindingStatus.Taslak, Action = "Bulgu oluşturuldu" } }
        }, ct);

        if (Images.Count > 0)
        {
            var saved = new List<Attachment>();
            foreach (var img in Images)
                saved.Add(await attachments.SaveAsync(created.Id, img, actor, ct));
            created = await repository.UpdateAsync(created.Id, f => f.Attachments.AddRange(saved), ct: ct);
        }

        if (Publish)
        {
            StatusChange? change = null;
            created = await repository.UpdateAsync(created.Id,
                f => change = workflow.Apply(f, new WorkflowInput { Action = WorkflowAction.Yayinla }, actor, DateTime.Now), ct: ct);
            notifications.StatusChanged(created, change!);
        }

        TempData["Message"] = Publish
            ? $"{created.Id} oluşturuldu ve {assignee} kişisine atandı."
            : $"{created.Id} taslak olarak kaydedildi.";
        return RedirectToPage("Details", new { id = created.Id });
    }
}
