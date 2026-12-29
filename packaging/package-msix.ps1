param(
    [Parameter(Mandatory = $true)][string]$PublishDirectory,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [Parameter(Mandatory = $true)][string]$AiAssetsDirectory
)

$ErrorActionPreference = 'Stop'
$PublishDirectory = (Resolve-Path $PublishDirectory).Path
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path
$AiAssetsDirectory = (Resolve-Path $AiAssetsDirectory).Path
$bundleRoot = Join-Path $OutputDirectory 'Au2M8-Windows-Bundle'
$installer = Join-Path $bundleRoot 'Installer'
$stage = Join-Path $OutputDirectory 'msix-stage'
Remove-Item $bundleRoot, $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $bundleRoot, $installer, $stage | Out-Null
Copy-Item (Join-Path $PublishDirectory '*') $bundleRoot -Recurse -Force
Copy-Item (Join-Path $PublishDirectory '*') $stage -Recurse -Force

# The model/runtime are shipped once in the bundle. The MSIX installer copies them
# into per-user LocalAppData so the packaged app can use them without network access.
foreach ($folder in @('Runtime', 'Models', 'Licenses')) {
    $source = Join-Path $AiAssetsDirectory $folder
    if (-not (Test-Path $source)) { throw "Required offline AI asset folder is missing: $source" }
    Copy-Item $source (Join-Path $bundleRoot $folder) -Recurse -Force
}

