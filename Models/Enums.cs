namespace BulguPortal.Models;

public enum FindingStatus
{
    Taslak,
    Acik,
    AksiyonPlani,  // kullanılmıyor; eski kayıtlar açılışta "Çalışılıyor"a taşınır
    Cozumde,       // arayüzde "Çalışılıyor"
    Dogrulamada,   // arayüzde "Onayda" (talebi açanın onayını bekler)
    TerminUzatmaTalebi, // kullanılmıyor; eski kayıtlar açılışta önceki aşamaya taşınır
    Kapandi,
    Iptal
}

public enum RiskLevel
{
    Dusuk,
    Orta,
    Yuksek,
    Kritik
}

public static class EnumDisplay
{
    public static string ToDisplay(this FindingStatus status) => status switch
    {
        FindingStatus.Taslak => "Taslak",
        FindingStatus.Acik => "Açık",
        FindingStatus.AksiyonPlani => "Çalışılıyor",
        FindingStatus.Cozumde => "Çalışılıyor",
        FindingStatus.Dogrulamada => "Onayda",
        FindingStatus.TerminUzatmaTalebi => "Termin Uzatma Talebi",
        FindingStatus.Kapandi => "Kapandı",
        FindingStatus.Iptal => "İptal",
        _ => status.ToString()
    };

    public static string CssClass(this FindingStatus status) => status switch
    {
        FindingStatus.Taslak => "st-taslak",
        FindingStatus.Acik => "st-acik",
        FindingStatus.AksiyonPlani => "st-plan",
        FindingStatus.Cozumde => "st-cozum",
        FindingStatus.Dogrulamada => "st-dogrulama",
        FindingStatus.TerminUzatmaTalebi => "st-uzatma",
        FindingStatus.Kapandi => "st-kapandi",
        FindingStatus.Iptal => "st-iptal",
        _ => ""
    };

    public static string ToDisplay(this RiskLevel risk) => risk switch
    {
        RiskLevel.Dusuk => "Düşük",
        RiskLevel.Orta => "Orta",
        RiskLevel.Yuksek => "Yüksek",
        RiskLevel.Kritik => "Kritik",
        _ => risk.ToString()
    };

    public static string CssClass(this RiskLevel risk) => risk switch
    {
        RiskLevel.Dusuk => "rk-dusuk",
        RiskLevel.Orta => "rk-orta",
        RiskLevel.Yuksek => "rk-yuksek",
        RiskLevel.Kritik => "rk-kritik",
        _ => ""
    };
}
