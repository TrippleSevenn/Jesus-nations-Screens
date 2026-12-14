# Publishes the Windows app and its Claude connector for x64 and Arm64 PCs, signs them when signing is set up, and
# makes an installer and a zip for each. Run from anywhere on Windows with the .NET 8 SDK and Inno Setup 6.3 or later:
#   pwsh windows/installer/build.ps1
# Output goes to out/ at the top of the repository. Signing: see windows/installer/sign.ps1 (skipped when not set up).
# -Step publish builds and signs the apps only; -Step package makes the installers and zips from them, so a signing
# service can sign the apps in between (the release workflow does this). The default does both.
param([string[]]$Rids = @("win-x64", "win-arm64"), [ValidateSet("all", "publish", "package")][string]$Step = "all")
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\..\.."
$out = Join-Path $root "out"
[xml]$props = Get-Content (Join-Path $root "windows\Directory.Build.props")
$version = $props.Project.PropertyGroup.Version
Write-Host "Jesus Nations Screens $version"

$iscc = (Get-Command iscc.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
  foreach ($p in "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") {
    if (Test-Path $p) { $iscc = $p; break }
  }
}
if (-not $iscc -and $Step -ne "publish") { throw "Inno Setup 6 is not installed (https://jrsoftware.org/isdl.php, or: winget install JRSoftware.InnoSetup)." }

foreach ($rid in $Rids) {
  $dir = Join-Path $out $rid
  if ($Step -ne "package") {
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    # The app and its Claude connector, side by side: the connector opens the app from its own folder.
    foreach ($project in "JesusNations.Screens.Windows", "JesusNations.Screens.Connector") {
      dotnet publish (Join-Path $root "windows\src\$project") -c Release -r $rid --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none -o $dir
      if ($LASTEXITCODE -ne 0) { throw "dotnet publish $project for $rid failed" }
    }
    $exes = @(Get-ChildItem $dir -Filter *.exe | ForEach-Object FullName)
    & "$PSScriptRoot\sign.ps1" @exes
  }
  if ($Step -eq "publish") { continue }

  $arch = $rid.Substring(4)
  & $iscc "/DAppVersion=$version" "/DArch=$arch" "/DSourceDir=$dir" "/DOutputDir=$out" (Join-Path $PSScriptRoot "JesusNationsScreens.iss")
  if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed for $rid" }
  $setup = Join-Path $out "Jesus-Nations-Screens-$version-Windows-$arch-Setup.exe"
  & "$PSScriptRoot\sign.ps1" $setup

  # A zip of the same files, for PCs where installing isn't allowed: unzip anywhere and run JesusNationsScreens.exe.
  $zip = Join-Path $out "Jesus-Nations-Screens-$version-Windows-$arch.zip"
  if (Test-Path $zip) { Remove-Item $zip }
  Compress-Archive -Path "$dir\*" -DestinationPath $zip
  Write-Host "Made $setup and $zip"
}
