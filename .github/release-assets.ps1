[CmdletBinding(DefaultParameterSetName = 'Manifest')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Publish')][ValidateSet(10, 11)][int]$Runtime,
    [Parameter(Mandatory, ParameterSetName = 'Manifest')][switch]$Manifest,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Dist,
    [Parameter(ParameterSetName = 'Publish')][string]$DotNet = 'dotnet',
    [Parameter(ParameterSetName = 'Publish')][string]$BuildDirectory = (Join-Path $PSScriptRoot '../artifacts/release')
)

$ErrorActionPreference = 'Stop'
function Get-AssetStem([int]$Major) {
    if ($Major -eq 11) { return "SpaceSnoop-Net11-v$Version" }
    return "SpaceSnoop-v$Version"
}
function Write-TextIfChanged([string]$Path, [string]$Value) {
    if (![IO.File]::Exists($Path) -or [IO.File]::ReadAllText($Path) -cne $Value) {
        [IO.File]::WriteAllText($Path, $Value)
    }
}

$destination = (New-Item -ItemType Directory -Force -Path $Dist).FullName
if ($PSCmdlet.ParameterSetName -eq 'Publish') {
    $build = (New-Item -ItemType Directory -Force -Path $BuildDirectory).FullName
    Push-Location (Split-Path -Parent $PSScriptRoot)
    try {
        foreach ($portable in $false, $true) {
            $edition = if ($portable) { 'portable' } else { 'framework-dependent' }
            $work = [IO.Directory]::CreateDirectory((Join-Path $build "net$Runtime/$edition"))
            $mutexName = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($work.FullName.ToUpperInvariant())))
            $mutex = [Threading.Mutex]::new($false, "SpaceSnoop-release-$mutexName")
            $acquired = $false
            try {
                try { [void]$mutex.WaitOne() } catch [Threading.AbandonedMutexException] { }
                $acquired = $true
                $output = Join-Path $work.FullName 'publish'
                $options = @('-c', 'Release', '-r', 'win-x64', '--artifacts-path', (Join-Path $work.FullName 'artifacts'),
                    '-o', $output, "-p:UseNet11=$($Runtime -eq 11)", "-p:Version=$Version",
                    '-p:PublishSingleFile=true', '-p:PublishReadyToRun=true')
                $stem = Get-AssetStem $Runtime
                if ($portable) {
                    $options += '--self-contained', '-p:PortableBuild=true', '-p:IncludeAllContentForSelfExtract=true'
                    $stem += '-portable'
                } else {
                    $options += '--no-self-contained'
                }
                & $DotNet publish 'SpaceSnoop.Wpf/SpaceSnoop.Wpf.csproj' @options
                if ($LASTEXITCODE) { throw "dotnet publish failed for $stem (exit $LASTEXITCODE)." }
                $exe = Join-Path $output 'SpaceSnoop.Wpf.exe'
                $digest = (Get-FileHash -LiteralPath $exe).Hash
                $zip = Join-Path $destination "$stem.zip"
                $temporaryZip = "$zip.$mutexName.tmp"
                [IO.File]::Delete($temporaryZip)
                $receipt = Join-Path $work.FullName 'archive.sha256'
                if (!(Test-Path -LiteralPath $zip) -or !(Test-Path -LiteralPath $receipt) -or
                    [IO.File]::ReadAllText($receipt) -ne "$digest $((Get-FileHash -LiteralPath $zip).Hash) $stem") {
                    try {
                        $archive = [IO.Compression.ZipFile]::Open($temporaryZip, [IO.Compression.ZipArchiveMode]::Create)
                        try {
                            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $exe, "$stem.exe")
                        } finally { $archive.Dispose() }
                        [IO.File]::Move($temporaryZip, $zip, $true)
                        [IO.File]::WriteAllText($receipt, "$digest $((Get-FileHash -LiteralPath $zip).Hash) $stem")
                    } finally { [IO.File]::Delete($temporaryZip) }
                }
                if (!$portable) {
                    $download = Join-Path $destination "$stem.exe"
                    $temporaryExe = "$download.$mutexName.tmp"
                    [IO.File]::Delete($temporaryExe)
                    if (!(Test-Path -LiteralPath $download) -or (Get-FileHash -LiteralPath $download).Hash -ne $digest) {
                        try {
                            [IO.File]::Copy($exe, $temporaryExe)
                            [IO.File]::Move($temporaryExe, $download, $true)
                        } finally { [IO.File]::Delete($temporaryExe) }
                    }
                }
            }
            finally {
                if ($acquired) { $mutex.ReleaseMutex() }
                $mutex.Dispose()
            }
        }
    }
    finally { Pop-Location }
    return
}

$checksums = @{}
$variants = foreach ($major in 10, 11) {
    $stem = Get-AssetStem $major
    foreach ($suffix in '.zip', '.exe', '-portable.zip') {
        $name = $stem + $suffix
        $asset = [IO.FileInfo]::new((Join-Path $destination $name))
        if (!$asset.Exists -or $asset.Length -le 0) { throw "Missing or empty release asset: $name" }
        $checksums[$name] = (Get-FileHash -LiteralPath $asset.FullName).Hash.ToLowerInvariant()
        if ($suffix -ne '.zip') {
            [ordered]@{ kind = 'SingleFile'; arch = 'x64'; selfContained = ($suffix -eq '-portable.zip')
                runtimeMajor = $major; asset = $name; sha256 = $checksums[$name]; size = $asset.Length }
        }
    }
}
$expected = @($checksums.Keys) + 'SHA256SUMS.txt', 'update-manifest.json'
foreach ($file in Get-ChildItem -LiteralPath $destination -Force) {
    if ($file.Name -cnotin $expected) { throw "Unexpected file in release directory: $($file.Name)" }
}
$lines = $checksums.Keys | Sort-Object | ForEach-Object { "$($checksums[$_])  $_" }
Write-TextIfChanged (Join-Path $destination 'SHA256SUMS.txt') (($lines -join "`n") + "`n")
$index = [ordered]@{ version = $Version; variants = $variants }
Write-TextIfChanged (Join-Path $destination 'update-manifest.json') (($index | ConvertTo-Json -Depth 4) + "`n")
