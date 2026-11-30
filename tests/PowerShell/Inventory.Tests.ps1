BeforeAll {
    $script:InventoryScript = (Resolve-Path (Join-Path $PSScriptRoot '../../scripts/detection/Inventory.ps1')).Path
}
Describe 'VORTEX read-only Windows inventory' {
    BeforeEach {
        Mock Get-CimInstance {
            switch ($ClassName) {
                'Win32_OperatingSystem' { [pscustomobject]@{Caption='Microsoft Windows 11 Pro';BuildNumber='26200'} }
                'Win32_ComputerSystem' { [pscustomobject]@{TotalPhysicalMemory=17179869184;HypervisorPresent=$false} }
                'Win32_Processor' { [pscustomobject]@{Name=' Test CPU ';Manufacturer='AuthenticAMD';VirtualizationFirmwareEnabled=$true} }
                'Win32_VideoController' {
                    [pscustomobject]@{Name='Radeon RX 580';PNPDeviceID='PCI\VEN_1002';AdapterCompatibility='Test vendor'}
                    [pscustomobject]@{Name='Test GeForce';PNPDeviceID='PCI\VEN_10DE';AdapterCompatibility='Test vendor'}
                    [pscustomobject]@{Name='Test Intel';PNPDeviceID='PCI\VEN_8086';AdapterCompatibility='Test vendor'}
                }
                'Win32_DiskDrive' { [pscustomobject]@{Model='Test disk';InterfaceType='NVMe';Size=512000000000} }
                'Win32_Tpm' { [pscustomobject]@{SpecVersion='2.0';IsEnabled_InitialValue=$true} }
                'Win32_EncryptableVolume' { [pscustomobject]@{ProtectionStatus=1; KeyProtector='sensitive test value'} }
                'SoftwareLicensingProduct' { [pscustomobject]@{LicenseStatus=1;PartialProductKey='DUMMY'} }
                'Win32_Service' {
                    [pscustomobject]@{Name='WinDefend';DisplayName='Defender';State='Running';StartMode='Auto'}
                    [pscustomobject]@{Name='Fax';DisplayName='Fax';State='Stopped';StartMode='Manual'}
                    [pscustomobject]@{Name='Custom';DisplayName='Custom';State='Running';StartMode='Manual'}
                }
            }
        }
        Mock Get-ItemProperty { [pscustomobject]@{EditionID='Professional'; DisplayVersion='25H2'; UBR=100} }
        Mock Confirm-SecureBootUEFI { $true }
        Mock Get-ItemPropertyValue { $null }
        Mock Test-Path { $false }
    }

    It 'reports Windows build, revision, edition, CPU and all three GPU vendors' {
        $result = & $script:InventoryScript -Section System | ConvertFrom-Json
        $result.Build | Should -Be 26200
        $result.Revision | Should -Be 100
        $result.EditionId | Should -Be 'Professional'
        $result.Cpu | Should -Be 'Test CPU'
        $result.Gpus.Manufacturer -join ',' | Should -Be 'AMD,NVIDIA,Intel'
        $result.PhysicalDisks[0].Size | Should -Be 512000000000
    }

    It 'reports support signals and omits Windows keys or volume protectors' {
        $json = & $script:InventoryScript -Section System
        $result = $json | ConvertFrom-Json
        $result.Virtualisation | Should -Be 'Available'
        $result.Tpm | Should -Be 'Available'
        $result.SecureBoot | Should -Be 'Available'
        $result.BitLocker | Should -Be 'On'
        $result.Activation | Should -Be 'Licensed'
        $result.PendingRestart | Should -BeFalse
        $json | Should -Not -Match 'DUMMY|sensitive test value'
    }

    It 'does not claim that unknown or optional services are safe to disable' {
        $services = & $script:InventoryScript -Section Services | ConvertFrom-Json
        ($services | Where-Object Name -eq 'WinDefend').Classification | Should -Be 'Protected by VORTEX'
        ($services | Where-Object Name -eq 'Fax').Classification | Should -Be 'Optional feature service (inventory only)'
        ($services | Where-Object Name -eq 'Custom').Classification | Should -Be 'Unknown'
    }
}
