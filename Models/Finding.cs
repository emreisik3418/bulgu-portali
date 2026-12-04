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

    public string Unit { get; set; } = "";
    public RiskLevel Risk { get; set; } = RiskLevel.Orta;

    // Sınıflandırma alanları (değer listeleri appsettings.json → Lookups)
    public string? IssueType { get; set; }
    public string? Platform { get; set; }
    public string? Product { get; set; }
    public string? Component { get; set; }
    public string? Priority { get; set; }

    public FindingStatus Status { get; set; } = FindingStatus.Taslak;

    /// <summary>Termin uzatma talebi açıldığında önceki durum burada tutulur.</summary>
    public FindingStatus? StatusBeforeExtension { get; set; }

    public UserRef CreatedBy { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public UserRef? Assignee { get; set; }

    public DateOnly DueDate { get; set; }
    public DateOnly? RequestedDueDate { get; set; }

    public string? ActionPlan { get; set; }

    public List<Attachment> Attachments { get; set; } = new();
    public List<Comment> Comments { get; set; } = new();
    public List<StatusChange> History { get; set; } = new();

    /// <summary>Gönderilmiş hatırlatma anahtarları (aynı hatırlatma iki kez gitmesin diye).</summary>
    public List<string> SentReminders { get; set; } = new();

    [JsonIgnore]
    public bool IsActive => Status is not (FindingStatus.Taslak or FindingStatus.Kapandi or FindingStatus.Iptal);

    [JsonIgnore]
    public bool IsFinished => Status is FindingStatus.Kapandi or FindingStatus.Iptal;

    public bool IsOverdue(DateOnly today) => IsActive && DueDate < today;

    public int DaysLeft(DateOnly today) => DueDate.DayNumber - today.DayNumber;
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

    /// <summary>Yapılan işlemin okunur adı, ör. "Doğrulamaya gönderildi".</summary>
    public string Action { get; set; } = "";
    public string? Note { get; set; }
}
