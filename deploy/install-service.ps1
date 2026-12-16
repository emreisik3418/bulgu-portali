<#
.SYNOPSIS
    Bulgu Portalı'nı Windows servisi olarak kurar veya günceller.

.DESCRIPTION
    - Yayın (publish) klasöründeki dosyaları kurulum klasörüne kopyalar.
      Güncellemede mevcut appsettings*.json dosyalarına DOKUNMAZ (ayarlarınız korunur).
    - Servis yoksa oluşturur (otomatik başlar, çökerse 1 dk sonra yeniden başlar), varsa durdurup günceller.
    - Servis hesabına veri klasörlerinde (Storage:DataPath / UploadPath) değiştirme yetkisi verir.
    - Güvenlik duvarında portu açar ve servisi başlatır.

    Yönetici olarak çalıştırılmalıdır.

.EXAMPLE
    # Varsayılanlarla (NETWORK SERVICE hesabı, http://*:5080)
    .\deploy\install-service.ps1

.EXAMPLE
    # Domain servis hesabıyla ve farklı portla
    .\deploy\install-service.ps1 -Account "SIRKET\svc_bulguportal" -Urls "http://*:8080"

.EXAMPLE
    # Kestrel'de HTTPS appsettings.json içinde tanımlıysa (README'ye bakın) adres parametresi verilmez
    .\deploy\install-service.ps1 -Urls "" -FirewallPort 443
#>
[CmdletBinding()]
param(
    # dotnet publish çıktısının bulunduğu klasör
    [string]$SourcePath = (Join-Path $PSScriptRoot "..\publish"),

    # Uygulamanın kurulacağı klasör
    [string]$InstallPath = "C:\BulguPortal\app",

    [string]$ServiceName = "BulguPortal",
    [string]$DisplayName = "Bulgu Portalı",

    # Servisin çalışacağı hesap. "NT AUTHORITY\NetworkService" veya "DOMAIN\hesap" (şifre sorulur)
    # ya da gMSA için "DOMAIN\hesap$" (şifre gerekmez).
    [string]$Account = "NT AUTHORITY\NetworkService",

    # Dinlenecek adres(ler). Boş bırakılırsa appsettings.json → Kestrel:Endpoints kullanılır.
    [string]$Urls = "http://*:5080",

    # Güvenlik duvarında açılacak port (0: kural ekleme)
    [int]$FirewallPort = 5080
)

$ErrorActionPreference = "Stop"

function Write-Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }

# ---------- Ön kontroller ----------
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw "Bu betik yönetici olarak çalıştırılmalıdır (PowerShell'i 'Yönetici olarak çalıştır' ile açın)." }

$resolved = Resolve-Path $SourcePath -ErrorAction SilentlyContinue
if (-not $resolved -or -not (Test-Path (Join-Path $resolved.Path "BulguPortal.exe"))) {
    throw "Yayın klasöründe BulguPortal.exe bulunamadı. Önce proje klasöründe şunu çalıştırın:`n  dotnet publish -c Release -r win-x64 --self-contained false -o publish"
}
$SourcePath = $resolved.Path

$runtimes = @()
try { $runtimes = & dotnet --list-runtimes 2>$null } catch { }
if (-not ($runtimes -match "Microsoft\.AspNetCore\.App 8\.")) {
    Write-Warning "Sunucuda ASP.NET Core 8 Runtime görünmüyor. .NET 8 Hosting Bundle veya ASP.NET Core Runtime 8 kurulmalı."
}

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue

# ---------- Servisi durdur (güncelleme) ----------
if ($existing) {
    Write-Step "Mevcut servis durduruluyor"
    if ($existing.Status -ne "Stopped") {
        Stop-Service -Name $ServiceName -Force
        (Get-Service $ServiceName).WaitForStatus("Stopped", [TimeSpan]::FromSeconds(60))
    }
}

# ---------- Dosyaları kopyala ----------
Write-Step "Dosyalar kopyalanıyor: $SourcePath -> $InstallPath"
New-Item -ItemType Directory -Force -Path $InstallPath | Out-Null

$keepConfig = Test-Path (Join-Path $InstallPath "appsettings.json")
$exclude = @()
if ($keepConfig) {
    # Güncellemede sunucudaki ayar dosyaları korunur
    $exclude = Get-ChildItem $InstallPath -Filter "appsettings*.json" | ForEach-Object { $_.Name }
    Write-Host "Korunan ayar dosyaları: $($exclude -join ', ')"
}
# /MIR: yayında olmayan eski dosyalar silinir (App_Data ve ayar dosyaları hariç)
$robo = @($SourcePath, $InstallPath, "/MIR", "/NFL", "/NDL", "/NJH", "/NJS", "/NP", "/XD", "App_Data", "logs")
if ($exclude.Count -gt 0) { $robo += "/XF"; $robo += $exclude }
& robocopy @robo | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Dosyalar kopyalanamadı (robocopy çıkış kodu $LASTEXITCODE)." }

