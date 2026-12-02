using BulguPortal.Models;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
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
    IUserDirectory directory,
    NotificationService notifications,
    IOptions<PortalOptions> portal) : PageModel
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
        Input = new FindingInput
        {
            Title = f.Title,
            Description = f.Description,
            Unit = f.Unit,
            Risk = f.Risk,
            DueDate = f.DueDate,
            AssigneeUserName = f.Assignee?.UserName
        };
        ViewData["Units"] = portal.Value.Units;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string id, CancellationToken ct)
    {
        var f = await repository.GetAsync(id, ct);
        if (f is null) return NotFound();
        if (f.IsFinished) return Closed(f);
        Finding = f;
        ViewData["Units"] = portal.Value.Units;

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

        if (!ModelState.IsValid) return Page();

        var actor = directory.FromPrincipal(User);
        var assigneeChanged = !(assignee?.UserName ?? "").Equals(f.Assignee?.UserName ?? "", StringComparison.OrdinalIgnoreCase);

        try
        {
            var updated = await repository.UpdateAsync(id, x =>
            {
                var notes = new List<string>();
                if (x.DueDate != Input.DueDate!.Value)
                    notes.Add($"Termin {x.DueDate:dd.MM.yyyy} → {Input.DueDate:dd.MM.yyyy}");
                if (assigneeChanged)
                    notes.Add($"Sorumlu {x.Assignee?.ToString() ?? "-"} → {assignee?.ToString() ?? "-"}");

                x.Title = Input.Title.Trim();
                x.Description = Input.Description.Trim();
                x.Unit = Input.Unit;
                x.Risk = Input.Risk;
                x.DueDate = Input.DueDate!.Value;
                x.Assignee = assignee;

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

            if (assigneeChanged && updated.Status != FindingStatus.Taslak)
                notifications.AssigneeChanged(updated, actor);

            TempData["Message"] = "Bulgu güncellendi.";
            return RedirectToPage("Details", new { id });
        }
        catch (ConcurrencyException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return Page();
        }
    }

    private IActionResult Closed(Finding f)
    {
        TempData["Error"] = "Kapanmış veya iptal edilmiş bulgu düzenlenemez.";
        return RedirectToPage("Details", new { id = f.Id });
    }
}
