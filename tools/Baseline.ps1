#requires -Version 7.2
param([switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$previousPluginsPath = $env:PluginsPath
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:PluginsPath = ''
    $out = (New-Item -ItemType Directory -Path "artifacts/stage1/$(Get-Date -Format yyyyMMdd-HHmmss-fff)").FullName
    Write-Host "Baseline output $out"
    function Invoke-BaselineDotnet([string]$LogName, [string[]]$Arguments) {
        & dotnet @Arguments *> "$out/$LogName.log"
        if ($LASTEXITCODE) {
            Get-Content "$out/$LogName.log" -Tail 15
            throw "$LogName failed"
        }
    }

    $project = 'StashManagementHelper.csproj'
    $check = 'tools/ItemChecks/ItemChecks.csproj'
    $build = @('build', $project, '-c', 'Release', '--no-incremental', '--no-restore', '-p:PluginsPath=')
    if (!$NoRestore) {
        foreach ($file in $project, $check) {
            Invoke-BaselineDotnet "restore-$(Split-Path $file -LeafBase)" @('restore', $file, '--configfile', 'NuGet.Config')
        }
    }
    Invoke-BaselineDotnet 'runtimes' @('--list-runtimes')
    Invoke-BaselineDotnet 'release' ($build + @('-o', "$out/release", '-p:SmhDiagnostics=false'))
    Invoke-BaselineDotnet 'checks' @('run', '--project', $check, '-c', 'Release', '--no-restore')
    Get-Content "$out/checks.log"
    Copy-Item tools/ItemChecks/obj/current.txt "$out/hierarchy.txt"
    if (!$NoRestore) {
        Invoke-BaselineDotnet 'restore-trace' @('restore', 'tools/TraceChecks', '--configfile', 'NuGet.Config')
    }
    Invoke-BaselineDotnet 'trace-tests' @('run', '--project', 'tools/TraceChecks', '-c', 'Release', '--no-restore')
    Get-Content "$out/trace-tests.log"
    Invoke-BaselineDotnet 'diagnostic' ($build + @('-o', "$out/diagnostic", '-p:SmhDiagnostics=true'))
    Invoke-BaselineDotnet 'analysis' ($build + @('-o', "$out/analysis", '-p:SmhDiagnostics=false',
        '-p:Nullable=enable', '-p:AnalysisLevel=10.0-recommended'))
    Get-Content "$out/analysis.log" -Tail 4

    $name = 'StashManagementHelper.dll'
    $dll = "$out/release/$name"
    $entry = "BepInEx/plugins/StashManagementHelper/$name"
    $archive = "$out/release.zip"
    $zip = [IO.Compression.ZipFile]::Open($archive, 'Create')
    try { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $dll, $entry) }
    finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($zip.Entries.Count -ne 1 -or $zip.Entries[0].FullName -cne $entry) { throw 'Invalid ZIP layout' }
        $stream = $zip.Entries[0].Open()
        try { $packed = (Get-FileHash -InputStream $stream).Hash }
        finally { $stream.Dispose() }
    } finally { $zip.Dispose() }
    if ($packed -ne (Get-FileHash $dll).Hash) { throw 'ZIP content mismatch' }

    $graph = foreach ($assets in 'obj/project.assets.json', 'tools/ItemChecks/obj/project.assets.json') {
        $data = Get-Content $assets -Raw | ConvertFrom-Json -AsHashtable
        foreach ($lib in $data.libraries.Keys) {
            [ordered]@{ project = $assets; package = $lib; sha512 = $data.libraries[$lib].sha512 }
        }
    }
    [ordered]@{
        commit = git rev-parse HEAD
        tree = git rev-parse 'HEAD^{tree}'
        changes = @(git status --porcelain)
        sdk = dotnet --version
        restored = !$NoRestore
        dllSha256 = $packed
        diagnosticSha256 = (Get-FileHash "$out/diagnostic/$name").Hash
        hierarchySha256 = (Get-FileHash "$out/hierarchy.txt").Hash
        dependencies = $graph
    } | ConvertTo-Json -Depth 4 | Set-Content "$out/manifest.json"
    Write-Host "Verified Release ZIP and DLL $packed"
} finally {
    $env:PluginsPath = $previousPluginsPath
    Pop-Location
}