# ---------- Veri klasörü yetkileri ----------
Write-Step "Veri klasörü yetkileri veriliyor ($Account)"
$settingsFile = Join-Path $InstallPath "appsettings.json"
$settings = Get-Content $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
$paths = @($settings.Storage.DataPath, $settings.Storage.UploadPath) | Where-Object { $_ } | ForEach-Object {
    if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $InstallPath $_ }
}
foreach ($p in $paths) {
    New-Item -ItemType Directory -Force -Path $p | Out-Null
    & icacls $p /grant "$($Account):(OI)(CI)M" /T /Q | Out-Null
    Write-Host "  $p"
}
# Uygulama klasörüne okuma yetkisi
& icacls $InstallPath /grant "$($Account):(OI)(CI)RX" /Q | Out-Null

# Olay günlüğü kaynağı (servis hesabı yönetici olmadığından önceden oluşturulur)
if (-not [Diagnostics.EventLog]::SourceExists("BulguPortal")) {
    [Diagnostics.EventLog]::CreateEventSource("BulguPortal", "Application")
}

# ---------- Servisi oluştur / güncelle ----------
$exe = "`"$(Join-Path $InstallPath 'BulguPortal.exe')`""
if (-not $existing) {
    Write-Step "Servis oluşturuluyor: $ServiceName"
    $params = @{
        Name           = $ServiceName
        BinaryPathName = $exe
        DisplayName    = $DisplayName
        Description    = "Bulgu takip portalı (ASP.NET Core)"
        StartupType    = "Automatic"
    }
    New-Service @params | Out-Null
}
else {
    Set-Service -Name $ServiceName -StartupType Automatic
}

# Hesap (NETWORK SERVICE / gMSA şifresiz; domain hesabı için şifre sorulur)
$plain = ""
if (-not ($Account -match '^NT AUTHORITY\\' -or $Account -match '\$$')) {
    $cred = Get-Credential -UserName $Account -Message "$Account hesabının şifresi"
    $plain = $cred.GetNetworkCredential().Password
}
$wmiSvc = Get-CimInstance -ClassName Win32_Service -Filter "Name='$ServiceName'"
$result = Invoke-CimMethod -InputObject $wmiSvc -MethodName Change -Arguments @{ StartName = $Account; StartPassword = $plain }
$plain = $null
if ($result.ReturnValue -ne 0) {
    throw "Servis hesabı ayarlanamadı (Win32_Service.Change sonucu $($result.ReturnValue)). Hesap adını ve şifreyi kontrol edin."
}

# Çökerse 1 dakika sonra yeniden başlat; sayaç günde bir sıfırlanır
& sc.exe failure $ServiceName reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
& sc.exe failureflag $ServiceName 1 | Out-Null

# Ortam değişkenleri (yalnızca bu servis için)
$envVars = @("ASPNETCORE_ENVIRONMENT=Production")
if ($Urls) { $envVars += "ASPNETCORE_URLS=$Urls" }
New-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" -Name "Environment" `
    -PropertyType MultiString -Value $envVars -Force | Out-Null

# ---------- Güvenlik duvarı ----------
if ($FirewallPort -gt 0) {
    $ruleName = "$DisplayName ($FirewallPort)"
    if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
        Write-Step "Güvenlik duvarında $FirewallPort portu açılıyor"
        New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $FirewallPort -Action Allow -Profile Domain,Private | Out-Null
    }
}

# ---------- Başlat ve kontrol et ----------
Write-Step "Servis başlatılıyor"
Start-Service -Name $ServiceName
Start-Sleep -Seconds 5
$svc = Get-Service -Name $ServiceName
if ($svc.Status -ne "Running") {
    throw "Servis başlamadı. Olay Görüntüleyicisi > Windows Günlükleri > Uygulama altında 'BulguPortal' ve '.NET Runtime' kayıtlarına bakın. Domain hesabı kullanıyorsanız hesabın 'Hizmet olarak oturum aç' (Log on as a service) hakkı olmalıdır."
}

$testUrl = if ($Urls) { ($Urls -split ';')[0] -replace '\*|\+|0\.0\.0\.0', 'localhost' } else { $null }
if ($testUrl) {
    try {
        # Giriş sayfası anonim açılır; 200 dönmesi uygulamanın ayakta olduğunu gösterir
        $r = Invoke-WebRequest -Uri "$testUrl/Account/Login" -UseBasicParsing -TimeoutSec 20
        Write-Host "Giriş sayfası yanıt verdi: HTTP $($r.StatusCode)" -ForegroundColor Green
    }
    catch { Write-Warning "Servis çalışıyor ama $testUrl yanıt vermedi: $($_.Exception.Message)" }
}

Write-Host "`nKurulum tamamlandı. Servis: $ServiceName ($($svc.Status)), klasör: $InstallPath" -ForegroundColor Green
if (-not $keepConfig) {
    Write-Host "İlk kurulum: $settingsFile içindeki SMTP, AD grubu ve veri yolu ayarlarını kontrol edip servisi yeniden başlatın:" -ForegroundColor Yellow
    Write-Host "  Restart-Service $ServiceName"
}
