<#
.SYNOPSIS
    Builds the Release DLL and the Thunderstore package (dist\PierreMarais-PeglinModHub-<version>.zip).

.DESCRIPTION
    1. Checks the versions in src\Plugin.cs and PeglinModHub.csproj match thunderstore\manifest.json, and that
       CHANGELOG.md has a section for that version.
    2. Runs the unit tests.
    3. Builds Release (this also copies the DLL into the game's BepInEx\plugins folder, unless -NoDeploy is given).
    4. Zips manifest.json, icon.png, README.md and CHANGELOG.md at the top level of the zip, with the plugin in a
       plugins folder and the startup patcher in a patchers folder, which is how mod managers know where each goes.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File pack.ps1
    powershell -ExecutionPolicy Bypass -File pack.ps1 -GamePath "D:\Games\Peglin"
#>
param(
    # Peglin install folder, if it isn't the default Steam location.
    [string]$GamePath,

    # Leaves the game folder alone, for when Peglin is running.
    [switch]$NoDeploy
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$team = 'PierreMarais'

$manifest = Get-Content (Join-Path $root 'thunderstore\manifest.json') -Raw | ConvertFrom-Json
$version = $manifest.version_number

# 1. Versions must agree, or Thunderstore and the in-game log would disagree about what's installed.
$pluginVersion = (Select-String -Path (Join-Path $root 'src\Plugin.cs') -Pattern 'const string Version = "([^"]+)"').Matches[0].Groups[1].Value
if ($pluginVersion -ne $version) {
    throw "Version mismatch: src\Plugin.cs says $pluginVersion but thunderstore\manifest.json says $version."
}
$projectVersion = ([xml](Get-Content (Join-Path $root 'PeglinModHub.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($projectVersion -ne $version) {
    throw "Version mismatch: PeglinModHub.csproj says $projectVersion but thunderstore\manifest.json says $version."
}
if (-not (Select-String -Path (Join-Path $root 'CHANGELOG.md') -Pattern "^## $([regex]::Escape($version))\s*$" -Quiet)) {
    throw "CHANGELOG.md has no '## $version' section."
}
$patcherVersion = ([xml](Get-Content (Join-Path $root 'patcher\PeglinModHub.Patcher.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($patcherVersion -ne $version) {
    throw "Version mismatch: PeglinModHub.Patcher.csproj says $patcherVersion but thunderstore\manifest.json says $version."
}
if (-not (Test-Path (Join-Path $root 'icon.png'))) { throw 'icon.png is missing (256x256 PNG).' }
Write-Host "Packing $($manifest.name) $version" -ForegroundColor Cyan

# 2. Tests.
dotnet test (Join-Path $root 'tests\PeglinModHub.Tests.csproj') -nologo --verbosity quiet
if ($LASTEXITCODE -ne 0) { throw 'Tests failed; not packing.' }

# 3. Release build.
$buildArgs = @((Join-Path $root 'PeglinModHub.csproj'), '-c', 'Release', '-nologo', '--verbosity', 'quiet')
if ($GamePath) { $buildArgs += "-p:GamePath=$GamePath" }
if ($NoDeploy) { $buildArgs += '-p:Deploy=false' }
dotnet build @buildArgs
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
$dll = Join-Path $root 'bin\Release\net472\PeglinModHub.dll'
$patcher = Join-Path $root 'patcher\bin\Release\net472\PeglinModHub.Patcher.dll'


# 4. Stage and zip. manifest.json and the texts must sit at the top level of the zip.
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'package'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item (Join-Path $root 'thunderstore\manifest.json'), (Join-Path $root 'icon.png'), (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md') -Destination $stage
New-Item -ItemType Directory -Path (Join-Path $stage 'plugins'), (Join-Path $stage 'patchers') | Out-Null
Copy-Item $dll -Destination (Join-Path $stage 'plugins')
Copy-Item $patcher -Destination (Join-Path $stage 'patchers')

$zip = Join-Path $dist "$team-$($manifest.name)-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
# Not Compress-Archive: on Windows PowerShell it writes folder paths with backslashes, which mod managers on other
# systems don't treat as folders.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem $stage -Recurse -File | ForEach-Object {
        $entry = $_.FullName.Substring($stage.Length + 1).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $entry)
    }
}
finally {
    $archive.Dispose()
}
Write-Host "Package ready: $zip" -ForegroundColor Green
