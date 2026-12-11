# اسکریپت نصب یک‌کلیک تقویم شمسی (MSIX) روی ویندوز ۱۱
# روی این فایل راست‌کلیک کرده و Run with PowerShell را بزنید

$ErrorActionPreference = "Stop"

# درخواست دسترسی Administrator برای نصب گواهی Self-Signed
$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host "در حال درخواست دسترسی Administrator برای نصب گواهی..." -ForegroundColor Yellow
    Start-Process powershell -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    exit
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$cerPath = Join-Path $scriptDir "ShamsiTray.cer"
$msixPath = Join-Path $scriptDir "ShamsiTray_x64.msix"

if (-not (Test-Path $cerPath)) {
    Write-Error "فایل گواهی ShamsiTray.cer پیدا نشد!"
    pause
    exit 1
}

if (-not (Test-Path $msixPath)) {
    Write-Error "فایل نصبی ShamsiTray_x64.msix پیدا نشد!"
    pause
    exit 1
}

Write-Host "۱. در حال ثبت گواهی دیجیتال در ویندوز (TrustedPeople & Root)..." -ForegroundColor Cyan
Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null
Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\LocalMachine\Root" | Out-Null

Write-Host "۲. در حال نصب پکیج تقویم شمسی (MSIX)..." -ForegroundColor Cyan
Add-AppxPackage -Path $msixPath -ForceApplicationShutdown

Write-Host ""
Write-Host "نصب با موفقیت انجام شد! اکنون می‌توانید «تقویم شمسی» را از منوی Start اجرا کنید." -ForegroundColor Green
Write-Host "نکته: برای پین کردن آیکون عدد روز در نوار وظیفه، از Settings > Personalization > Taskbar > Other system tray icons گزینه تقویم شمسی را روشن کنید." -ForegroundColor Gray
pause
