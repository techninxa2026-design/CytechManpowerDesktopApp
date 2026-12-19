# Trusted Windows signing and release

An unsigned installer is a **preview**, not a signed production distribution. Use an organization-validated (OV) or EV Authenticode certificate issued to the verified legal entity. In Bangladesh, consult a CA offering certificate enrollment in the organization's jurisdiction (for example DigiCert, Sectigo, SSL.com). Ask specifically for Windows SHA-256 signing with a hardware-backed key and Windows SignTool integration. Microsoft Artifact Signing public-trust onboarding is geographically limited; do not assume availability. The CA must validate the organization and issue the certificate before this process can sign anything.

## One-time configuration

1. Obtain the CA-issued certificate and set up its token/KSP/cloud client on a trusted Windows signing workstation. Ensure the certificate is accessible with its private key in Current User > Personal. Install .NET 10 SDK, Windows SDK SignTool and Inno Setup 6. Never export or commit private keys, token PINs or cloud signing credentials.
2. On GitHub, create the `production` environment restricted to the `main` branch, configure required reviewer approval if supported, and add a **variable** named `CYTECH_SIGNER_THUMBPRINT` with the approved certificate's 40-character thumbprint (not a password). Review and update the value when the CA renews the certificate.
3. Perform authorized staging role acceptance using [acceptance.md](acceptance.md). Do not mutate actual business records for acceptance testing. Only confirm role acceptance when completed.

## Create signed release candidate

On the trusted signing workstation, use a fresh checkout of main:

```powershell
git clone https://github.com/techninxa2026-design/CytechManpowerDesktopApp.git
cd CytechManpowerDesktopApp
Get-ChildItem Cert:/CurrentUser/My -CodeSigningCert | Select Subject,Thumbprint,NotAfter
./scripts/New-SignedInstaller.ps1 -Thumbprint YOUR_40_CHARACTER_THUMBPRINT -TimestampUrl YOUR_CA_RFC3161_TIMESTAMP_URL
```

The signing script selects exactly that certificate, signs all Cytech binaries, configures Inno Setup to sign setup and uninstall components at compile time, verifies Authenticode and timestamps, and creates a SHA-256 manifest. It refuses self-signed, expired, or non-code-signing certificates. The independent production workflow checks public trust on a clean GitHub-hosted Windows runner; local trust alone is not enough.

## Stage and verify

Log into GitHub CLI as a repository release maintainer, then stage the signed artifacts without publishing:

```powershell
$sha = (git rev-parse HEAD).Trim()
$tag = 'production-' + $sha.Substring(0,12)
gh release create $tag --draft --target $sha --title 'Cytech Manpower signed candidate' artifacts/production/CytechManpower-Setup-win-x64.exe artifacts/production/CytechManpower-Setup-win-x64.exe.sha256 artifacts/production/source.json
```

From GitHub Actions, run **Verify and publish signed Windows production release** on the exact main commit, and confirm staging acceptance only if performed. The draft remains unpublished unless all checks succeed: expected publisher/thumbprint, trusted timestamps, source and SHA-256, installation, signed installed binaries and signed uninstaller, fixture and live read-only smoke tests, uninstallation, and final asset recheck. The release operator must not alter the draft while validation is running.

No private signing key or credentials are needed in GitHub Actions. Do not attach a persistent self-hosted runner with signing keys to this public repository. For future hands-off cloud signing, use a provider's supported protected CI integration after selecting the CA and validating identity. A valid signature identifies the publisher and verifies integrity; new publishers/files can still receive SmartScreen reputation prompts.

References: https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options ; https://learn.microsoft.com/windows/win32/seccrypto/signtool ; https://jrsoftware.org/ishelp/topic_setup_signtool.htm .
