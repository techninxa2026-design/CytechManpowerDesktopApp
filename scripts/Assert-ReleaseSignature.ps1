[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{40}$')][string]$Thumbprint
)
$ErrorActionPreference = 'Stop'
$resolved = (Resolve-Path -LiteralPath $Path).Path
$sig = Get-AuthenticodeSignature -FilePath $resolved
if ($sig.Status -ne 'Valid' -or !$sig.SignerCertificate) {
    throw "Authenticode signature is not valid: $resolved ($($sig.Status))"
}
if ($sig.SignerCertificate.Thumbprint -ne $Thumbprint) {
    throw "Unexpected publisher certificate: $resolved"
}
if ($sig.SignerCertificate.Subject -eq $sig.SignerCertificate.Issuer) {
    throw "Self-signed certificate is not permitted: $resolved"
}
if (!$sig.TimeStamperCertificate) { throw "Timestamp missing: $resolved" }
$tool = Get-Command signtool.exe -ErrorAction SilentlyContinue
if ($tool) { $signTool = $tool.Source }
else {
    $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/bin'
    $signTool = Get-ChildItem -Path $sdk -Filter signtool.exe -Recurse -File |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$signTool) { throw 'Windows SDK SignTool is required.' }
& $signTool verify /pa /all /tw $resolved
if ($LASTEXITCODE -ne 0) { throw "SignTool trust/timestamp verification failed: $resolved" }
Write-Host "Verified publisher: $($sig.SignerCertificate.Subject); file: $resolved"
