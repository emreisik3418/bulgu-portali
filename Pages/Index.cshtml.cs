using BulguPortal.Models;
using BulguPortal.Security;
using BulguPortal.Services.Storage;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BulguPortal.Pages;

public class IndexModel(IFindingRepository repository) : PageModel
{
    public int ActiveCount { get; private set; }
    public int OverdueCount { get; private set; }
    public int DueThisWeekCount { get; private set; }
    public int WaitingVerificationCount { get; private set; }
    public int ClosedThisMonthCount { get; private set; }

    public List<Finding> MyFindings { get; private set; } = new();
    public List<Finding> Overdue { get; private set; } = new();
    public List<Finding> DueSoon { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var all = await repository.GetAllAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var me = User.GetUserName();

        var active = all.Where(f => f.IsActive).ToList();

        ActiveCount = active.Count;
        OverdueCount = active.Count(f => f.IsOverdue(today));
        DueThisWeekCount = active.Count(f => f.DaysLeft(today) is >= 0 and <= 7);
        WaitingVerificationCount = active.Count(f => f.Status is FindingStatus.Dogrulamada or FindingStatus.TerminUzatmaTalebi);
        ClosedThisMonthCount = all.Count(f => f.Status == FindingStatus.Kapandi && f.ClosedAt >= monthStart);

        MyFindings = active
            .Where(f => f.Assignee?.Is(me) == true || f.CreatedBy.Is(me))
            .OrderBy(f => f.DueDate).ToList();

        Overdue = active.Where(f => f.IsOverdue(today)).OrderBy(f => f.DueDate).Take(15).ToList();
        DueSoon = active.Where(f => f.DaysLeft(today) is >= 0 and <= 7).OrderBy(f => f.DueDate).Take(15).ToList();
    }
}
