namespace BulguPortal.Options;

// Not: Liste özelliklerine varsayılan değer verilmedi; yapılandırma bağlayıcısı listelere
// ekleme yaptığı için varsayılanlar appsettings değerleriyle çoğalırdı.

public class PortalOptions
{
    public const string Section = "Portal";

    /// <summary>Maillerdeki bağlantılar için portalın adresi, ör. http://bulguportal.sirket.local</summary>
    public string BaseUrl { get; set; } = "http://localhost:5080";

    /// <summary>Bulgu numarası öneki: BLG-2026-0001</summary>
    public string IdPrefix { get; set; } = "BLG";

    /// <summary>Termine kaç gün kala hatırlatma gideceği. Boşsa 7, 3, 1.</summary>
    public List<int> ReminderDays { get; set; } = new();

    /// <summary>Hatırlatmalar bu saatten sonra gönderilir (sunucu saati).</summary>
    public int ReminderHour { get; set; } = 9;

    /// <summary>Geciken bulgu maillerine bilgi olarak eklenecek adresler (ör. birim yöneticileri).</summary>
    public List<string> OverdueCcEmails { get; set; } = new();
}

public class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>JSON verisinin klasörü. Göreli yol uygulama klasörüne göre çözülür.</summary>
    public string DataPath { get; set; } = "App_Data/Data";

    /// <summary>Görsellerin klasörü.</summary>
    public string UploadPath { get; set; } = "App_Data/Uploads";

    public int MaxFileSizeMb { get; set; } = 5;
    public int MaxFilesPerUpload { get; set; } = 10;

    /// <summary>Tek istekte kabul edilecek toplam boyut (birden çok görsel).</summary>
    public int MaxRequestSizeMb { get; set; } = 60;
}

public class SmtpOptions
{
    public const string Section = "Smtp";

    public bool Enabled { get; set; } = true;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 25;

    /// <summary>None, Auto, StartTls, StartTlsWhenAvailable, SslOnConnect</summary>
    public string Security { get; set; } = "None";

    public string? UserName { get; set; }
    public string? Password { get; set; }

    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "Bulgu Portalı";

    /// <summary>
    /// Doluysa mailler gönderilmez, bu klasöre .eml dosyası olarak yazılır (yerel test için).
    /// </summary>
    public string? PickupDirectory { get; set; }
}

public class RoleOptions
{
    public const string Section = "Roles";

    /// <summary>AD grupları, ör. "SIRKET\\BulguPortal_Admin"</summary>
    public List<string> AdminGroups { get; set; } = new();
    public List<string> DenetciGroups { get; set; } = new();

    /// <summary>
    /// Grup açılana kadar veya yerel test için tek tek kullanıcılar: "DOMAIN\sicil" veya yalnızca "sicil".
    /// Değişiklik, kullanıcı çıkış yapıp tekrar girdiğinde geçerli olur.
    /// </summary>
    public List<string> AdminUsers { get; set; } = new();
    public List<string> DenetciUsers { get; set; } = new();
}

public class DirectoryOptions
{
    public const string Section = "Directory";

    /// <summary>Kullanıcı adı, e-posta ve görünen ad AD'den okunsun mu?</summary>
    public bool UseActiveDirectory { get; set; } = true;

    /// <summary>Kullanıcı adı alan adı olmadan girilirse eklenecek NetBIOS alan adı, ör. "SIRKET".</summary>
    public string? DefaultDomain { get; set; }

    /// <summary>AD'ye ulaşılamadığında veya test için elle tanımlanan kullanıcılar.</summary>
    public List<StaticUser> StaticUsers { get; set; } = new();
}

public class StaticUser
{
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? Email { get; set; }
}

/// <summary>
/// Açılır listelerin İLK değerleri. Uygulama ilk çalıştığında Data/Settings/lookups.json dosyasına
/// kopyalanır; sonrasında listeler Ayarlar sayfasından yönetilir ve buradaki değişiklikler etkisizdir.
/// </summary>
public class LookupOptions
{
    public const string Section = "Lookups";

    public List<string> Units { get; set; } = new();
    public List<string> IssueTypes { get; set; } = new();
    public List<string> Platforms { get; set; } = new();
    public List<string> Priorities { get; set; } = new();

    /// <summary>Ürünler ve her ürünün bileşenleri. Bileşen listesi seçilen ürüne göre süzülür.</summary>
    public List<ProductOption> Products { get; set; } = new();
}

public class ProductOption
{
    public string Name { get; set; } = "";
    public List<string> Components { get; set; } = new();
}

public static class PathHelper
{
    public static string Resolve(string contentRoot, string path) =>
        Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path));
}
