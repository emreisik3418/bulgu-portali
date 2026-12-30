using BulguPortal.Models;
using BulguPortal.Security;
using BulguPortal.Services.Storage;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BulguPortal.Pages;

public class IndexModel(IFindingRepository repository) : PageModel
{
    public int ActiveCount { get; private set; }
    public int AssignedToMeCount { get; private set; }
    public int WaitingVerificationCount { get; private set; }
    public int OpenedThisMonthCount { get; private set; }
    public int ClosedThisMonthCount { get; private set; }

    public Dictionary<FindingStatus, int> StageCounts { get; private set; } = new();
    public int MyCreatedActiveCount { get; private set; }

    public List<Finding> MyFindings { get; private set; } = new();
    public List<Finding> WaitingVerification { get; private set; } = new();
    public List<Finding> Recent { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var all = await repository.GetAllAsync();
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var me = User.GetUserName();

        var active = all.Where(f => f.IsActive).ToList();

        StageCounts = all.GroupBy(f => f.Status).ToDictionary(g => g.Key, g => g.Count());
        MyCreatedActiveCount = active.Count(f => f.CreatedBy.Is(me));
        ActiveCount = active.Count;
        AssignedToMeCount = active.Count(f => f.IsAssignee(me));
        WaitingVerificationCount = active.Count(f => f.Status == FindingStatus.Dogrulamada);
        OpenedThisMonthCount = all.Count(f => f.Status != FindingStatus.Taslak && f.CreatedAt >= monthStart);
        ClosedThisMonthCount = all.Count(f => f.Status == FindingStatus.Kapandi && f.ClosedAt >= monthStart);

        // En uzun süredir açık olanlar üstte
        MyFindings = active
            .Where(f => f.IsAssignee(me) || f.CreatedBy.Is(me))
            .OrderBy(f => f.CreatedAt).ToList();

        // Talebi açan kişinin onayını bekleyenler (en eski önce)
        WaitingVerification = active.Where(f => f.Status == FindingStatus.Dogrulamada && f.CreatedBy.Is(me))
            .OrderBy(f => f.UpdatedAt).ToList();

        Recent = all.Where(f => f.Status != FindingStatus.Taslak)
            .OrderByDescending(f => f.CreatedAt).Take(15).ToList();
    }
}