# Generate the package's required PNG logos using only Windows System.Drawing.
Add-Type -AssemblyName System.Drawing
$assets = Join-Path $stage 'Assets'
New-Item -ItemType Directory -Force -Path $assets | Out-Null
foreach ($size in @(50, 44, 150, 310)) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $rect = [System.Drawing.Rectangle]::new(0, 0, $size, $size)
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, [System.Drawing.Color]::FromArgb(0,153,245), [System.Drawing.Color]::FromArgb(75,205,255), 45)
    $g.FillRectangle($brush, $rect)
    $fontSize = [Math]::Max(7, [int]($size * 0.19))
    $font = [System.Drawing.Font]::new('Arial', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $format = [System.Drawing.StringFormat]::new()
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $g.DrawString('Au2M8', $font, $textBrush, [System.Drawing.RectangleF]::new(0, 0, $size, $size), $format)
    $name = switch ($size) { 50 { 'StoreLogo.png' } 44 { 'Square44x44Logo.png' } 150 { 'Square150x150Logo.png' } 310 { 'Wide310x310Logo.png' } }
    $bmp.Save((Join-Path $assets $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $textBrush.Dispose(); $format.Dispose(); $font.Dispose(); $brush.Dispose(); $g.Dispose(); $bmp.Dispose()
}

$manifest = @'
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:desktop="http://schemas.microsoft.com/appx/manifest/desktop/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap desktop rescap">
  <Identity Name="LegitByDefault.Au2M8" Publisher="CN=Au2M8 Local Build" Version="__VERSION__" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>Au2M8</DisplayName>
    <PublisherDisplayName>LegitByDefault</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources><Resource Language="en-us" /></Resources>
  <Applications>
    <Application Id="Au2M8" Executable="Au2M8.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="Au2M8" Description="Offline desktop automation" BackgroundColor="#0099F5"
                          Square150x150Logo="Assets\Square150x150Logo.png" Square44x44Logo="Assets\Square44x44Logo.png" />
      <Extensions>
        <desktop:Extension Category="windows.fullTrustProcess" Executable="Au2M8.exe">
          <desktop:FullTrustProcess />
        </desktop:Extension>
      </Extensions>
    </Application>
  </Applications>
  <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
</Package>
'@
$packageVersion = if ($env:GITHUB_RUN_NUMBER) { "1.0.$($env:GITHUB_RUN_NUMBER).0" } else { '1.0.0.0' }
$manifest = $manifest.Replace('__VERSION__', $packageVersion)
Set-Content -Path (Join-Path $stage 'AppxManifest.xml') -Value $manifest -Encoding UTF8

$makeAppx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\MakeAppx.exe" | Sort-Object FullName -Descending | Select-Object -First 1
$signTool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\SignTool.exe" | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeAppx -or -not $signTool) { throw 'Windows SDK MakeAppx.exe or SignTool.exe was not found.' }

$msix = Join-Path $installer 'Au2M8.msix'
& $makeAppx.FullName pack /d $stage /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx failed with exit code $LASTEXITCODE." }

$certificate = New-SelfSignedCertificate -Type Custom -Subject 'CN=Au2M8 Local Build' -FriendlyName 'Au2M8 Local Build Signing' -CertStoreLocation 'Cert:\CurrentUser\My' -KeyExportPolicy Exportable -KeyUsage DigitalSignature -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') -NotAfter (Get-Date).AddYears(3)
$password = ConvertTo-SecureString -String 'Au2M8BuildOnly' -Force -AsPlainText
$pfx = Join-Path $OutputDirectory 'Au2M8-signing.pfx'
Export-PfxCertificate -Cert $certificate -FilePath $pfx -Password $password | Out-Null
Export-Certificate -Cert $certificate -FilePath (Join-Path $installer 'Au2M8.cer') | Out-Null
& $signTool.FullName sign /fd SHA256 /f $pfx /p 'Au2M8BuildOnly' $msix
if ($LASTEXITCODE -ne 0) { throw "SignTool failed with exit code $LASTEXITCODE." }
Import-Certificate -FilePath (Join-Path $installer 'Au2M8.cer') -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
& $signTool.FullName verify /pa $msix
$verifyExitCode = $LASTEXITCODE
Remove-Item -Path "Cert:\LocalMachine\TrustedPeople\$($certificate.Thumbprint)" -ErrorAction SilentlyContinue
if ($verifyExitCode -ne 0) { throw "MSIX signature verification failed with exit code $verifyExitCode." }
Remove-Item $pfx -Force

$install = @'
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$certificatePath = Join-Path $here 'Au2M8.cer'
$package = Join-Path $here 'Au2M8.msix'
$bundleRoot = Split-Path -Parent $here
$portable = $bundleRoot
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
Write-Host "This will trust the Au2M8 development signing certificate in Local Machine\Trusted People."
Write-Host "Subject: $($certificate.Subject)"
Write-Host "Thumbprint: $($certificate.Thumbprint)"
$confirmation = Read-Host 'Only continue if this certificate came with the Au2M8 bundle you intended. Type TRUST to proceed'
if ($confirmation -cne 'TRUST') { throw 'Certificate trust was not approved; no package was installed.' }

$trustScript = Join-Path $here 'Trust-Au2M8-Certificate.ps1'
$trustArguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $trustScript + '" -CertificatePath "' + $certificatePath + '"'
$trustProcess = Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $trustArguments -Wait -PassThru
if ($trustProcess.ExitCode -ne 0) { throw 'Windows did not trust the Au2M8 signing certificate; the app was not installed.' }

$localRoot = Join-Path $env:LOCALAPPDATA 'Au2M8'
New-Item -ItemType Directory -Force -Path (Join-Path $localRoot 'Runtime'), (Join-Path $localRoot 'Models') | Out-Null
Copy-Item (Join-Path $portable 'Runtime\*') (Join-Path $localRoot 'Runtime') -Recurse -Force
Copy-Item (Join-Path $portable 'Models\*') (Join-Path $localRoot 'Models') -Recurse -Force
Add-AppxPackage -Path $package
Write-Host 'Au2M8 is installed for your Windows account. Launch it from the Start menu.'
'@
Set-Content -Path (Join-Path $installer 'Install-Au2M8.ps1') -Value $install -Encoding UTF8

$trustCertificate = @'
param([Parameter(Mandatory = $true)][string]$CertificatePath)
$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrator rights are required to trust the package certificate.'
}
Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
'@
Set-Content -Path (Join-Path $installer 'Trust-Au2M8-Certificate.ps1') -Value $trustCertificate -Encoding UTF8

$uninstall = @'
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$certificatePath = Join-Path $here 'Au2M8.cer'
Get-AppxPackage -Name 'LegitByDefault.Au2M8' | Remove-AppxPackage
$localRoot = Join-Path $env:LOCALAPPDATA 'Au2M8'
Remove-Item -Path (Join-Path $localRoot 'Runtime') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path (Join-Path $localRoot 'Models') -Recurse -Force -ErrorAction SilentlyContinue
$confirmation = Read-Host 'Remove the Au2M8 development signing certificate from this PC? Type REMOVE to proceed'
if ($confirmation -ceq 'REMOVE') {
    $removeScript = Join-Path $here 'Remove-Au2M8-Certificate.ps1'
    $removeArguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $removeScript + '" -CertificatePath "' + $certificatePath + '"'
    $removeProcess = Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $removeArguments -Wait -PassThru
    if ($removeProcess.ExitCode -ne 0) { Write-Warning 'The app was removed, but Windows did not remove the development certificate.' }
}
Write-Host 'Au2M8 has been uninstalled. Your Documents\Au2M8 recordings and saved chat memory were not deleted.'
'@
Set-Content -Path (Join-Path $installer 'Uninstall-Au2M8.ps1') -Value $uninstall -Encoding UTF8

$removeCertificate = @'
param([Parameter(Mandatory = $true)][string]$CertificatePath)
$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrator rights are required to remove the package certificate.'
}
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($CertificatePath)
Remove-Item -Path "Cert:\LocalMachine\TrustedPeople\$($certificate.Thumbprint)" -ErrorAction SilentlyContinue
'@
Set-Content -Path (Join-Path $installer 'Remove-Au2M8-Certificate.ps1') -Value $removeCertificate -Encoding UTF8

