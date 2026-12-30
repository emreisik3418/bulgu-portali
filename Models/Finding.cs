using System.Text.Json.Serialization;

namespace BulguPortal.Models;

/// <summary>
/// Bir bulgu. Her bulgu Data/Findings/{Id}.json dosyasında, geçmişi ve yorumlarıyla birlikte saklanır.
/// </summary>
public class Finding
{
    public string Id { get; set; } = "";

    /// <summary>Eşzamanlı güncellemeleri yakalamak için her kayıtta bir artar.</summary>
    public int Version { get; set; }

    public string Title { get; set; } = "";

    /// <summary>Editörden gelen, sunucuda temizlenmiş HTML. Eski kayıtlarda düz metin olabilir.</summary>
    public string Description { get; set; } = "";

    /// <summary>Eski kayıtlar için (formdan kaldırıldı).</summary>
    public string Unit { get; set; } = "";

    /// <summary>Eski kayıtlar için (formdan kaldırıldı).</summary>
    public RiskLevel Risk { get; set; } = RiskLevel.Orta;

    // Sınıflandırma alanları (değer listeleri appsettings.json → Lookups)
    public string? IssueType { get; set; }
    public string? Platform { get; set; }
    /// <summary>Arayüzde "Sayfa" olarak gösterilir.</summary>
    public string? Product { get; set; }
    public string? Component { get; set; }
    public string? Priority { get; set; }

    public FindingStatus Status { get; set; } = FindingStatus.Taslak;

    /// <summary>Yalnızca eski kayıtların taşınması için (termin uzatma talebi kaldırıldı).</summary>
    public FindingStatus? StatusBeforeExtension { get; set; }

    public UserRef CreatedBy { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    /// <summary>Bulgunun sorumluları (birden fazla olabilir).</summary>
    public List<UserRef> Assignees { get; set; } = new();

    /// <summary>Tek sorumlulu eski kayıtlar; yüklenirken <see cref="Assignees"/> listesine taşınır.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UserRef? Assignee { get; set; }

    /// <summary>Yalnızca eski kayıtlar (aksiyon planı adımı kaldırıldı).</summary>
    public string? ActionPlan { get; set; }

    public List<Attachment> Attachments { get; set; } = new();
    public List<Comment> Comments { get; set; } = new();
    public List<StatusChange> History { get; set; } = new();

    public bool IsAssignee(string? userName) => Assignees.Any(u => u.Is(userName));

    /// <summary>Sorumluların adları, virgülle ayrılmış.</summary>
    [JsonIgnore]
    public string AssigneeNames => string.Join(", ", Assignees.Select(u => u.ToString()));

    [JsonIgnore]
    public bool IsActive => Status is not (FindingStatus.Taslak or FindingStatus.Kapandi or FindingStatus.Iptal);

    [JsonIgnore]
    public bool IsFinished => Status is FindingStatus.Kapandi or FindingStatus.Iptal;

    /// <summary>Açılıştan bu yana (kapandıysa kapanışa kadar) geçen gün.</summary>
    public int AgeDays(DateTime now) => (int)((ClosedAt ?? now).Date - CreatedAt.Date).TotalDays;
}

public class UserRef
{
    /// <summary>DOMAIN\kullanici biçiminde Windows kullanıcı adı.</summary>
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? Email { get; set; }

    public bool Is(string? userName) =>
        !string.IsNullOrWhiteSpace(userName) &&
        string.Equals(UserName, userName, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => string.IsNullOrWhiteSpace(DisplayName) ? UserName : DisplayName;
}

public class Attachment
{
    public string Id { get; set; } = "";
    public string OriginalName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public UserRef UploadedBy { get; set; } = new();
    public DateTime UploadedAt { get; set; }

    /// <summary>Açıklama editörüne yapıştırılan görsel. Galeride ayrıca gösterilmez.</summary>
    public bool Inline { get; set; }
}

public class Comment
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public UserRef Author { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public string Text { get; set; } = "";
}

public class StatusChange
{
    public DateTime At { get; set; }
    public UserRef By { get; set; } = new();
    public FindingStatus? From { get; set; }
    public FindingStatus To { get; set; }

    /// <summary>Yapılan işlemin okunur adı, ör. "Onaya gönderildi".</summary>
    public string Action { get; set; } = "";
    public string? Note { get; set; }
}
