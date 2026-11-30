Describe 'Windows ISO bootstrap' {
    BeforeAll {
        $scriptPath = Join-Path (Split-Path $PSScriptRoot -Parent) '..\scripts\build\New-VortexWindowsIso.ps1'
        $scriptPath = [IO.Path]::GetFullPath($scriptPath)
        $scratch = Join-Path $TestDrive 'iso-bootstrap'
        [IO.Directory]::CreateDirectory($scratch) | Out-Null
        $windowsIso = Join-Path $scratch 'Windows.iso'
        $setup = Join-Path $scratch 'VortexOS-Setup.exe'
        $runtime = Join-Path $scratch 'windowsdesktop-runtime-10.0-win-x64.exe'
        $oscdimg = Join-Path $scratch 'oscdimg.exe'
        $output = Join-Path $scratch 'VORTEX-Windows.iso'
        foreach ($file in @($windowsIso,$setup,$runtime,$oscdimg,$output)) {
            [IO.File]::WriteAllText($file, 'test')
        }
    }

    It 'parses without PowerShell syntax errors' {
        $tokens = $null
        $errors = $null
        [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$errors) | Out-Null
        $errors | Should -BeNullOrEmpty
    }

    It 'refuses to overwrite an existing ISO before mounting or invoking external tools' {
        {
            & $scriptPath -WindowsIso $windowsIso -VortexSetup $setup `
                -DesktopRuntimeInstaller $runtime -Architecture x64 `
                -Oscdimg $oscdimg -OutputIso $output
        } | Should -Throw '*Output already exists*'
        [IO.File]::Exists($output) | Should -BeTrue
    }
}
