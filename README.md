# Bulgu Portalı

Çalışma grubu ile iş birimlerinin ortak kullandığı bulgu takip portalı.
ASP.NET Core 8 (Razor Pages), Windows/AD girişi, JSON dosya deposu, klasörde görseller ve SMTP bildirimleri.

## Özellikler

- **Giriş sayfası:** "Windows oturumumla giriş yap" ile tek tıkla (şifresiz) veya AD kullanıcı adı ve şifresiyle giriş yapılır. Roller AD gruplarından gelir. Oturum 8 saat hareketsizlikte kapanır; çıkış düğmesi vardır. Portal üzerinden 5 hatalı şifre denemesinden sonra 10 dakika beklenir (AD hesabı kilitlenmesin diye).
- **Ayarlar (yalnızca admin):** Tip, Platform, Öncelik ve Sayfa/Bileşen listeleri arayüzden yönetilir. Her listenin altında hangi değerin kaç bulguda kullanıldığı görünür.
- **Bulgular:** Herkes tüm bulguları görür, filtreler, arar ve Excel'e (CSV) aktarabilir.
- **Sınıflandırma:** Tip, Platform, Sayfa, Bileşen (sayfaya göre süzülür) ve Öncelik. Değer listeleri Ayarlar sayfasından yönetilir. (Birim ve Risk alanları kaldırıldı; eski kayıtlardaki değerler dosyada durur ama gösterilmez.)
- **Açıklama editörü:** Kalın/italik, başlık, liste, renk ve bağlantı desteği vardır. Ekran görüntüsü **Ctrl+V** ile yapıştırılabilir veya sürükleyip bırakılabilir. Görseller kaydederken dosyaya çevrilir ve HTML güvenlik için temizlenir.
- **Ek görseller:** Bulgu detayında kanıt görselleri ayrıca yüklenebilir (JPG/PNG/GIF/WEBP). Dosya içeriği kontrol edilir ve görseller oturum kontrolüyle sunulur.
- **Sorumlu seçimi:** Bir bulguya birden fazla sorumlu atanabilir; her sorumlu bulgu üzerinde işlem yapabilir ve maillerin hepsini alır. Ayarlar'da bir AD grubu tanımlanırsa sorumlular yalnızca o grubun üyeleri arasından işaretlenerek seçilir; grup üyelerinden istenenler Ayarlar'da listeden çıkarılabilir. Grup tanımlı değilse AD'de isimle aranır. Bulgular açılış tarihine ve açık kaldıkları gün sayısına göre izlenir.
- **Aşama takibi:** Her işlem kimin, ne zaman ve hangi açıklamayla yaptığıyla birlikte geçmişe yazılır.
- **Mail:** Atama, aşama değişikliği ve yorumda mail gider.
- **Eşzamanlılık:** İki kişi aynı bulguyu aynı anda değiştirirse ikincisi uyarı alır; veri ezilmez.

## Roller

| Rol | Kim | Yetkiler |
|---|---|---|
| Admin | `Roles:AdminGroups` / `AdminUsers` | Denetçinin tüm yetkileri + Ayarlar sayfası |
| Denetçi | `Roles:DenetciGroups` / `DenetciUsers` | Bulgu açma, düzenleme, sorumlu değiştirme, yayınlama, iptal; açtığı bulguları onaylayıp kapatma |
| Sorumlu | Bulguya atanan kişiler | Çalışmaya başlama, onaya gönderme, görsel yükleme |
| Diğer domain kullanıcıları | Herkes | Tüm bulguları görme, yorum yazma |

## Aşamalar

```
Taslak ─Yayınla─▶ Açık ─Çalışmaya başla─▶ Çalışılıyor ─Onaya gönder─▶ Onayda ─Onayla ve kapat─▶ Kapandı
                   └───────────── Onaya gönder ─────────────┘              │
                                             Çalışılıyor ◀─Geri gönder─────┘
Kapanmamış her aşama ─İptal─▶ İptal
```

| İşlem | Kim yapar |
|---|---|
| Yayınla, İptal | Denetçi |
| Çalışmaya başla, Onaya gönder | Bulgunun sorumluları (denetçi de yapabilir) |
| Onayla ve kapat, Geri gönder | Bulguyu açan kişi (açan kişi ayrıldıysa admin) |

Onaya gönderilen bulgu için bulguyu açan kişiye "Onayınızı bekliyor" maili gider; ana sayfada "Onayınızı bekleyenler" listesinde görünür.

