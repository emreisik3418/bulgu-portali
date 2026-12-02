using System.Security.Claims;
using BulguPortal.Models;
using BulguPortal.Security;

namespace BulguPortal.Services.Workflow;

public enum WorkflowAction
{
    Yayinla,
    AksiyonPlaniGir,
    CozumeBasla,
    DogrulamayaGonder,
    Kapat,
    GeriGonder,
    TerminUzatmaTalepEt,
    UzatmayiOnayla,
    UzatmayiReddet,
    IptalEt
}

public sealed record ActionDefinition(
    WorkflowAction Action,
    string Label,
    string HistoryText,
    FindingStatus[] From,
    Func<Finding, ClaimsPrincipal, bool> CanExecute,
    bool RequiresNote = false,
    bool RequiresActionPlan = false,
    bool RequiresNewDate = false,
    string ButtonClass = "btn-primary",
    string? NotePrompt = null);

public sealed class WorkflowInput
{
    public WorkflowAction Action { get; set; }
    public string? Note { get; set; }
    public string? ActionPlan { get; set; }
    public DateOnly? NewDueDate { get; set; }
}

/// <summary>
/// Bulgu aşamaları ve kimin hangi geçişi yapabileceği burada tanımlıdır.
///
///   Taslak ──Yayınla──▶ Açık ──Aksiyon planı──▶ Aksiyon Planı ──▶ Çözümde ──▶ Doğrulamada ──Kapat──▶ Kapandı
///                                                                  ▲               │
///                                                                  └──Geri gönder──┘
///   Açık / Aksiyon Planı / Çözümde ──Termin uzatma talebi──▶ Termin Uzatma Talebi ──Onay/Red──▶ önceki aşama
///   Kapanmamış her aşama ──İptal──▶ İptal
/// </summary>
public sealed class FindingWorkflow
{
    private static readonly FindingStatus[] Working =
        [FindingStatus.Acik, FindingStatus.AksiyonPlani, FindingStatus.Cozumde];

    private static readonly FindingStatus[] NotFinished =
        Enum.GetValues<FindingStatus>().Where(s => s is not (FindingStatus.Kapandi or FindingStatus.Iptal)).ToArray();

    private static bool IsAssignee(Finding f, ClaimsPrincipal u) => f.Assignee?.Is(u.GetUserName()) == true;
    private static bool IsAuditor(Finding f, ClaimsPrincipal u) => u.IsDenetci();
    private static bool AssigneeOrAuditor(Finding f, ClaimsPrincipal u) => IsAssignee(f, u) || u.IsDenetci();

    public IReadOnlyList<ActionDefinition> Definitions { get; } =
    [
        new(WorkflowAction.Yayinla, "Yayınla ve sorumluya ata", "Yayınlandı ve atandı",
            [FindingStatus.Taslak], IsAuditor),

        new(WorkflowAction.AksiyonPlaniGir, "Aksiyon planı gir / güncelle", "Aksiyon planı girildi",
            [FindingStatus.Acik, FindingStatus.AksiyonPlani], AssigneeOrAuditor, RequiresActionPlan: true),

        new(WorkflowAction.CozumeBasla, "Çözüm çalışmasına başla", "Çözüm çalışmasına başlandı",
            [FindingStatus.AksiyonPlani], AssigneeOrAuditor, ButtonClass: "btn-outline-primary"),

        new(WorkflowAction.DogrulamayaGonder, "Tamamlandı, doğrulamaya gönder", "Doğrulamaya gönderildi",
            [FindingStatus.AksiyonPlani, FindingStatus.Cozumde], AssigneeOrAuditor, RequiresNote: true,
            ButtonClass: "btn-success", NotePrompt: "Yapılan çalışmayı açıklayın (kanıt görsellerini ayrıca yükleyebilirsiniz)"),

        new(WorkflowAction.Kapat, "Doğrula ve kapat", "Doğrulandı ve kapatıldı",
            [FindingStatus.Dogrulamada], IsAuditor, ButtonClass: "btn-success"),

        new(WorkflowAction.GeriGonder, "Yetersiz, çözüme geri gönder", "Çözüme geri gönderildi",
            [FindingStatus.Dogrulamada], IsAuditor, RequiresNote: true, ButtonClass: "btn-outline-danger",
            NotePrompt: "Neyin eksik olduğunu yazın"),

        new(WorkflowAction.TerminUzatmaTalepEt, "Termin uzatma talep et", "Termin uzatma talep edildi",
            Working, AssigneeOrAuditor, RequiresNote: true, RequiresNewDate: true, ButtonClass: "btn-outline-warning",
            NotePrompt: "Uzatma gerekçesi"),

        new(WorkflowAction.UzatmayiOnayla, "Uzatmayı onayla", "Termin uzatması onaylandı",
            [FindingStatus.TerminUzatmaTalebi], IsAuditor, ButtonClass: "btn-success"),

        new(WorkflowAction.UzatmayiReddet, "Uzatmayı reddet", "Termin uzatması reddedildi",
            [FindingStatus.TerminUzatmaTalebi], IsAuditor, RequiresNote: true, ButtonClass: "btn-outline-danger",
            NotePrompt: "Red gerekçesi"),

        new(WorkflowAction.IptalEt, "Bulguyu iptal et", "İptal edildi",
            NotFinished, IsAuditor, RequiresNote: true, ButtonClass: "btn-outline-secondary",
            NotePrompt: "İptal gerekçesi"),
    ];

