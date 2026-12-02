# Bulgu Portalı

Çalışma grubu ile iş birimlerinin ortak kullandığı bulgu takip portalı.
ASP.NET Core 8 (Razor Pages), Windows/AD girişi, JSON dosya deposu, klasörde görseller ve SMTP bildirimleri.

## Özellikler

- **Windows (AD) girişi:** Kullanıcı şifre girmez; domain oturumuyla girer. Roller AD gruplarından gelir.
- **Bulgular:** Herkes tüm bulguları görür, filtreler, arar ve Excel'e (CSV) aktarabilir.
- **Görseller:** Bulgu açarken ve sonrasında yüklenir (JPG/PNG/GIF/WEBP). Dosya içeriği kontrol edilir ve görseller oturum kontrolüyle sunulur.
- **Termin:** Her bulgunun termini olur. Uzatma talep, onay ve red akışı vardır. Geciken bulgular işaretlenir.
- **Aşama takibi:** Her işlem kimin, ne zaman ve hangi açıklamayla yaptığıyla birlikte geçmişe yazılır.
- **Mail:** Atama, aşama değişikliği ve yorumda mail gider. Termine 7, 3 ve 1 gün kala hatırlatma yapılır. Termin geçince gecikme maili gider ve gecikme sürdükçe haftada bir tekrarlanır.
- **Eşzamanlılık:** İki kişi aynı bulguyu aynı anda değiştirirse ikincisi uyarı alır; veri ezilmez.

## Roller

| Rol | Kim | Yetkiler |
|---|---|---|
| Admin | `Roles:AdminGroups` / `AdminUsers` | Denetçinin tüm yetkileri |
| Denetçi | `Roles:DenetciGroups` / `DenetciUsers` | Bulgu açma, düzenleme, sorumlu/termin değiştirme, doğrulama, kapatma, uzatma onayı, iptal |
| Sorumlu | Bulguya atanan kişi | Aksiyon planı girme, çözüm, doğrulamaya gönderme, uzatma talebi, görsel yükleme |
| Diğer domain kullanıcıları | Herkes | Tüm bulguları görme, yorum yazma |

## Aşamalar

```
Taslak ─Yayınla─▶ Açık/Atandı ─Aksiyon planı─▶ Aksiyon Planı ─▶ Çözümde ─▶ Doğrulamada ─Kapat─▶ Kapandı
                                                                  ▲              │
                                                                  └─Geri gönder──┘
Açık / Aksiyon Planı / Çözümde ─Uzatma talebi─▶ Termin Uzatma Talebi ─Onay/Red─▶ önceki aşama
Kapanmamış her aşama ─İptal─▶ İptal
```

Geçişler ve yetkiler tek yerde tanımlıdır: `Services/Workflow/FindingWorkflow.cs`.

## Proje yapısı

```
Models/                 Finding, UserRef, Attachment, Comment, StatusChange, enum'lar
Options/                appsettings bölümlerine karşılık gelen ayar sınıfları
Security/               AD grubu → rol eşleme, yetki politikaları
Services/Storage/       JsonFindingRepository (JSON), LocalAttachmentStore (görseller)
Services/Users/         Active Directory'den ad/e-posta okuma ve kullanıcı arama
Services/Workflow/      Aşama geçişleri ve kurallar
Services/Mail/          SMTP gönderimi (MailKit), mail kuyruğu, bildirim şablonları, mail logu
Services/Background/    Termin hatırlatma servisi
Pages/                  Ana sayfa, bulgu listesi, yeni bulgu, düzenleme, detay
```

## Veri yapısı

```
Data/
  Findings/BLG-2026-0001.json   ← bulgu + aşama geçmişi + yorumlar + görsel bilgileri
  Logs/mail-2026-12.log         ← gönderilen ve başarısız mailler (satır başına bir JSON)
Uploads/
  BLG-2026-0001/3f2a…c1.jpg     ← görseller (diskte GUID adıyla saklanır)
```

- Açılışta tüm bulgular belleğe alınır; liste ve filtreler bellekten çalışır. Birkaç bin bulguya kadar sorunsuzdur.
- Yazma önce `.tmp` dosyasına yapılır, sonra asıl dosyanın yerine konur. Böylece elektrik kesintisinde yarım dosya oluşmaz.
- İleride SQL Server'a geçmek için yalnızca `IFindingRepository` için yeni bir implementasyon yazmak yeterlidir.

---

## 1. Yerelde çalıştırma

**Gereksinimler:** Domain'e bağlı bir Windows PC ve .NET 8 SDK (Visual Studio 2022 17.8+ ile birlikte gelir).

1. `appsettings.Development.json` dosyasında kendi kullanıcınızı admin yapın:
   ```json
   "Roles": { "AdminUsers": [ "SIRKET\\ad.soyad" ] }
   ```
   `SIRKET` yerine domain adınızı yazın (komut satırında `whoami` çıktısındaki ön ek).
   Aynı değeri `appsettings.json` içindeki `Directory:DefaultDomain` ve `Roles` gruplarında da güncelleyin.
2. Çalıştırın:
   ```
   dotnet run
   ```
   veya Visual Studio'da **BulguPortal** profilini başlatın. Adres: http://localhost:5080
3. Tarayıcı Windows oturumunuzla otomatik giriş yapar. Edge ve Chrome'da localhost için ek ayar gerekmez. Firefox kullanıcı adı ve şifre sorabilir.

Yerelde:
- Veri `App_Data/Data` ve `App_Data/Uploads` klasörlerine yazılır.
- **Mailler gönderilmez.** Hepsi `App_Data/Mails` klasörüne `.eml` dosyası olarak düşer ve Outlook ile açılarak kontrol edilebilir. Gerçek SMTP'yi denemek için `Smtp:PickupDirectory` değerini boşaltın.
- Hatırlatma servisi saat beklemeden çalışır (`ReminderHour: 0`).