Geçişler ve yetkiler tek yerde tanımlıdır: `Services/Workflow/FindingWorkflow.cs`.

## Proje yapısı

```
Models/                 Finding, UserRef, Attachment, Comment, StatusChange, enum'lar
Options/                appsettings bölümlerine karşılık gelen ayar sınıfları
Security/               Giriş (AD şifre doğrulama, Windows oturumu), AD grubu → rol eşleme, yetki politikaları
Services/Settings/      Ayarlar sayfasındaki listelerin saklanması (Data/Settings/lookups.json)
Services/Storage/       JsonFindingRepository (JSON), LocalAttachmentStore (görseller)
Services/Users/         Active Directory'den ad/e-posta okuma ve kullanıcı arama
Services/Workflow/      Aşama geçişleri ve kurallar
Services/RichText/      Açıklama editörü HTML'inin temizlenmesi, yapıştırılan görsellerin dosyaya çevrilmesi
Services/Mail/          SMTP gönderimi (MailKit), mail kuyruğu, bildirim şablonları, mail logu
Pages/                  Genel bakış (aşama akış şeridi), bulgu listesi, yeni bulgu, düzenleme, detay, ayarlar, giriş
wwwroot/css/site.css    Tasarım: renkler ve ölçüler dosyanın başındaki değişkenlerde (--pine, --canvas ...)
```

## Veri yapısı

```
Data/
  Findings/BLG-2026-0001.json   ← bulgu + aşama geçmişi + yorumlar + görsel bilgileri
  Settings/lookups.json         ← Ayarlar sayfasındaki listeler
  Logs/mail-2026-12.log         ← gönderilen ve başarısız mailler (satır başına bir JSON).
                                  mode: "smtp" = sunucuya gönderildi, "pickup" = gönderilmedi, klasöre yazıldı;
                                  details: sunucu yanıtı (BT'nin ileti izlemesi için kuyruk numarası)
Uploads/
  BLG-2026-0001/3f2a…c1.jpg     ← görseller (diskte GUID adıyla saklanır)
```

- Açıklama HTML olarak saklanır. Editöre yapıştırılan görseller `Uploads/{BulguNo}/` klasörüne dosya olarak yazılır ve açıklamada yalnızca adresleri tutulur. Açıklamadan silinen görselin dosyası da silinir.
- Listelerden bir değer kaldırılırsa, o değeri kullanan eski bulgular bozulmaz; düzenlemede eski değer seçili kalır.
- Açılışta tüm bulgular belleğe alınır; liste ve filtreler bellekten çalışır. Birkaç bin bulguya kadar sorunsuzdur.
- Yazma önce `.tmp` dosyasına yapılır, sonra asıl dosyanın yerine konur. Böylece elektrik kesintisinde yarım dosya oluşmaz.
- İleride SQL Server'a geçmek için yalnızca `IFindingRepository` için yeni bir implementasyon yazmak yeterlidir.

---

## 1. Yerelde çalıştırma

**Gereksinimler:** Domain'e bağlı bir Windows PC ve .NET 8 SDK (Visual Studio 2022 17.8+ ile birlikte gelir).

1. `appsettings.json` dosyasında kendi kullanıcınızı admin yapın (domain'li veya domain'siz yazılabilir):
   ```json
   "Roles": { "AdminUsers": [ "SIRKET\\12345" ] }
   ```
   Değişiklikten sonra portaldan **çıkış yapıp tekrar girin**; roller girişte belirlenir.
   Hangi kullanıcıyla ve hangi rolle girdiğinizi görmek için sağ üstteki adınızın üzerine gelin.
   > Not: Aynı listeyi `appsettings.Development.json` içine de yazarsanız, oradaki değerler buradakilerin üzerine yazılır.
   `SIRKET` yerine domain adınızı yazın (komut satırında `whoami` çıktısındaki ön ek).
   Aynı değeri `appsettings.json` içindeki `Directory:DefaultDomain` ve `Roles` gruplarında da güncelleyin.
2. Çalıştırın:
   ```
   dotnet run
   ```
   veya Visual Studio'da **BulguPortal** profilini başlatın. Adres: http://localhost:5080
3. Giriş sayfasında **Windows oturumumla giriş yap** düğmesine basın. Edge ve Chrome'da localhost için ek ayar gerekmez. Firefox kullanıcı adı ve şifre sorabilir.

