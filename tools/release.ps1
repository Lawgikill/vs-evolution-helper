<#
.SYNOPSIS
  Builds the mod and the app and publishes them as a GitHub release that the app auto-updates from.

.DESCRIPTION
  1. Builds src/Mod (EvolutionHelper.dll) and src/App (VSEvolutionHelper.exe) in Release.
  2. Writes dist/v<version>/ with the assets and manifest.json (URLs + SHA-256 hashes), plus
     manifest.local.json that points at the local files, for testing before publishing:
        VSEvolutionHelper.exe --cli install --manifest dist\v<version>\manifest.local.json
  3. Unless -DryRun, creates the GitHub release v<version> with those assets.

  The version comes from Directory.Build.props: bump it first. MelonLoader is pinned in tools/melonloader.json;
  its zip is uploaded once (with the release named in ReleaseTag) and later releases point at that copy.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\release.ps1 -DryRun
  powershell -ExecutionPolicy Bypass -File tools\release.ps1 -Notes "Grimoire search; fixes card hints"
#>
param(
    [string]$Notes = "",
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$pg = $props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1
$version = $pg.Version; $owner = $pg.RepoOwner; $repo = $pg.RepoName
$tag = "v$version"
$base = "https://github.com/$owner/$repo/releases/download"
Write-Host "Release $tag for $owner/$repo" -ForegroundColor Cyan

# --- build -------------------------------------------------------------------------------------------
dotnet build (Join-Path $root 'src\Mod\EvolutionHelper.Mod.csproj') -c Release -nologo -v q
if ($LASTEXITCODE) { throw 'Mod build failed' }
dotnet build (Join-Path $root 'src\App\VSEvolutionHelper.App.csproj') -c Release -nologo -v q
if ($LASTEXITCODE) { throw 'App build failed' }

$out = Join-Path $root "dist\$tag"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out 'VSEvolutionHelper.exe'
$dll = Join-Path $out 'EvolutionHelper.dll'
Copy-Item (Join-Path $root 'src\App\bin\Release\net48\VSEvolutionHelper.exe') $exe
Copy-Item (Join-Path $root 'src\Mod\bin\Release\net6.0\EvolutionHelper.dll') $dll

# --- MelonLoader (pinned) ----------------------------------------------------------------------------
$ml = Get-Content (Join-Path $PSScriptRoot 'melonloader.json') -Raw | ConvertFrom-Json
$mlUrl = "$base/$($ml.ReleaseTag)/$($ml.Asset)"
$mlZip = Join-Path $PSScriptRoot "cache\$($ml.Asset)"
if (-not (Test-Path $mlZip)) {
    if ($ml.ReleaseTag -eq $tag) { throw "Missing $mlZip. Build it from the MelonLoader CI artifact named in tools/melonloader.json (winhttp.dll + MelonLoader\ at the zip root)." }
    New-Item -ItemType Directory -Force (Split-Path $mlZip) | Out-Null
    Write-Host "Fetching $mlUrl"
    Invoke-WebRequest $mlUrl -OutFile $mlZip -UseBasicParsing
}
$uploadMl = $ml.ReleaseTag -eq $tag
if ($uploadMl) { Copy-Item $mlZip (Join-Path $out $ml.Asset) }

# --- .NET runtime for PCs without .NET 6 (Microsoft's own download; pinned + verified) ----------------
$rt = Get-Content (Join-Path $PSScriptRoot 'dotnet-runtime.json') -Raw | ConvertFrom-Json
$rtZip = Join-Path $PSScriptRoot "cache\dotnet-runtime-$($rt.Version)-win-x64.zip"
if (-not (Test-Path $rtZip)) {
    New-Item -ItemType Directory -Force (Split-Path $rtZip) | Out-Null
    Write-Host "Fetching $($rt.Url)"
    Invoke-WebRequest $rt.Url -OutFile $rtZip -UseBasicParsing
}
if ((Get-FileHash $rtZip -Algorithm SHA512).Hash.ToLowerInvariant() -ne $rt.Sha512) {
    Remove-Item $rtZip
    throw ".NET runtime download doesn't match Microsoft's published SHA-512"
}

# --- manifest ----------------------------------------------------------------------------------------
function Sha($path) { (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Size($path) { (Get-Item $path).Length }

$tested = @(Get-Content (Join-Path $PSScriptRoot 'tested-builds.txt') | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^\d+$' })

function Manifest($exeUrl, $dllUrl, $mlUrlForManifest, $rtUrl) {
    [ordered]@{
        Version           = $version
        App               = [ordered]@{ Version = $version; Url = $exeUrl; Sha256 = (Sha $exe); Size = (Size $exe) }
        Mod               = [ordered]@{ Version = $version; Url = $dllUrl; Sha256 = (Sha $dll); Size = (Size $dll) }
        MelonLoader       = [ordered]@{ Version = $ml.Version; FileVersion = $ml.FileVersion; Url = $mlUrlForManifest; Sha256 = (Sha $mlZip); Size = (Size $mlZip) }
        DotnetRuntime     = [ordered]@{ Version = $rt.Version; Url = $rtUrl; Sha256 = (Sha $rtZip); Size = (Size $rtZip) }
        TestedSteamBuilds = $tested
        Notes             = $Notes
    }
}
function WriteJson($obj, $path) {
    $json = $obj | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText($path, $json, (New-Object Text.UTF8Encoding $false))
}

WriteJson (Manifest "$base/$tag/VSEvolutionHelper.exe" "$base/$tag/EvolutionHelper.dll" $mlUrl $rt.Url) (Join-Path $out 'manifest.json')
$localExe = ([Uri]$exe).AbsoluteUri
$localDll = ([Uri]$dll).AbsoluteUri
$localMl = ([Uri](Resolve-Path $mlZip).Path).AbsoluteUri
$localRt = ([Uri](Resolve-Path $rtZip).Path).AbsoluteUri
WriteJson (Manifest $localExe $localDll $localMl $localRt) (Join-Path $out 'manifest.local.json')
Write-Host "Wrote $out" -ForegroundColor Green
Get-ChildItem $out | Format-Table Name, Length -AutoSize | Out-String | Write-Host

if ($DryRun) { Write-Host 'Dry run: nothing published.'; return }

# --- publish -----------------------------------------------------------------------------------------
$assets = @($exe, $dll, (Join-Path $out 'manifest.json'))
if ($uploadMl) { $assets += (Join-Path $out $ml.Asset) }
if (-not $Notes) { $Notes = "VS Evolution Helper $tag" }
# Push first and tag the exact commit that was built (gh otherwise tags whatever the remote branch points at).
git push origin HEAD
if ($LASTEXITCODE) { throw 'git push failed' }
$commit = (git rev-parse HEAD).Trim()
gh release create $tag @assets --repo "$owner/$repo" --target $commit --title "VS Evolution Helper $tag" --notes $Notes
if ($LASTEXITCODE) { throw 'gh release create failed' }
Write-Host "Published https://github.com/$owner/$repo/releases/tag/$tag" -ForegroundColor Green
