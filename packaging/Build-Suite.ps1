#Requires -Version 7.2
# Builds one setup that installs ARTO Launcher, ARTO, ARTO Draft, ARTO Sheets and ARTO Office. ARTO Draft and ARTO Sheets
# are built from their own repositories, which by default sit beside this one.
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
        @{ Name = "Launcher"; Root = $repo; Project = "src/Arto.Launcher/Arto.Launcher.csproj"; Exe = "ArtoLauncher"
            Define = @("/DLAUNCHER=1"); Fonts = "src/Esti.UI.Carbon/Fonts"; Properties = @("-p:EstiInstaller=true", "-p:Version=$version") }
        @{ Name = "Office"; Root = $repo; Project = "src/Arto.Office/Arto.Office.csproj"; Exe = "ArtoOffice"
            Define = @("/DOFFICE=1"); Fonts = "src/Esti.UI.Carbon/Fonts"; Properties = @("-p:EstiInstaller=true", "-p:Version=$version") }
        @{ Name = "Draft"; Root = $Draft; Project = "src/Arto.Cad/Arto.Cad.csproj"; Exe = "ArtoDraft"; Define = @(); Fonts = "assets/fonts"; Properties = @() }
        @{ Name = "Sheets"; Root = $Sheets; Project = "src/Arto.Sheets/Arto.Sheets.csproj"; Exe = "ArtoSheets"; Define = @("/DSHEETS=1"); Fonts = "draft/assets/fonts"; Properties = @() }
    )
    $setups = @{}
    foreach ($app in $apps) {
        $project = Join-Path $app.Root $app.Project
        if (!(Test-Path -LiteralPath $project)) { throw "ARTO $($app.Name) was not found at $($app.Root)." }
        $publish = Join-Path $scratch "$($app.Name)-publish"
        & $Dotnet publish $project -c Release -r win-x64 --self-contained true --artifacts-path (Join-Path $scratch "$($app.Name)-build") -o $publish $app.Properties
        if ($LASTEXITCODE -ne 0) { throw "ARTO $($app.Name) publish failed." }
        # ARTO Office's billing is a WPF program, kept in its own folder so that the two runtimes do not mix.
        if ($app.Name -eq "Office") {
            $billing = Join-Path $publish "Billing"
            & $Dotnet publish (Join-Path $repo "src/Arto.Billing/Arto.Billing.csproj") -c Release -r win-x64 --self-contained true `
                --artifacts-path (Join-Path $scratch "Billing-build") -o $billing "-p:EstiInstaller=true" "-p:Version=$version"
            if ($LASTEXITCODE -ne 0) { throw "ARTO Billing publish failed." }
            if (!(Test-Path -LiteralPath (Join-Path $billing "ArtoBilling.exe"))) { throw "ARTO Billing publish is missing ArtoBilling.exe." }
        }
        # Debug symbols of the native libraries are larger than the libraries and nothing reads them on a user's PC.
        Get-ChildItem -LiteralPath $publish -Filter *.pdb -File -Recurse | Remove-Item -Force
        foreach ($file in "$($app.Exe).exe", "$($app.Exe).pri", "App.xbf") {
            if (!(Test-Path -LiteralPath (Join-Path $publish $file))) { throw "ARTO $($app.Name) publish is missing $file." }
        }
        foreach ($notice in "LICENSE", "NOTICE", "THIRD-PARTY-NOTICES.md") {
            Copy-Item -LiteralPath (Join-Path $app.Root $notice) -Destination $publish
        }
        Copy-Item -LiteralPath (Join-Path $app.Root "$($app.Fonts)/OFL.txt") -Destination (Join-Path $publish "Noto-Sans-OFL.txt")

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

    & $MakeNsis /V2 "/DSETUP=$setup" "/DLAUNCHERSETUP=$($setups.Launcher)" "/DARTOSETUP=$artoSetup" "/DDRAFTSETUP=$($setups.Draft)" "/DSHEETSSETUP=$($setups.Sheets)" "/DOFFICESETUP=$($setups.Office)" `
        "/DAPPVERSION=$version" "/DFILEVERSION=$fileVersion" (Join-Path $PSScriptRoot "Suite.nsi")
    if ($LASTEXITCODE -ne 0) { throw "Suite installer compilation failed." }
    $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$setup.sha256" -Value "$hash  $([IO.Path]::GetFileName($setup))" -Encoding ascii
    Write-Output $setup
} finally {
    try { Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction Stop }
    catch { Write-Warning "Could not remove the build folder ${scratch}: $($_.Exception.Message)" }
}
