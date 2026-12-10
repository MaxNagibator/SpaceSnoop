[CmdletBinding(DefaultParameterSetName = 'Manifest')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Publish')][ValidateSet(10, 11)][int]$Runtime,
    [Parameter(Mandatory, ParameterSetName = 'Manifest')][switch]$Manifest,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Dist,
    [Parameter(ParameterSetName = 'Publish')][string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
function Get-AssetStem([int]$Major) {
    if ($Major -eq 11) { return "SpaceSnoop-Net11-v$Version" }
    return "SpaceSnoop-v$Version"
}

$destination = (New-Item -ItemType Directory -Force -Path $Dist).FullName
if ($PSCmdlet.ParameterSetName -eq 'Publish') {
    Push-Location (Split-Path -Parent $PSScriptRoot)
    try {
        foreach ($portable in $false, $true) {
            $work = [IO.Directory]::CreateTempSubdirectory('spacesnoop-publish-')
            try {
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
                $exe = Join-Path $work.FullName "$stem.exe"
                Move-Item -LiteralPath (Join-Path $output 'SpaceSnoop.Wpf.exe') -Destination $exe
                Compress-Archive -LiteralPath $exe -DestinationPath (Join-Path $destination "$stem.zip") -Force
                if (!$portable) { Copy-Item -LiteralPath $exe -Destination $destination -Force }
            }
            finally { $work.Delete($true) }
        }
    }
    finally { Pop-Location }
    return
}

$checksums = foreach ($asset in Get-ChildItem -LiteralPath $destination -File | Sort-Object Name) {
    if ($asset.Extension -in '.exe', '.zip') {
        $hash = (Get-FileHash -LiteralPath $asset.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        [pscustomobject]@{ Name = $asset.Name; Hash = $hash; Size = $asset.Length }
    }
}
$variants = foreach ($major in 10, 11) {
    $stem = Get-AssetStem $major
    foreach ($suffix in '.zip', '.exe', '-portable.zip') {
        $name = $stem + $suffix
        $asset = $checksums | Where-Object Name -CEQ $name
        if (!$asset -or $asset.Size -le 0) { throw "Missing or empty release asset: $name" }
        if ($suffix -ne '.zip') {
            [ordered]@{ kind = 'SingleFile'; arch = 'x64'; selfContained = ($suffix -eq '-portable.zip')
                runtimeMajor = $major; asset = $name; sha256 = $asset.Hash; size = $asset.Size }
        }
    }
}
$lines = $checksums | ForEach-Object { "$($_.Hash)  $($_.Name)" }
[IO.File]::WriteAllText((Join-Path $destination 'SHA256SUMS.txt'), ($lines -join "`n") + "`n")
$index = [ordered]@{ version = $Version; variants = $variants }
$index | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $destination 'update-manifest.json') -Encoding utf8NoBOM