## 2. Ayarlar (appsettings.json)

| Bölüm | Ayar | Açıklama |
|---|---|---|
| Portal | `BaseUrl` | Maillerdeki "Bulguyu aç" bağlantısının adresi |
| | `Units` | Birim listesi (formdaki açılır liste) |
| | `ReminderDays` | Termine kaç gün kala hatırlatma gideceği |
| | `ReminderHour` | Hatırlatmaların gönderilmeye başlayacağı saat |
| | `OverdueCcEmails` | Gecikme maillerine bilgi olarak eklenecek adresler |
| Storage | `DataPath`, `UploadPath` | JSON ve görsel klasörleri. **Sunucuda site klasörünün dışında olmalı** (yeni sürüm yüklerken silinmesin) |
| | `MaxFileSizeMb`, `MaxFilesPerUpload` | Görsel sınırları |
| Smtp | `Host`, `Port`, `Security` | Şirket SMTP relay bilgisi. `Security`: `None`, `StartTls`, `SslOnConnect`, `Auto` |
| | `UserName`, `Password` | Relay kimlik doğrulama istemiyorsa boş bırakın |
| | `FromAddress` | Gönderen adresi (relay'de izinli olmalı) |
| Roles | `AdminGroups`, `DenetciGroups` | AD grupları, ör. `SIRKET\\BulguPortal_Denetci` |
| Directory | `DefaultDomain` | Kullanıcı adı domain'siz girilirse eklenecek domain |

> SMTP şifresi kullanılacaksa appsettings.json yerine sunucuda ortam değişkeni (`Smtp__Password`) olarak verin.

## 3. Sunucuya (IIS) kurulum

1. **Sunucuya .NET 8 Hosting Bundle kurun** ve ardından IIS'i yeniden başlatın (`iisreset`).
2. **IIS'te Windows Authentication özelliğini etkinleştirin:** Sunucu Yöneticisi → Rol ve Özellik Ekle → Web Server → Security → *Windows Authentication*.
3. **Yayın paketini çıkarın:**
   ```
   dotnet publish -c Release -o publish
   ```
   `publish` klasörünü sunucuya kopyalayın, ör. `D:\Sites\BulguPortal`.
4. **Veri klasörü oluşturun:** `D:\BulguPortalData` (appsettings.json içindeki `Storage` yollarıyla aynı).
5. **IIS Yöneticisi:**
   - Uygulama havuzu: *.NET CLR sürümü = Yönetilen kod yok*, adı `BulguPortal`.
   - Site: fiziksel yol `D:\Sites\BulguPortal`, havuz `BulguPortal`, bağlama ör. `bulguportal.sirket.local`.
   - Site → **Kimlik Doğrulama**: *Windows Kimlik Doğrulaması = Etkin*, *Anonim Kimlik Doğrulama = Devre dışı*.
6. **Klasör yetkisi:** `D:\BulguPortalData` klasörüne `IIS AppPool\BulguPortal` hesabı için **Değiştir** yetkisi verin.
7. **AD erişimi:** Havuz kimliği (ApplicationPoolIdentity), domain'e bağlı sunucuda bilgisayar hesabıyla AD'yi okuyabilir. Kısıtlı bir ortamdaysanız havuzu bir servis hesabıyla çalıştırın.
8. **SMTP:** Sunucu IP'sinin şirket SMTP relay'inde izinli olduğunu BT ile teyit edin.
9. **AD grupları:** `BulguPortal_Admin` ve `BulguPortal_Denetci` gruplarını oluşturun ve kullanıcıları ekleyin. Grup değişikliği kullanıcının oturumu yenilendiğinde geçerli olur.
10. **DNS:** Gerekirse `bulguportal.sirket.local` kaydı açtırın. Tarayıcılarda otomatik giriş için adres *Yerel intranet* bölgesinde olmalıdır (genelde GPO ile tanımlıdır).
11. **HTTPS (önerilir):** Şirket sertifikasıyla 443 bağlaması ekleyin ve `Portal:BaseUrl` değerini `https://` ile güncelleyin.

**Güncelleme:** Siteyi durdurun (veya `app_offline.htm` koyun), yeni `publish` çıktısını kopyalayın ve siteyi başlatın. Veri klasörü site dışında olduğu için etkilenmez.

## 4. Yedekleme

`D:\BulguPortalData` klasörünün tamamını (Data + Uploads) her gece yedekleyin. Örnek:

```
robocopy D:\BulguPortalData \\yedeksunucu\BulguPortal\%date:~-4%%date:~3,2%%date:~0,2% /MIR /R:2 /W:5
```

Geri yüklemek için klasörü yerine kopyalayıp uygulama havuzunu yeniden başlatmak yeterlidir.

## 5. .NET sürümü hakkında not

.NET 8'in Microsoft desteği 10 Kasım 2026'da sona erdi; artık güvenlik güncellemesi almıyor.
Kurum standardı izin verdiğinde .NET 10'a (LTS, Kasım 2028'e kadar destekli) geçmek için:

1. `BulguPortal.csproj` içinde `net8.0` → `net10.0`
2. `Microsoft.AspNetCore.Authentication.Negotiate` ve `System.DirectoryServices.AccountManagement` sürümleri → `10.0.*`
3. Sunucuya .NET 10 Hosting Bundle kurulumu

Kodda değişiklik gerekmez.

## Sonraki adımlar için fikirler

- Admin sayfası (birim listesi ve mail şablonlarını arayüzden yönetme)
- Haftalık açık bulgu özeti maili
- Bulgu kategorisi / denetim dönemi alanları
- Raporlama sayfası (birim bazında açık/geciken grafikleri)
