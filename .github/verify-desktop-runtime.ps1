[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet(10, 11)][int]$Runtime,
    [Parameter(Mandatory)][string]$Executable,
    [string]$RuntimeConfig = (Join-Path $PSScriptRoot "../SpaceSnoop.Wpf/bin/Release/net$Runtime.0-windows/win-x64/SpaceSnoop.Wpf.runtimeconfig.json"),
    [string]$DotNetRoot = (Split-Path -Parent (Get-Command dotnet.exe).Source)
)

$ErrorActionPreference = 'Stop'
$config = (Get-Content -LiteralPath $RuntimeConfig -Raw | ConvertFrom-Json).runtimeOptions
$frameworks = @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')
if ($config.tfm -ne "net$Runtime.0" -or (Compare-Object $frameworks @($config.frameworks.name))) {
    throw "Expected a framework-dependent .NET $Runtime desktop application. Found $($config.tfm) with $($config.frameworks.name -join ', ')."
}

$root = [IO.Directory]::CreateTempSubdirectory('spacesnoop-desktop-')
try {
    foreach ($folder in @('host/fxr') + ($frameworks | ForEach-Object { "shared/$_" })) {
        $marker = if ($folder -eq 'host/fxr') { 'hostfxr.dll' } else { "$(Split-Path -Leaf $folder).deps.json" }
        $version = Get-ChildItem -LiteralPath (Join-Path $DotNetRoot $folder) -Directory |
            Where-Object Name -Match "^$Runtime\.0\.\d+$" |
            Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName $marker) -PathType Leaf } |
            Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
        if (!$version) { throw "Missing $folder for .NET $Runtime in $DotNetRoot." }
        $target = $root.CreateSubdirectory($folder)
        Copy-Item -LiteralPath $version.FullName -Destination $target.FullName -Recurse
        Write-Host "Using $folder/$($version.Name)"
    }

    $environment = @{
        DOTNET_ROOT_X64 = $root.FullName
        DOTNET_ROOT = $root.FullName
        DOTNET_DISABLE_GUI_ERRORS = '1'
    }
    $output = Join-Path $root.FullName 'gallery'
    $arguments = '--gallery', ('"{0}"' -f $output), '--pages', 'about', '--themes', 'light', '--dialogs', 'none', '--tips', 'none'
    $process = Start-Process -FilePath (Get-Item -LiteralPath $Executable).FullName -ArgumentList $arguments -Environment $environment -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $output 'index.json'))) {
        throw "SpaceSnoop failed to render the About page with only .NET $Runtime Desktop Runtime (exit $($process.ExitCode))."
    }
}
finally {
    if ($root.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and $root.Name.StartsWith('spacesnoop-desktop-')) {
        Remove-Item -LiteralPath $root.FullName -Recurse -Force
    }
}