    public ActionDefinition Get(WorkflowAction action) => Definitions.First(d => d.Action == action);

    public IReadOnlyList<ActionDefinition> GetAvailable(Finding f, ClaimsPrincipal user) =>
        Definitions.Where(d => d.From.Contains(f.Status) && d.CanExecute(f, user)).ToList();

    public List<string> Validate(Finding f, ClaimsPrincipal user, WorkflowInput input, DateOnly today)
    {
        var errors = new List<string>();
        var def = Definitions.FirstOrDefault(d => d.Action == input.Action);

        if (def is null || !def.From.Contains(f.Status) || !def.CanExecute(f, user))
        {
            errors.Add("Bu işlem için yetkiniz yok veya bulgu bu aşamada değil.");
            return errors;
        }

        if (def.RequiresNote && string.IsNullOrWhiteSpace(input.Note))
            errors.Add($"{def.NotePrompt ?? "Açıklama"} alanı zorunludur.");

        if (def.RequiresActionPlan && string.IsNullOrWhiteSpace(input.ActionPlan))
            errors.Add("Aksiyon planı boş olamaz.");

        if (def.RequiresNewDate)
        {
            if (input.NewDueDate is null) errors.Add("Yeni termin tarihi zorunludur.");
            else if (input.NewDueDate <= f.DueDate) errors.Add("Yeni termin mevcut terminden sonra olmalıdır.");
            else if (input.NewDueDate < today) errors.Add("Yeni termin geçmiş bir tarih olamaz.");
        }

        if (input.Action == WorkflowAction.Yayinla && f.Assignee is null)
            errors.Add("Yayınlamadan önce bulguya sorumlu atayın (Düzenle).");

        return errors;
    }

    /// <summary>Geçişi uygular, geçmişe ekler ve eklenen kaydı döner. Önce <see cref="Validate"/> çağrılmalıdır.</summary>
    public StatusChange Apply(Finding f, WorkflowInput input, UserRef actor, DateTime now)
    {
        var def = Get(input.Action);
        var from = f.Status;
        string? note = input.Note?.Trim();

        switch (input.Action)
        {
            case WorkflowAction.Yayinla:
                f.Status = FindingStatus.Acik;
                break;

            case WorkflowAction.AksiyonPlaniGir:
                f.ActionPlan = input.ActionPlan!.Trim();
                f.Status = FindingStatus.AksiyonPlani;
                note = string.IsNullOrWhiteSpace(note) ? f.ActionPlan : note;
                break;

            case WorkflowAction.CozumeBasla:
            case WorkflowAction.GeriGonder:
                f.Status = FindingStatus.Cozumde;
                break;

            case WorkflowAction.DogrulamayaGonder:
                f.Status = FindingStatus.Dogrulamada;
                break;

            case WorkflowAction.Kapat:
                f.Status = FindingStatus.Kapandi;
                f.ClosedAt = now;
                break;

            case WorkflowAction.TerminUzatmaTalepEt:
                f.StatusBeforeExtension = f.Status;
                f.RequestedDueDate = input.NewDueDate;
                f.Status = FindingStatus.TerminUzatmaTalebi;
                note = $"Talep edilen termin: {input.NewDueDate:dd.MM.yyyy}. {note}";
                break;

            case WorkflowAction.UzatmayiOnayla:
                note = $"Termin {f.DueDate:dd.MM.yyyy} → {f.RequestedDueDate:dd.MM.yyyy}. {note}".Trim();
                if (f.RequestedDueDate is { } d) f.DueDate = d;
                f.Status = f.StatusBeforeExtension ?? FindingStatus.Acik;
                f.RequestedDueDate = null;
                f.StatusBeforeExtension = null;
                break;

            case WorkflowAction.UzatmayiReddet:
                f.Status = f.StatusBeforeExtension ?? FindingStatus.Acik;
                f.RequestedDueDate = null;
                f.StatusBeforeExtension = null;
                break;

            case WorkflowAction.IptalEt:
                f.Status = FindingStatus.Iptal;
                f.ClosedAt = now;
                break;
        }

        var change = new StatusChange
        {
            At = now,
            By = actor,
            From = from,
            To = f.Status,
            Action = def.HistoryText,
            Note = string.IsNullOrWhiteSpace(note) ? null : note
        };
        f.History.Add(change);
        return change;
    }
}