$readme = @'
Au2M8 Windows build

PORTABLE:
1. Extract the entire Au2M8-Windows-Bundle.zip.
2. Run Au2M8.exe directly from the extracted folder.
3. The Runtime and Models folders beside Au2M8.exe contain the offline CPU AI runtime and model. Windows OCR may be unavailable here because this build has no package identity.

INSTALLER (recommended for Windows OCR):
1. Extract the entire ZIP. Keep the Installer folder beside Au2M8.exe, Runtime, and Models.
2. Run Installer\Install-Au2M8.ps1 from PowerShell.
3. Review the certificate subject and thumbprint. Type TRUST only if this is the Au2M8 bundle you intended to install. Windows then asks for administrator approval to trust the package certificate.
4. The script copies the bundled local AI runtime/model into your per-user LocalAppData folder and installs the MSIX for your Windows account.
5. Launch Au2M8 from the Start menu.

LOCAL AI:
The bundle includes Qwen3-0.6B Q4_0 and the llama.cpp CPU runtime. Both run locally; the app does not download a model or expose a web service to your network. While Au2M8 is open, it starts a private HTTP inference process bound only to 127.0.0.1; prompts and responses stay on this PC. This is a compact model for basic assistance and is less capable than larger models. See Licenses for license notices.

OCR:
The MSIX build uses Windows' built-in offline OCR. An appropriate Windows OCR language pack must already be installed. Au2M8 does not download language packs or send screen contents anywhere.

SIGNING:
This development build is self-signed, not a commercial publisher-signed release. The installer shows the certificate thumbprint and requires you to type TRUST before it changes the Local Machine\Trusted People certificate store. Review the included certificate and scripts before proceeding.

UNINSTALL:
Run Installer\Uninstall-Au2M8.ps1. It removes the app and local AI runtime/model, but preserves Documents\Au2M8 recordings and LocalAppData\Au2M8 chat memory. It offers to remove the development signing certificate separately.
'@
Set-Content -Path (Join-Path $bundleRoot 'README.txt') -Value $readme -Encoding UTF8
Write-Host "Created release bundle folder: $bundleRoot"


