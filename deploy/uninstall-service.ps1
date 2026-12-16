<#
.SYNOPSIS
    Bulgu Portalı Windows servisini kaldırır.

.DESCRIPTION
    Servisi durdurur ve siler, güvenlik duvarı kuralını kaldırır.
    Uygulama dosyalarına ve VERİ klasörlerine (bulgular, görseller) DOKUNMAZ;
    gerekirse onları elle silebilirsiniz. Yönetici olarak çalıştırılmalıdır.
#>
[CmdletBinding()]
param(
    [string]$ServiceName = "BulguPortal",
    [string]$DisplayName = "Bulgu Portalı"
)

$ErrorActionPreference = "Stop"

$svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($svc) {
    if ($svc.Status -ne "Stopped") {
        Stop-Service -Name $ServiceName -Force
        $svc.WaitForStatus("Stopped", [TimeSpan]::FromSeconds(60))
    }
    & sc.exe delete $ServiceName | Out-Null
    Write-Host "Servis kaldırıldı: $ServiceName" -ForegroundColor Green
}
else {
    Write-Host "Servis bulunamadı: $ServiceName"
}

Get-NetFirewallRule -DisplayName "$DisplayName (*" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Write-Host "Uygulama ve veri klasörleri silinmedi."
