namespace BulguPortal.Models;

/// <summary>Aşama akış şeridi: ana sayfada aşama başına sayı, bulgu detayında ilerleme.</summary>
public class StageRailModel
{
    public static readonly (FindingStatus Status, string Key, string Name)[] Stages =
    [
        (FindingStatus.Taslak, "taslak", "Taslak"),
        (FindingStatus.Acik, "acik", "Açık"),
        (FindingStatus.AksiyonPlani, "plan", "Aksiyon planı"),
        (FindingStatus.Cozumde, "cozum", "Çözümde"),
        (FindingStatus.Dogrulamada, "dogrulama", "Doğrulamada"),
        (FindingStatus.Kapandi, "kapandi", "Kapandı"),
    ];

    /// <summary>Doluysa sayı modu (ana sayfa); boşsa ilerleme modu.</summary>
    public Dictionary<FindingStatus, int>? Counts { get; init; }

    /// <summary>İlerleme modunda bulgunun aşaması.</summary>
    public FindingStatus? Current { get; init; }

    /// <summary>Aşamalara tıklayınca filtrelenmiş listeye gidilsin mi?</summary>
    public bool Links { get; init; }

    /// <summary>Sayfa açılışında şerit bir kez dolsun mu?</summary>
    public bool Animate { get; init; }

    public string? CountNote(FindingStatus s) => s == FindingStatus.Kapandi ? "toplam" : null;
}
