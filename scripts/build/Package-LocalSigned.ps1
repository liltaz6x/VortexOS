[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+$')][string]$Repository,
    [string]$Dotnet = 'dotnet',
    [string]$InnoCompiler = '',
    [string]$Version = '0.1.1-alpha',
    [ValidateSet('x64','arm64','all')][string]$Architecture = 'x64',
    [string]$KeyDirectory = ''
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Local release key protection requires Windows.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (!$KeyDirectory) { $KeyDirectory = Join-Path $root '.tools/signing' }
$KeyDirectory = [IO.Path]::GetFullPath($KeyDirectory)
[IO.Directory]::CreateDirectory($KeyDirectory) | Out-Null
$privatePath = Join-Path $KeyDirectory 'vortex-release-key.dpapi'
$publicPath = Join-Path $KeyDirectory 'vortex-release-public.pem'
$previousNotes = $env:VORTEX_RELEASE_NOTES
$privateExists = [IO.File]::Exists($privatePath)
$publicExists = [IO.File]::Exists($publicPath)
if ($privateExists -ne $publicExists) { throw 'The signing pair is incomplete. Restore the existing key files first.' }

if (!$privateExists) {
    $key = [Security.Cryptography.RSA]::Create(3072)
    try {
        $privateBytes = $key.ExportPkcs8PrivateKey()
        try {
            $protected = [Security.Cryptography.ProtectedData]::Protect(
                $privateBytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        } finally { [Array]::Clear($privateBytes, 0, $privateBytes.Length) }
        $publicPem = $key.ExportSubjectPublicKeyInfoPem()
        foreach ($entry in @(@{ Path = $privatePath; Data = $protected },
                             @{ Path = $publicPath; Data = [Text.Encoding]::UTF8.GetBytes($publicPem) })) {
            $stream = [IO.File]::Open($entry.Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $stream.Write($entry.Data, 0, $entry.Data.Length); $stream.Flush($true) }
            finally { $stream.Dispose() }
        }
    } finally { $key.Dispose() }
}

if ($env:VORTEX_RELEASE_PRIVATE_KEY_PEM -or $env:VORTEX_RELEASE_PUBLIC_KEY_PEM) {
    throw 'Run local signing in a process without preconfigured signing variables.'
}
$raw = [Security.Cryptography.ProtectedData]::Unprotect(
    [IO.File]::ReadAllBytes($privatePath), $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
try {
    $base64 = [Convert]::ToBase64String($raw, [Base64FormattingOptions]::InsertLineBreaks)
    $env:VORTEX_RELEASE_PRIVATE_KEY_PEM = "-----BEGIN PRIVATE KEY-----`n$base64`n-----END PRIVATE KEY-----"
    $env:VORTEX_RELEASE_PUBLIC_KEY_PEM = [IO.File]::ReadAllText($publicPath)
    $changelog = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'))
    $pattern = '(?ms)^##\s+' + [regex]::Escape($Version) + '\s*\r?\n(.*?)(?=^##\s|\z)'
    $releaseNotes = [regex]::Match($changelog, $pattern)
    if (!$releaseNotes.Success) { throw "CHANGELOG.md has no section for $Version." }
    $env:VORTEX_RELEASE_NOTES = $releaseNotes.Groups[1].Value.Trim()
    & (Join-Path $PSScriptRoot 'Package.ps1') -Dotnet $Dotnet -InnoCompiler $InnoCompiler -Version $Version -Architecture $Architecture -Repository $Repository -Sign
} finally {
    $env:VORTEX_RELEASE_PRIVATE_KEY_PEM = $null
    $env:VORTEX_RELEASE_PUBLIC_KEY_PEM = $null
    $env:VORTEX_RELEASE_NOTES = $previousNotes
    [Array]::Clear($raw, 0, $raw.Length)
}
