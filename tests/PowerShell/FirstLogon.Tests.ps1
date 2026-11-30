Describe 'First sign-in deployment' {
    BeforeAll {
        $bootstrap = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../scripts/build/FirstLogon.ps1'))
    }
    It 'parses without syntax errors' {
        $tokens = $null
        $errors = $null
        [System.Management.Automation.Language.Parser]::ParseFile($bootstrap, [ref]$tokens, [ref]$errors) | Out-Null
        $errors | Should -BeNullOrEmpty
    }
    It 'waits for runtime and per-user installation before launching configuration' {
        Mock Start-Transcript {}
        Mock Stop-Transcript {}
        Mock Test-Path { $true }
        Mock Start-Process { [pscustomobject]@{ ExitCode = 0 } }
        & $bootstrap
        Should -Invoke Start-Process -Times 1 -Exactly -ParameterFilter { $FilePath -like '*dotnet-desktop-runtime.exe' -and $Verb -eq 'RunAs' -and $Wait }
        Should -Invoke Start-Process -Times 1 -Exactly -ParameterFilter { $FilePath -like '*VortexOS-Setup.exe' -and $Wait -and !$Verb }
        Should -Invoke Start-Process -Times 1 -Exactly -ParameterFilter { $FilePath -like '*Vortex.Setup.exe' -and $ArgumentList -contains '--first-logon' -and !$Verb }
    }
}
