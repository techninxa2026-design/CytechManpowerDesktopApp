# Run only on an authorized Windows signing workstation, not on a public-repo runner.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{40}$')][string]$Thumbprint,
    [Parameter(Mandatory)][ValidatePattern('^https?://[^\s"$]+$')][string]$TimestampUrl
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
function Invoke-Checked {
    param([string]$Executable, [string[]]$Arguments)
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Executable failed with exit code $LASTEXITCODE" }
}
$cert = Get-Item -LiteralPath "Cert:/CurrentUser/My/$Thumbprint"
if (!$cert.HasPrivateKey -or $cert.Subject -eq $cert.Issuer -or $cert.NotAfter -lt (Get-Date) -or $cert.NotBefore -gt (Get-Date)) {
    throw 'A current CA-issued certificate with an accessible private signing key is required.'
}
if (!($cert.EnhancedKeyUsageList | Where-Object { $_.ObjectId.Value -eq '1.3.6.1.5.5.7.3.3' })) {
    throw 'The certificate is not enabled for code signing.'
}
$tool = Get-Command signtool.exe -ErrorAction SilentlyContinue
if ($tool) { $signTool = $tool.Source }
else {
    $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/bin'
    $signTool = Get-ChildItem -Path $sdk -Filter signtool.exe -Recurse -File |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$signTool) { throw 'Install the Windows SDK with SignTool.' }
$iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
if (!(Test-Path $iscc)) { throw 'Install Inno Setup 6.' }
$commit = (git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}$') { throw 'A Git checkout is required.' }
if ((git status --porcelain)) { throw 'Refusing to sign a dirty source checkout.' }
if ((git branch --show-current).Trim() -ne 'main') { throw 'Switch to reviewed main before signing.' }
# Separate staging directory; no reuse of stale app or signed-uninstaller caches.
foreach ($path in @('artifacts/CytechManpower','artifacts/signing','artifacts/CytechManpower-Setup-win-x64.exe','artifacts/CytechManpower-Setup-win-x64.exe.sha256','artifacts/production')) {
    if (Test-Path $path) { Remove-Item -LiteralPath $path -Recurse -Force }
}
New-Item -ItemType Directory -Force artifacts/signing,artifacts/production | Out-Null
Invoke-Checked dotnet @('run','--project','tests/Cytech.Manpower.ContractTests/Cytech.Manpower.ContractTests.csproj','-c','Release')
Invoke-Checked dotnet @('publish','src/Cytech.Manpower.Desktop/Cytech.Manpower.Desktop.csproj','-c','Release','-r','win-x64','--self-contained','true','-o','artifacts/CytechManpower')
$bootstrapper = 'artifacts/CytechManpower/MicrosoftEdgeWebview2Setup.exe'
Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $bootstrapper
$ms = Get-AuthenticodeSignature $bootstrapper
if ($ms.Status -ne 'Valid' -or $ms.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw 'Invalid Microsoft bootstrapper signature.' }
Copy-Item README.md artifacts/CytechManpower/README.md
foreach ($name in @('CytechManpower.exe','CytechManpower.dll','Cytech.Manpower.Core.dll')) {
    $path = (Resolve-Path "artifacts/CytechManpower/$name").Path
    Invoke-Checked $signTool @('sign','/sha1',$Thumbprint,'/fd','SHA256','/tr',$TimestampUrl,'/td','SHA256',$path)
    & "$PSScriptRoot/Assert-ReleaseSignature.ps1" -Path $path -Thumbprint $Thumbprint
}
# Inno signs the installer, embedded uninstaller, and temporary Setup copies during compilation.
$signCommand = 'cytech=$q{0}$q sign /sha1 {1} /fd SHA256 /tr {2} /td SHA256 $f' -f $signTool,$Thumbprint,$TimestampUrl
Invoke-Checked $iscc @('-dProductionSigning', "--signtool=$signCommand", 'installer/CytechManpower.iss')
$setup = 'artifacts/CytechManpower-Setup-win-x64.exe'
& "$PSScriptRoot/Assert-ReleaseSignature.ps1" -Path $setup -Thumbprint $Thumbprint
Copy-Item $setup artifacts/production/
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  CytechManpower-Setup-win-x64.exe" | Set-Content artifacts/production/CytechManpower-Setup-win-x64.exe.sha256
@{ commit = $commit; signerThumbprint = $Thumbprint.ToUpperInvariant(); sha256 = $hash } | ConvertTo-Json | Set-Content artifacts/production/source.json
Write-Host "Signed candidate: artifacts/production. Not yet a production release. Stage it in a draft and run the independent Windows verification workflow."
