using System.Security.Claims;
using BulguPortal.Models;
using BulguPortal.Security;

namespace BulguPortal.Services.Workflow;

public enum WorkflowAction
{
    Yayinla,
    CalismayaBasla,
    OnayaGonder,
    Kapat,
    GeriGonder,
    IptalEt
}

public sealed record ActionDefinition(
    WorkflowAction Action,
    string Label,
    string HistoryText,
    FindingStatus[] From,
    Func<Finding, ClaimsPrincipal, bool> CanExecute,
    bool RequiresNote = false,
    string ButtonClass = "btn-primary",
    string? NotePrompt = null);

public sealed class WorkflowInput
{
    public WorkflowAction Action { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// Bulgu aşamaları ve kimin hangi geçişi yapabileceği burada tanımlıdır.
///
///   Taslak ──Yayınla──▶ Açık ──Çalışmaya başla──▶ Çalışılıyor ──Onaya gönder──▶ Onayda ──Onayla──▶ Kapandı
///                         └──────────── Onaya gönder ─────────────┘                 │
///                                                      Çalışılıyor ◀──Geri gönder───┘
///   Kapanmamış her aşama ──İptal──▶ İptal
///
/// Kimler:
///   Yayınla, İptal              → denetçi
///   Çalışmaya başla, Onaya gönder → bulgunun sorumluları (denetçi de yapabilir)
///   Onayla ve kapat, Geri gönder → bulguyu açan kişi (açan ayrıldıysa admin)
///
/// Not: Enum adları eski kayıtlarla uyum için korunmuştur: Cozumde = "Çalışılıyor", Dogrulamada = "Onayda".
/// </summary>
public sealed class FindingWorkflow
{
    private static readonly FindingStatus[] NotFinished =
        Enum.GetValues<FindingStatus>().Where(s => s is not (FindingStatus.Kapandi or FindingStatus.Iptal)).ToArray();

    private static bool IsAuditor(Finding f, ClaimsPrincipal u) => u.IsDenetci();
    private static bool AssigneeOrAuditor(Finding f, ClaimsPrincipal u) => f.IsAssignee(u.GetUserName()) || u.IsDenetci();
    private static bool IsOpener(Finding f, ClaimsPrincipal u) => f.CreatedBy.Is(u.GetUserName()) || u.IsAdmin();

    public IReadOnlyList<ActionDefinition> Definitions { get; } =
    [
        new(WorkflowAction.Yayinla, "Yayınla ve sorumlulara ata", "Yayınlandı ve atandı",
            [FindingStatus.Taslak], IsAuditor),

        new(WorkflowAction.CalismayaBasla, "Çalışmaya başla", "Çalışmaya başlandı",
            [FindingStatus.Acik], AssigneeOrAuditor, ButtonClass: "btn-outline-primary"),

        new(WorkflowAction.OnayaGonder, "Tamamlandı, onaya gönder", "Onaya gönderildi",
            [FindingStatus.Acik, FindingStatus.Cozumde], AssigneeOrAuditor, RequiresNote: true,
            ButtonClass: "btn-primary", NotePrompt: "Yapılan çalışmayı açıklayın (kanıt görsellerini ayrıca yükleyebilirsiniz)"),

        new(WorkflowAction.Kapat, "Onayla ve kapat", "Onaylandı ve kapatıldı",
            [FindingStatus.Dogrulamada], IsOpener, ButtonClass: "btn-success"),

        new(WorkflowAction.GeriGonder, "Onaylama, geri gönder", "Onaylanmadı, geri gönderildi",
            [FindingStatus.Dogrulamada], IsOpener, RequiresNote: true, ButtonClass: "btn-outline-danger",
            NotePrompt: "Neyin eksik olduğunu yazın"),

        new(WorkflowAction.IptalEt, "Bulguyu iptal et", "İptal edildi",
            NotFinished, IsAuditor, RequiresNote: true, ButtonClass: "btn-outline-secondary",
            NotePrompt: "İptal gerekçesi"),
    ];

    public ActionDefinition Get(WorkflowAction action) => Definitions.First(d => d.Action == action);

    public IReadOnlyList<ActionDefinition> GetAvailable(Finding f, ClaimsPrincipal user) =>
        Definitions.Where(d => d.From.Contains(f.Status) && d.CanExecute(f, user)).ToList();

    public List<string> Validate(Finding f, ClaimsPrincipal user, WorkflowInput input)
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

        if (input.Action == WorkflowAction.Yayinla && f.Assignees.Count == 0)
            errors.Add("Yayınlamadan önce bulguya en az bir sorumlu atayın (Düzenle).");

        return errors;
    }

    /// <summary>Geçişi uygular, geçmişe ekler ve eklenen kaydı döner. Önce <see cref="Validate"/> çağrılmalıdır.</summary>
    public StatusChange Apply(Finding f, WorkflowInput input, UserRef actor, DateTime now)
    {
        var def = Get(input.Action);
        var from = f.Status;

        f.Status = input.Action switch
        {
            WorkflowAction.Yayinla => FindingStatus.Acik,
            WorkflowAction.CalismayaBasla or WorkflowAction.GeriGonder => FindingStatus.Cozumde,
            WorkflowAction.OnayaGonder => FindingStatus.Dogrulamada,
            WorkflowAction.Kapat => FindingStatus.Kapandi,
            WorkflowAction.IptalEt => FindingStatus.Iptal,
            _ => f.Status
        };
        if (f.Status is FindingStatus.Kapandi or FindingStatus.Iptal) f.ClosedAt = now;

        var note = input.Note?.Trim();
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
