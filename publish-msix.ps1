# Builds the Microsoft Store package: a self-contained win-x64 Release build of RibbonWin in an unsigned .msix,
# written to .\dist-msix. Upload that file in Partner Center (the Store signs it).
#
#   .\publish-msix.ps1             the unsigned .msix for the Store
#   .\publish-msix.ps1 -TestSign   also a copy signed with a self-signed test certificate, for installing on a test PC.
#                                 The first run prints the new .pfx password once; later runs ask for it (or take
#                                 -CertPassword (Read-Host -AsSecureString)).
#
# Needs only the .NET 10 SDK: makeappx, makepri and signtool come from NuGet (Microsoft.Windows.SDK.BuildTools).
# Name, publisher and version: packaging\RibbonWin.Package\AppIdentity.props.
# This script never installs the package or the certificate.
param(
    [switch]$TestSign,
    # Where -TestSign keeps its certificate (outside the repository; reused on later runs).
    [string]$CertDir = (Join-Path $env:LOCALAPPDATA 'RibbonWin-TestCert'),
    # The .pfx password. A new certificate gets a generated one, printed once; an existing one asks for it.
    [SecureString]$CertPassword
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }
if (-not (Test-Path -LiteralPath $dotnet)) { throw "dotnet not found on PATH or at $dotnet. Install the .NET 10 SDK." }

$out = Join-Path $PSScriptRoot 'dist-msix'
if (Test-Path -LiteralPath $out) {
    Get-ChildItem -LiteralPath $out -Recurse -Filter '*.msix' | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
}

& $dotnet publish src/RibbonWin -c Release -p:RibbonWinMsix=true "-p:AppxPackageDir=$out/"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$msix = Get-ChildItem -LiteralPath $out -Recurse -Filter '*.msix' | Where-Object { $_.Name -notlike '*_TestSigned.msix' } | Select-Object -First 1
if (-not $msix) { throw "The build finished but no .msix is in $out." }
Write-Host ("Store package (unsigned): {0}  ({1:N1} MB)" -f $msix.FullName, ($msix.Length / 1MB))

if (-not $TestSign) { return }

# ---- -TestSign: a signed copy for a test PC ----
[xml]$identity = Get-Content -LiteralPath 'packaging\RibbonWin.Package\AppIdentity.props'
$publisher = $identity.Project.PropertyGroup.AppIdentityPublisher
[xml]$packaging = Get-Content -LiteralPath 'packaging\RibbonWin.Package\RibbonWin.Package.props'
$toolsVersion = ($packaging.Project.ItemGroup.PackageReference | Where-Object { $_.Include -eq 'Microsoft.Windows.SDK.BuildTools' }).Version
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$signtool = Get-ChildItem -Path (Join-Path $nuget "microsoft.windows.sdk.buildtools\$toolsVersion\bin\*\x64\signtool.exe") |
    Select-Object -First 1
if (-not $signtool) { throw "signtool.exe not found in the Microsoft.Windows.SDK.BuildTools $toolsVersion package." }

# The certificate's subject must equal the manifest's Publisher. Made in memory and written to $CertDir only, as a
# password-protected .pfx (the password is never stored) and a .cer: nothing is added to a certificate store.
New-Item -ItemType Directory -Force -Path $CertDir | Out-Null
$pfx = Join-Path $CertDir 'RibbonWin-TestSign.pfx'
$cer = Join-Path $CertDir 'RibbonWin-TestSign.cer'
$X509 = 'System.Security.Cryptography.X509Certificates'
$ephemeral = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet

$reuse = $false
if (Test-Path -LiteralPath $pfx) {
    if (-not $CertPassword) { $CertPassword = Read-Host -AsSecureString "Password of $pfx (from when it was made)" }
    $existing = $null
    try {
        $existing = New-Object "$X509.X509Certificate2" ($pfx, $CertPassword, $ephemeral)
        $reuse = $existing.Subject -eq $publisher -and $existing.NotAfter -gt (Get-Date).AddDays(1)
        if (-not $reuse) { Write-Host "The test certificate in $CertDir is for another publisher or expired; making a new one." }
    } catch {
        throw "Couldn't open $pfx (wrong password?). Pass the right -CertPassword, or delete $CertDir to make a new certificate."
    } finally {
        if ($existing) { $existing.Dispose() }
    }
}

if (-not $reuse) {
    if (-not $CertPassword) {
        # A new password: 24 random characters, shown once.
        $bytes = New-Object byte[] 18
        $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
        $rng.GetBytes($bytes)
        $rng.Dispose()
        $plain = [Convert]::ToBase64String($bytes)
        $CertPassword = ConvertTo-SecureString $plain -AsPlainText -Force
        Write-Host "The new .pfx password is: $plain"
        Write-Host "It is not stored anywhere. Keep it to sign again with this certificate (-CertPassword), or delete $CertDir later."
        $plain = $null
    }
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    $cert = $null
    try {
        $request = New-Object "$X509.CertificateRequest" (
            $publisher, $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256,
            [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $request.CertificateExtensions.Add((New-Object "$X509.X509BasicConstraintsExtension" ($false, $false, 0, $true)))
        $request.CertificateExtensions.Add((New-Object "$X509.X509KeyUsageExtension" (
            [System.Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature, $true)))
        $eku = New-Object System.Security.Cryptography.OidCollection
        $eku.Add((New-Object System.Security.Cryptography.Oid '1.3.6.1.5.5.7.3.3')) | Out-Null  # code signing
        $request.CertificateExtensions.Add((New-Object "$X509.X509EnhancedKeyUsageExtension" ($eku, $false)))
        $cert = $request.CreateSelfSigned((Get-Date).AddDays(-1), (Get-Date).AddYears(1))
        [System.IO.File]::WriteAllBytes($pfx, $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $CertPassword))
        [System.IO.File]::WriteAllBytes($cer, $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
    } finally {
        if ($cert) { $cert.Dispose() }
        $rsa.Dispose()
    }
    Write-Host "Made a test certificate for $publisher in $CertDir (import the new .cer on the test PC)."
}

$signed = Join-Path $msix.DirectoryName ($msix.BaseName + '_TestSigned.msix')
Copy-Item -LiteralPath $msix.FullName -Destination $signed -Force
$plain = [System.Net.NetworkCredential]::new('', $CertPassword).Password
try {
    & $signtool.FullName sign /fd SHA256 /f $pfx /p $plain $signed
} finally {
    $plain = $null
}
if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE" }
Write-Host "Test-signed copy: $signed"
Write-Host "To install it on a test PC: import $cer into Local Machine > Trusted People (as administrator), then open the .msix."