Yerelde:
- Veri `App_Data/Data` ve `App_Data/Uploads` klasörlerine yazılır.
- **Mailler gönderilmez.** Hepsi `App_Data/Mails` klasörüne `.eml` dosyası olarak düşer ve Outlook ile açılarak kontrol edilebilir. Gerçek SMTP'yi denemek için **`appsettings.Development.json`** içindeki `Smtp:PickupDirectory` değerini `""` yapın.
- SMTP ayarlarını **Ayarlar → Mail (SMTP) testi** bölümünden deneyebilirsiniz; sonuç ve sunucu yanıtı ekranda görünür.

## 2. Ayarlar (appsettings.json)

| Bölüm | Ayar | Açıklama |
|---|---|---|
| Portal | `BaseUrl` | Maillerdeki "Bulguyu aç" bağlantısının adresi |
| Lookups | `AssigneeGroup` | Sorumlu grubunun ilk değeri (sonra Ayarlar'dan değiştirilir) |
| | `Units`, `IssueTypes`, `Platforms`, `Priorities`, `Products` | Listelerin **yalnızca ilk** değerleri. İlk çalıştırmada `Data/Settings/lookups.json` dosyasına kopyalanır; sonrasında listeler Ayarlar sayfasından yönetilir |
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
   - Site → **Kimlik Doğrulama**: *Windows Kimlik Doğrulaması = Etkin* ve *Anonim Kimlik Doğrulama = Etkin*.
     Anonim açık olmalı ki giriş sayfası açılabilsin; Windows doğrulaması yalnızca "Windows oturumumla giriş yap" düğmesinde devreye girer. Diğer tüm sayfalar uygulama tarafından oturum ister.
6. **Klasör yetkisi:** `D:\BulguPortalData` klasörüne `IIS AppPool\BulguPortal` hesabı için **Değiştir** yetkisi verin.
7. **AD erişimi:** Havuz kimliği (ApplicationPoolIdentity), domain'e bağlı sunucuda bilgisayar hesabıyla AD'yi okuyabilir. Kısıtlı bir ortamdaysanız havuzu bir servis hesabıyla çalıştırın.
8. **SMTP:** Sunucu IP'sinin şirket SMTP relay'inde izinli olduğunu BT ile teyit edin.
9. **AD grupları:** `BulguPortal_Admin`, `BulguPortal_Denetci` ve (sorumlu listesi için) `BulguPortal_Sorumlu` gruplarını oluşturun ve kullanıcıları ekleyin. Grup değişikliği kullanıcının oturumu yenilendiğinde geçerli olur.
10. **DNS:** Gerekirse `bulguportal.sirket.local` kaydı açtırın. Tarayıcılarda otomatik giriş için adres *Yerel intranet* bölgesinde olmalıdır (genelde GPO ile tanımlıdır).
11. **HTTPS (zorunlu sayın):** Giriş sayfasında AD şifresi gönderildiği için site mutlaka HTTPS ile yayınlanmalıdır. Şirket sertifikasıyla 443 bağlaması ekleyin, HTTP'yi HTTPS'e yönlendirin ve `Portal:BaseUrl` değerini `https://` ile güncelleyin.

**Güncelleme:** Siteyi durdurun (veya `app_offline.htm` koyun), yeni `publish` çıktısını kopyalayın ve siteyi başlatın. Veri klasörü site dışında olduğu için etkilenmez.

## 3b. Windows servisi olarak kurulum (IIS yerine)

IIS kullanmak istemezseniz uygulama kendi web sunucusuyla (Kestrel) **Windows servisi** olarak çalışabilir.
Sunucu açılınca otomatik başlar, çökerse 1 dakika sonra yeniden başlar. Windows (AD) girişi bu modda da çalışır.
IIS ve servis yöntemlerinden **yalnızca birini** kullanın.

**Gereksinimler:** Sunucuda **.NET 8 Hosting Bundle** veya **ASP.NET Core Runtime 8** kurulu olmalı.

1. Proje klasöründe yayın paketini hazırlayın:
   ```
   dotnet publish -c Release -r win-x64 --self-contained false -o publish
   ```
2. `publish` ve `deploy` klasörlerini sunucuya kopyalayın (aynı üst klasörde dursunlar).
3. PowerShell'i **yönetici olarak** açıp kurun:
   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\deploy\install-service.ps1
   ```
   Betik şunları yapar: dosyaları `C:\BulguPortal\app` klasörüne kopyalar, `BulguPortal` servisini oluşturur,
   servis hesabına veri klasörlerinde (Storage:DataPath / UploadPath) yazma yetkisi verir, güvenlik duvarında
   portu açar, servisi başlatıp giriş sayfasını test eder.
4. İlk kurulumdan sonra `C:\BulguPortal\app\appsettings.json` içindeki SMTP, AD grubu, `Portal:BaseUrl` ve veri yolu
   ayarlarını düzenleyip `Restart-Service BulguPortal` ile servisi yeniden başlatın.

Betik parametreleri:

| Parametre | Varsayılan | Açıklama |
|---|---|---|
| `-InstallPath` | `C:\BulguPortal\app` | Uygulama klasörü |
| `-Account` | `NT AUTHORITY\NetworkService` | Servis hesabı. Domain hesabı (`SIRKET\svc_bulgu`, şifre sorulur) veya gMSA (`SIRKET\gmsa_bulgu$`) olabilir |
| `-Urls` | `http://*:5080` | Dinlenecek adres. HTTPS'i appsettings'te tanımladıysanız `""` verin |
| `-FirewallPort` | `5080` | Güvenlik duvarında açılacak port (`0`: kural ekleme) |

**Güncelleme:** Yeni sürümü yayınlayıp aynı betiği tekrar çalıştırın. Servis durdurulur, dosyalar güncellenir,
sunucudaki `appsettings*.json` dosyaları **korunur**, servis yeniden başlatılır. Veri klasörüne dokunulmaz.

**Kaldırma:** `.\deploy\uninstall-service.ps1` (servisi ve güvenlik duvarı kuralını siler; uygulama ve veri klasörleri kalır).

**Günlükler:** Olay Görüntüleyicisi → Windows Günlükleri → Uygulama, kaynak `BulguPortal`. Mail kayıtları her zamanki gibi `Data/Logs` altında.

**HTTPS (önerilir; giriş sayfasında şifre gönderilir):** Sertifikayı sunucunun *Yerel Bilgisayar → Kişisel* deposuna yükleyin,
servis hesabına sertifikanın özel anahtarı için okuma izni verin (certlm.msc → sertifika → Tüm Görevler → Özel Anahtarları Yönet),
`appsettings.json` dosyasına şunu ekleyin ve betiği `-Urls "" -FirewallPort 443` ile çalıştırın:
```json
"Kestrel": {
  "Endpoints": {
    "Http":  { "Url": "http://*:80" },
    "Https": {
      "Url": "https://*:443",
      "Certificate": { "Subject": "bulguportal.sirket.local", "Store": "My", "Location": "LocalMachine" }
    }
  }
}
```

**Windows girişi (Kerberos) notu:** Kullanıcılar portala sunucunun kendi adı yerine bir takma adla
(ör. `bulguportal.sirket.local`) giriyorsa, BT ekibinin bu ad için SPN tanımlaması gerekir:
- NETWORK SERVICE kullanılıyorsa: `setspn -S HTTP/bulguportal.sirket.local SUNUCUADI`
- Domain servis hesabı kullanılıyorsa: `setspn -S HTTP/bulguportal.sirket.local SIRKET\svc_bulgu`

SPN yoksa tarayıcı NTLM'e düşer ve giriş genelde yine çalışır; ama bazı tarayıcılarda şifre penceresi çıkabilir.

## 3c. Windows servisi: betik olmadan elle kurulum

PowerShell betiğini kullanamıyorsanız aynı kurulumu **yönetici olarak açılmış Komut İstemi (cmd)** ile yapabilirsiniz.
Aşağıdaki örnekler: uygulama `C:\BulguPortal\app`, veri `D:\BulguPortalData`, port `5080`, servis hesabı `NETWORK SERVICE`.

**1. Ön koşul:** Sunucuya **.NET 8 Hosting Bundle** (veya ASP.NET Core Runtime 8) kurun. Kontrol:
```
dotnet --list-runtimes
```
Çıktıda `Microsoft.AspNetCore.App 8.x` görünmeli.

**2. Dosyalar:** Geliştirme bilgisayarında `dotnet publish -c Release -r win-x64 --self-contained false -o publish`
çalıştırın, `publish` klasörünün **içeriğini** sunucuda `C:\BulguPortal\app` klasörüne kopyalayın.
`C:\BulguPortal\app\BulguPortal.exe` dosyası orada olmalı.

**3. Ayarlar:** `C:\BulguPortal\app\appsettings.json` dosyasını açın:
- En üste dinlenecek adresi ekleyin: `"Urls": "http://*:5080",`
- `Storage:DataPath` ve `UploadPath` değerlerini kontrol edin (ör. `D:\\BulguPortalData\\Data`)
- SMTP, `Directory:DefaultDomain`, `Roles` ve `Portal:BaseUrl` (ör. `http://SUNUCUADI:5080`) değerlerini girin

**4. Klasörler ve yetkiler:**
```
mkdir D:\BulguPortalData
icacls "D:\BulguPortalData" /grant "NT AUTHORITY\NetworkService:(OI)(CI)M" /T
icacls "C:\BulguPortal\app" /grant "NT AUTHORITY\NetworkService:(OI)(CI)RX"
```

**5. Servisi oluşturun** (`=` işaretinden sonraki boşluklar gereklidir):
```
sc.exe create BulguPortal binPath= "C:\BulguPortal\app\BulguPortal.exe" start= auto obj= "NT AUTHORITY\NetworkService" DisplayName= "Bulgu Portali"
sc.exe description BulguPortal "Bulgu takip portali"
sc.exe failure BulguPortal reset= 86400 actions= restart/60000/restart/60000/restart/60000
```
Son satır: servis çökerse 1 dakika sonra yeniden başlar.

Domain servis hesabı kullanacaksanız servisi oluşturduktan sonra **services.msc → Bulgu Portali → Özellikler →
Oturum Aç** sekmesinden hesabı ve şifresini girin (bu ekran "hizmet olarak oturum aç" hakkını da verir).
4. adımdaki `icacls` komutlarında `NT AUTHORITY\NetworkService` yerine o hesabı yazın.

**6. Olay günlüğü kaynağı** (hataların Olay Görüntüleyicisi'ne yazılabilmesi için, bir kez):
```
eventcreate /ID 1 /L APPLICATION /T INFORMATION /SO BulguPortal /D "Bulgu Portali kuruldu"
```

**7. Güvenlik duvarı:**
```
netsh advfirewall firewall add rule name="Bulgu Portali (5080)" dir=in action=allow protocol=TCP localport=5080 profile=domain,private
```

**8. Başlatın ve deneyin:**
```
sc.exe start BulguPortal
sc.exe query BulguPortal
```
`STATE` satırında `RUNNING` görünmeli. Sunucuda tarayıcıdan `http://localhost:5080` adresini açın; giriş sayfası gelmeli.

**Güncelleme (elle):**
```
sc.exe stop BulguPortal
robocopy "C:\yeni\publish" "C:\BulguPortal\app" /E /XF appsettings*.json
sc.exe start BulguPortal
```
`/XF appsettings*.json` sunucudaki ayarlarınızın üzerine yazılmasını önler. Yeni sürümle silinen dosyalar
kalırsa sorun çıkmaz; tamamen temiz kurulum için klasörü (ayar dosyalarını yedekleyip) boşaltıp yeniden kopyalayın.

**Kaldırma (elle):**
```
sc.exe stop BulguPortal
sc.exe delete BulguPortal
netsh advfirewall firewall delete rule name="Bulgu Portali (5080)"
```

**Servis başlamıyorsa:**
- Olay Görüntüleyicisi → Windows Günlükleri → Uygulama altında `BulguPortal` ve `.NET Runtime` kayıtlarına bakın.
- Hatayı doğrudan görmek için servisi durdurup uygulamayı komut satırından çalıştırın:
  ```
  cd /d C:\BulguPortal\app
  BulguPortal.exe
  ```
  Ekrandaki hata mesajı sorunu gösterir (ör. port kullanımda, appsettings.json'da yazım hatası, ASP.NET Core 8 Runtime eksik). Ctrl+C ile kapatın.
- Sık görülenler: `appsettings.json` içinde ters bölünün tek yazılması (`D:\Data` yerine `D:\\Data` olmalı),
  veri klasöründe yetki eksikliği, 5080 portunun başka bir uygulamada kullanılması.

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

- Mail şablonlarını arayüzden yönetme
- Haftalık açık bulgu özeti maili
- Release / sürüm alanı
- Raporlama sayfası (sayfa bazında açık bulgu ve ortalama kapanma süresi grafikleri)
