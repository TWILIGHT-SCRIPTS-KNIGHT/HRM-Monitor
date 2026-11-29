# Signs a file with Authenticode.
# Real certificate: set HRM_SIGN_THUMBPRINT to a code-signing cert thumbprint in
# CurrentUser\My, or pass -Thumbprint. If none is found, a self-signed code-signing
# certificate is created once and reused, so builds are always signed.
param(
    [Parameter(Mandatory = $true)][string]$File,
    [string]$Thumbprint
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $File)) {
    throw "missing file: $File"
}

$cert = $null
if ($Thumbprint) { $cert = Get-Item "Cert:\CurrentUser\My\$Thumbprint" -ErrorAction SilentlyContinue }
if (-not $cert -and $env:HRM_SIGN_THUMBPRINT) {
    $cert = Get-Item "Cert:\CurrentUser\My\$env:HRM_SIGN_THUMBPRINT" -ErrorAction SilentlyContinue
}
if (-not $cert) {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue | Select-Object -First 1
}
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert `
        -Subject "CN=CRIMSON, O=HRM Monitor, C=US" `
        -KeyUsage DigitalSignature -KeyExportPolicy Exportable `
        -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(3)
    Write-Host "created self-signed code-signing certificate $($cert.Thumbprint)"
}

$name = [System.IO.Path]::GetFileName($File)
try {
    $sig = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -TimestampServer "http://timestamp.digicert.com"
} catch {
    Write-Host "timestamp server unavailable, signing without a timestamp"
    $sig = Set-AuthenticodeSignature -FilePath $File -Certificate $cert
}

Write-Host ("signed {0} with {1} -> {2}" -f $name, $cert.Subject, $sig.Status)
if ($sig.Status -eq "HashMismatch" -or $sig.Status -eq "NotSigned") {
    throw "signing failed for $name ($($sig.Status)): $($sig.StatusMessage)"
}
