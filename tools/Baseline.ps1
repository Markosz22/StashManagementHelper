#requires -Version 7.2
param([switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$previousPluginsPath = $env:PluginsPath
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:PluginsPath = ''
    $out = (New-Item -ItemType Directory -Path "artifacts/validation/$(Get-Date -Format yyyyMMdd-HHmmss-fff)").FullName
    Write-Host "Baseline output $out"
    function Invoke-BaselineDotnet([string]$LogName, [string[]]$Arguments) {
        & dotnet @Arguments *> "$out/$LogName.log"
        if ($LASTEXITCODE) {
            Get-Content "$out/$LogName.log" -Tail 15
            throw "$LogName failed"
        }
    }

    $solution = 'StashManagementHelper.slnx'
    $project = 'src/StashManagementHelper/StashManagementHelper.csproj'
    $build = @('build', $project, '-c', 'Release', '--no-incremental', '--no-restore', '-p:DeployPlugin=false')
    if (!$NoRestore) {
        Invoke-BaselineDotnet 'restore' @('restore', $solution, '--locked-mode', '--configfile', 'NuGet.Config')
    }
    Invoke-BaselineDotnet 'runtimes' @('--list-runtimes')
    Invoke-BaselineDotnet 'solution' @('build', $solution, '-c', 'Release', '--no-restore',
        '-warnaserror', '-p:DeployPlugin=false', '-p:SmhDiagnostics=false')
    foreach ($suite in 'tools/ItemChecks', 'tests/ManagedChecks', 'tests/SettingsChecks', 'tests/TraceChecks') {
        $name = Split-Path $suite -Leaf
        Invoke-BaselineDotnet $name @('run', '--project', $suite, '-c', 'Release', '--no-build')
        Get-Content "$out/$name.log"
    }
    Copy-Item tools/ItemChecks/obj/current.txt "$out/hierarchy.txt"
    Invoke-BaselineDotnet 'release' ($build + @('-o', "$out/release", '-p:SmhDiagnostics=false', '-warnaserror'))
    Invoke-BaselineDotnet 'diagnostic' ($build + @('-o', "$out/diagnostic", '-p:SmhDiagnostics=true', '-warnaserror'))
    Invoke-BaselineDotnet 'analysis' ($build + @('-o', "$out/analysis", '-p:SmhDiagnostics=false',
        '-p:Nullable=enable', '-p:AnalysisLevel=10.0-recommended', "-p:ErrorLog=$out/analysis.sarif"))
    Get-Content "$out/analysis.log" -Tail 4

    # Match the source statement instead of line numbers. Repeated findings count separately.
    $analysis = Get-Content "$out/analysis.sarif" -Raw | ConvertFrom-Json -AsHashtable
    $findings = foreach ($result in $analysis.runs[0].results) {
        if ($result.level -ne 'warning' -or $result.suppressionStates) { continue }
        $location = $result.locations[0].resultFile
        $file = ([uri]$location.uri).LocalPath
        $relative = [IO.Path]::GetRelativePath($PWD.Path, $file).Replace('\', '/')
        $statement = (Get-Content -LiteralPath $file)[$location.region.startLine - 1].Trim()
        "$relative $($result.ruleId) $statement"
    }
    $report = "$out/analysis.txt"
    Set-Content $report -Value @($findings | Sort-Object)
    $added = Compare-Object @(Get-Content tools/analysis-baseline.txt) @($findings | Sort-Object) -CaseSensitive |
        Where-Object SideIndicator -eq '=>'
    if ($added) { $added.InputObject | Write-Host; throw 'New analyzer warnings' }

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

    $graph = foreach ($entry in ([xml](Get-Content $solution -Raw)).Solution.Project) {
        $assets = "$(Split-Path $entry.Path -Parent)/obj/project.assets.json"
        $data = Get-Content $assets -Raw | ConvertFrom-Json -AsHashtable
        foreach ($lib in $data.libraries.Keys) {
            [ordered]@{ project = $assets; package = $lib; sha512 = $data.libraries[$lib].sha512 }
        }
    }
    $checkout = Test-Path .git
    [ordered]@{
        commit = if ($checkout) { git rev-parse HEAD }
        tree = if ($checkout) { git rev-parse 'HEAD^{tree}' }
        changes = if ($checkout) { @(git status --porcelain) }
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