# Build a separate lightweight update artifact. It contains only the signed MSIX
# and its installer helpers; it deliberately excludes the large AI model/runtime.
$updateRoot = Join-Path $OutputDirectory 'Au2M8-Update'
$updateInstaller = Join-Path $updateRoot 'Installer'
Remove-Item $updateRoot -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $updateInstaller | Out-Null
Copy-Item $msix (Join-Path $updateInstaller 'Au2M8.msix') -Force
Copy-Item (Join-Path $installer 'Au2M8.cer') (Join-Path $updateInstaller 'Au2M8.cer') -Force
Copy-Item (Join-Path $installer 'Uninstall-Au2M8.ps1') $updateInstaller -Force
Copy-Item (Join-Path $installer 'Remove-Au2M8-Certificate.ps1') $updateInstaller -Force

$trustContent = @'
param([Parameter(Mandatory = $true)][string]$CertificatePath)
$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrator rights are required to trust the package certificate.'
}
Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
'@
Set-Content -Path (Join-Path $updateInstaller 'Trust-Au2M8-Certificate.ps1') -Value $trustContent -Encoding UTF8

$updateInstall = @'
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$certificatePath = Join-Path $here 'Au2M8.cer'
$package = Join-Path $here 'Au2M8.msix'
$trustScript = Join-Path $here 'Trust-Au2M8-Certificate.ps1'
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
$running = Get-Process -Name 'Au2M8' -ErrorAction SilentlyContinue
if ($running) {
    throw 'Close Au2M8 completely before installing this update, then run this script again.'
}
Write-Host 'Au2M8 lightweight update'
Write-Host "Signing certificate: $($certificate.Subject)"
Write-Host "Thumbprint: $($certificate.Thumbprint)"
Write-Host 'This update replaces the application package only. It does not remove or replace your local AI model, runtime, recordings, or settings.'
$confirmation = Read-Host 'Type UPDATE to trust this build certificate and install the update'
if ($confirmation -cne 'UPDATE') { throw 'Update cancelled; no changes were made.' }
$trustArguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $trustScript + '" -CertificatePath "' + $certificatePath + '"'
$trustProcess = Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $trustArguments -Wait -PassThru
if ($trustProcess.ExitCode -ne 0) { throw 'Windows did not trust the Au2M8 update certificate; the app was not updated.' }
Add-AppxPackage -Path $package -ForceUpdateFromAnyVersion
$localRoot = Join-Path $env:LOCALAPPDATA 'Au2M8'
$model = Join-Path $localRoot 'Models\Qwen3-0.6B-Q4_0.gguf'
$server = Join-Path $localRoot 'Runtime\llama-server.exe'
if (-not (Test-Path $model) -or -not (Test-Path $server)) {
    Write-Warning 'The app package was updated, but the local AI model/runtime was not found. A full offline bundle install may be needed to restore local AI.'
}
Write-Host 'Au2M8 update installed. Your local data and AI assets were left in place. Launch Au2M8 from Start.'
'@
Set-Content -Path (Join-Path $updateInstaller 'Install-Au2M8-Update.ps1') -Value $updateInstall -Encoding UTF8
$updateReadme = @'
Au2M8 lightweight update

RECOMMENDED — ONE-CLICK UPDATER:
1. Close Au2M8 completely.
2. Double-click Au2M8-Updater.exe and approve the standard Windows administrator prompt.
3. In the updater window, review the included development signing certificate and choose Yes only if you trust the source of this updater.
4. The updater installs the package and verifies the installed version before reporting success.
5. Launch Au2M8 from the Start menu.

The updater is a single self-contained EXE. The signed MSIX and certificate are embedded inside it; they are not included a second time as separate files in the update download.

This package updates the installed app only. It does not include or replace the Qwen3 model or llama.cpp runtime, and it does not delete recordings, chat memory, settings, or permission profiles. Use the full Windows bundle for a first install or if the local AI assets are missing.
'@
Set-Content -Path (Join-Path $updateRoot 'README.txt') -Value $updateReadme -Encoding UTF8
Write-Host "Created lightweight update folder: $updateRoot"
