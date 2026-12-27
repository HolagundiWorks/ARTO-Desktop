#Requires -Version 7.2
# Builds one setup that installs ARTO, ARTO Draft and ARTO Sheets. ARTO Draft and ARTO Sheets are built from their own
# repositories, which by default sit beside this one.
param(
    [string]$MakeNsis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe",
    [string]$Draft,
    [string]$Sheets,
    [string]$Output,
    [string]$Dotnet = "dotnet",
    # The rate catalogue is left out unless asked for: its redistribution is still under review.
    [switch]$IncludeCatalogue
)

$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot -Parent
if (!$Draft) { $Draft = Join-Path (Split-Path $repo -Parent) "ARTO-CAD" }
if (!$Sheets) { $Sheets = Join-Path (Split-Path $repo -Parent) "ARTO-Sheets" }
if (!$Output) { $Output = Join-Path $repo "artifacts/ARTO-Suite-Setup-x64.exe" }
[xml]$settings = Get-Content -LiteralPath (Join-Path $repo "Directory.Build.props") -Raw
$version = $settings.Project.PropertyGroup.Version.'#text'
$fileVersion = ($version -split "-", 2)[0] + ".0"
$setup = [IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Path (Split-Path $setup -Parent) -Force | Out-Null
$scratch = [IO.Directory]::CreateTempSubdirectory("arto-suite-").FullName

try {
    $artoSetup = Join-Path $scratch "ARTO-Setup.exe"
    & (Join-Path $PSScriptRoot "Build-Installer.ps1") -MakeNsis $MakeNsis -WinUIPreview -OmitCatalogue:(!$IncludeCatalogue) `
        -Dotnet $Dotnet -Output $artoSetup | Out-Null

    $apps = @(
        @{ Name = "Draft"; Root = $Draft; Project = "src/Arto.Cad/Arto.Cad.csproj"; Exe = "ArtoDraft"; Define = @() }
        @{ Name = "Sheets"; Root = $Sheets; Project = "src/Arto.Sheets/Arto.Sheets.csproj"; Exe = "ArtoSheets"; Define = @("/DSHEETS=1") }
    )
    $setups = @{}
    foreach ($app in $apps) {
        $project = Join-Path $app.Root $app.Project
        if (!(Test-Path -LiteralPath $project)) { throw "ARTO $($app.Name) was not found at $($app.Root)." }
        $publish = Join-Path $scratch "$($app.Name)-publish"
        & $Dotnet publish $project -c Release -r win-x64 --self-contained true --artifacts-path (Join-Path $scratch "$($app.Name)-build") -o $publish
        if ($LASTEXITCODE -ne 0) { throw "ARTO $($app.Name) publish failed." }
        foreach ($file in "$($app.Exe).exe", "$($app.Exe).pri", "App.xbf") {
            if (!(Test-Path -LiteralPath (Join-Path $publish $file))) { throw "ARTO $($app.Name) publish is missing $file." }
        }
        foreach ($notice in "LICENSE", "NOTICE", "THIRD-PARTY-NOTICES.md") {
            Copy-Item -LiteralPath (Join-Path $app.Root $notice) -Destination $publish
        }
        $fonts = Join-Path $app.Root $(if ($app.Name -eq "Sheets") { "draft/assets/fonts" } else { "assets/fonts" })
        Copy-Item -LiteralPath (Join-Path $fonts "OFL.txt") -Destination (Join-Path $publish "Noto-Sans-OFL.txt")

        $uninstall = Join-Path $scratch "$($app.Name)-uninstall.nsh"
        $commands = @(Get-ChildItem -LiteralPath $publish -File -Recurse | ForEach-Object {
                '  Delete "$INSTDIR\' + [IO.Path]::GetRelativePath($publish, $_.FullName) + '"' })
        $commands += @(Get-ChildItem -LiteralPath $publish -Directory -Recurse | Sort-Object { $_.FullName.Length } -Descending |
                ForEach-Object { '  RMDir "$INSTDIR\' + [IO.Path]::GetRelativePath($publish, $_.FullName) + '"' })
        Set-Content -LiteralPath $uninstall -Value $commands -Encoding utf8

        $setups[$app.Name] = Join-Path $scratch "ARTO-$($app.Name)-Setup.exe"
        [xml]$own = Get-Content -LiteralPath (Join-Path $app.Root "Directory.Build.props") -Raw
        $ownVersion = $own.Project.PropertyGroup.Version.'#text'
        $arguments = @("/V2", "/DPAYLOAD=$publish", "/DSETUP=$($setups[$app.Name])", "/DFILES=$uninstall",
            "/DAPPVERSION=$ownVersion", "/DFILEVERSION=$(($ownVersion -split '-', 2)[0]).0") + $app.Define
        & $MakeNsis @arguments (Join-Path $PSScriptRoot "Suite-App.nsi")
        if ($LASTEXITCODE -ne 0) { throw "ARTO $($app.Name) installer compilation failed." }
    }

    & $MakeNsis /V2 "/DSETUP=$setup" "/DARTOSETUP=$artoSetup" "/DDRAFTSETUP=$($setups.Draft)" "/DSHEETSSETUP=$($setups.Sheets)" `
        "/DAPPVERSION=$version" "/DFILEVERSION=$fileVersion" (Join-Path $PSScriptRoot "Suite.nsi")
    if ($LASTEXITCODE -ne 0) { throw "Suite installer compilation failed." }
    $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$setup.sha256" -Value "$hash  $([IO.Path]::GetFileName($setup))" -Encoding ascii
    Write-Output $setup
} finally {
    try { Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction Stop }
    catch { Write-Warning "Could not remove the build folder ${scratch}: $($_.Exception.Message)" }
}
