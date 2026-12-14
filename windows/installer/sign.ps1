# Signs Windows files with the church's code-signing certificate, when one is set up; otherwise says so and leaves
# them unsigned (they still run, but Windows SmartScreen warns about an unknown publisher).
#
# Two ways, picked by which environment variables are set:
#  - A certificate in Windows' certificate store or on a USB token (the way most certificates come now):
#      WINDOWS_SIGN_THUMBPRINT  the certificate's thumbprint (certmgr.msc, the certificate, Details, Thumbprint)
#  - A .pfx file (older certificates that can be exported):
#      WINDOWS_SIGN_PFX          path to the .pfx, or WINDOWS_SIGN_PFX_BASE64 with its contents in base64
#      WINDOWS_SIGN_PFX_PASSWORD its password
# Microsoft's Artifact Signing (formerly Trusted Signing) runs in the release workflow instead
# (.github/workflows/release.yml), since it signs through Azure rather than with a file here.
# Every signature is timestamped, so it stays valid after the certificate expires.
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Files)
$ErrorActionPreference = "Stop"
if (-not $Files -or $Files.Count -eq 0) { return }
$timestamp = if ($env:WINDOWS_SIGN_TIMESTAMP) { $env:WINDOWS_SIGN_TIMESTAMP } else { "http://timestamp.digicert.com" }

$how = @()
if ($env:WINDOWS_SIGN_THUMBPRINT) {
  $how = @("/sha1", $env:WINDOWS_SIGN_THUMBPRINT)
} elseif ($env:WINDOWS_SIGN_PFX -or $env:WINDOWS_SIGN_PFX_BASE64) {
  $pfx = $env:WINDOWS_SIGN_PFX
  if (-not $pfx) {
    $pfx = Join-Path ([IO.Path]::GetTempPath()) "jns-sign-$PID.pfx"
    [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:WINDOWS_SIGN_PFX_BASE64))
  }
  $how = @("/f", $pfx)
  if ($env:WINDOWS_SIGN_PFX_PASSWORD) { $how += @("/p", $env:WINDOWS_SIGN_PFX_PASSWORD) }
} else {
  Write-Host "Not signed (no certificate set up): $($Files -join ', ')"
  return
}

# signtool comes with the Windows SDK; use the newest one installed.
$signtool = (Get-Command signtool.exe -ErrorAction SilentlyContinue).Source
if (-not $signtool) {
  $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $signtool) { throw "signtool.exe not found: install the Windows SDK (https://developer.microsoft.com/windows/downloads/windows-sdk/)." }

try {
  & $signtool sign @how /fd SHA256 /tr $timestamp /td SHA256 /d "Jesus Nations Screens" @Files
  if ($LASTEXITCODE -ne 0) { throw "Signing failed" }
  & $signtool verify /pa @Files
  if ($LASTEXITCODE -ne 0) { throw "The signature did not verify" }
} finally {
  if ($env:WINDOWS_SIGN_PFX_BASE64 -and $pfx -and (Test-Path $pfx)) { Remove-Item $pfx -Force }
}
