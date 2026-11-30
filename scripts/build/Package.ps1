[CmdletBinding()]
param(
    [string]$Dotnet = 'dotnet',
    [string]$InnoCompiler = '',
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')][string]$Version = '0.1.1-alpha',
    [ValidateSet('x64','arm64','all')][string]$Architecture = 'x64',
    [string]$Repository = '',
    [switch]$Sign
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$artifacts = Join-Path $root 'artifacts'
$staging = Join-Path $artifacts ('pack-' + [Guid]::NewGuid().ToString('N'))
$output = Join-Path $staging 'release'
$final = Join-Path $artifacts 'release'
$architectures = if ($Architecture -eq 'all') { @('x64','arm64') } else { @($Architecture) }
foreach ($path in $staging,$output,$final) { [IO.Directory]::CreateDirectory($path) | Out-Null }

function Invoke-Dotnet {
    & $Dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)." }
}
function Add-Payload([string]$Source, [string]$Target) {
    foreach ($item in Get-ChildItem -LiteralPath $Source -Recurse -File) {
        $relative = [IO.Path]::GetRelativePath($Source, $item.FullName)
        $destination = Join-Path $Target $relative
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
        if (Test-Path -LiteralPath $destination) {
            if ((Get-FileHash $item.FullName).Hash -ne (Get-FileHash $destination).Hash) {
                throw "Published files disagree: $relative."
            }
        } else {
            Copy-Item -LiteralPath $item.FullName -Destination $destination
        }
    }
}

Push-Location $root
try {
    $releaseConfig = $null
    if ($Sign) {
        if (!$Repository) { throw 'Provide the verified release repository before signing.' }
        $releaseConfig = Join-Path $staging 'github.json'
        Invoke-Dotnet run --project src/Vortex.ReleaseTool -c Release -- configure $Repository $releaseConfig
    }

    foreach ($targetArchitecture in $architectures) {
        $runtime = "win-$targetArchitecture"
        $package = Join-Path $staging "payload-$targetArchitecture"
        $portable = Join-Path $staging "portable-$targetArchitecture"
        $portableName = if ($targetArchitecture -eq 'x64') { 'VortexOS-Portable.zip' } else { "VortexOS-Portable-$targetArchitecture.zip" }
        foreach ($folder in $package,$portable) { [IO.Directory]::CreateDirectory($folder) | Out-Null }

        foreach ($name in 'ControlCentre','CLI','Setup') {
            $component = Join-Path $staging "$name-$targetArchitecture"
            Invoke-Dotnet publish "src/Vortex.$name" -c Release -r $runtime --self-contained true -o $component '-p:DebugType=None'
            Add-Payload $component $package
            if ($name -ne 'Setup') { Add-Payload $component $portable }
        }
        foreach ($folder in $package,$portable) {
            foreach ($file in 'LICENSE','README.md','IMPLEMENTATION_STATUS.md') { Copy-Item -LiteralPath $file -Destination $folder }
            Copy-Item -LiteralPath 'docs' -Destination $folder -Recurse
        }
        if ($Sign) {
            foreach ($folder in $package,$portable) {
                $directory = Join-Path $folder 'release-config'
                [IO.Directory]::CreateDirectory($directory) | Out-Null
                Copy-Item -LiteralPath $releaseConfig -Destination $directory
            }
        }
        [IO.File]::WriteAllText((Join-Path $portable 'portable.mode'), 'VORTEX portable diagnostics')
        Compress-Archive -Path (Join-Path $portable '*') -DestinationPath (Join-Path $output $portableName) -CompressionLevel Optimal

        if (!$InnoCompiler) {
            $programFilesX86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
            if ($programFilesX86) { $InnoCompiler = Join-Path $programFilesX86 'Inno Setup 6/ISCC.exe' }
        }
        if (!(Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) { throw 'Provide the path to Inno Setup 6 ISCC.exe.' }
        & $InnoCompiler "/DVortexVersion=$Version" "/DVortexPayload=$package" "/DVortexOutput=$output" "/DVortexArchitecture=$targetArchitecture" 'installer/VortexOS.iss'
        if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed for $targetArchitecture ($LASTEXITCODE)." }
    }

    $vmLab = Join-Path $staging 'vm-lab'
    Invoke-Dotnet publish 'tests/Vortex.VmLab' -c Release -r win-x64 --self-contained true -o $vmLab '-p:DebugType=None'
    Compress-Archive -Path (Join-Path $vmLab '*') -DestinationPath (Join-Path $output 'VortexOS-VM-Lab.zip') -CompressionLevel Optimal

    Get-ChildItem -Path 'playbooks/*/VortexOS-*.vortex.json' -File | Copy-Item -Destination $output
    $checksums = Get-ChildItem -LiteralPath $output -File | Sort-Object Name | ForEach-Object {
        "$( (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() )  $($_.Name)"
    }
    [IO.File]::WriteAllLines((Join-Path $output 'SHA256SUMS.txt'), [string[]]$checksums)
    if ($Sign) { Invoke-Dotnet run --project src/Vortex.ReleaseTool -c Release -- sign $Version $output }

    $destination = Join-Path $final ($(if ($Sign) { "signed-$Version" } else { "unsigned-$Version" }) + '-' + [Guid]::NewGuid().ToString('N'))
    Move-Item -LiteralPath $output -Destination $destination
    Write-Host "Release artifacts saved to $destination"
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $staging -PathType Container) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
