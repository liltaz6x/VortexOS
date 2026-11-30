param(
    [Parameter(Mandatory)]
    [ValidateSet('System','Services','Packages','Updates')]
    [string]$Section
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)

function Get-OptionalValue([scriptblock]$Query, $Default) {
    try { & $Query } catch { $Default }
}

switch ($Section) {
    System {
        $os = Get-CimInstance -ClassName Win32_OperatingSystem
        $computer = Get-CimInstance -ClassName Win32_ComputerSystem
        $cpu = @(Get-CimInstance -ClassName Win32_Processor)
        $graphics = @(Get-OptionalValue { Get-CimInstance -ClassName Win32_VideoController } @())
        $disks = @(Get-OptionalValue { Get-CimInstance -ClassName Win32_DiskDrive } @())
        $version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
        $tpm = Get-OptionalValue { Get-CimInstance -Namespace root/cimv2/security/microsofttpm -Class Win32_Tpm } $null
        $secureBoot = Get-OptionalValue { Confirm-SecureBootUEFI } $null
        if ($null -eq $secureBoot) {
            $secureBoot = Get-OptionalValue {
                $setting = Get-ItemPropertyValue 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -Name UEFISecureBootEnabled
                [bool]$setting
            } $null
        }
        $bitLocker = Get-OptionalValue {
            if ($env:SystemDrive -notmatch '^[A-Za-z]:$') { return 'Unknown' }
            $volume = Get-CimInstance -Namespace 'root/cimv2/security/microsoftvolumeencryption' -ClassName Win32_EncryptableVolume -Filter "DriveLetter='$env:SystemDrive'"
            switch ($volume.ProtectionStatus) {
                0 { 'Off' }
                1 { 'On' }
                default { 'Unknown' }
            }
        } 'Unknown'
        $activation = Get-OptionalValue {
            $products = @(Get-CimInstance -ClassName SoftwareLicensingProduct -Filter "ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL")
            if ($products.LicenseStatus -contains 1) { 'Licensed' }
            elseif ($products.Count -gt 0) { 'No active licence reported' }
            else { 'Unknown' }
        } 'Unknown'
        $pendingFileChanges = Get-OptionalValue {
            Get-ItemPropertyValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations
        } $null
        $pending = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
            (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
            [bool]$pendingFileChanges
        $result = [ordered]@{
            Windows = [string]$os.Caption
            EditionId = [string]$version.EditionID
            DisplayVersion = [string]$version.DisplayVersion
            Build = [int]$os.BuildNumber
            Revision = [int]$version.UBR
            Cpu = (($cpu | ForEach-Object { $_.Name.Trim() }) -join '; ')
            CpuManufacturer = (($cpu.Manufacturer | Sort-Object -Unique) -join ', ')
            RamBytes = [long]$computer.TotalPhysicalMemory
            Gpus = @($graphics | ForEach-Object {
                $vendor = switch -Regex ($_.PNPDeviceID) {
                    'VEN_1002|VEN_1022' { 'AMD'; break }
                    'VEN_10DE' { 'NVIDIA'; break }
                    'VEN_8086' { 'Intel'; break }
                    default { [string]$_.AdapterCompatibility }
                }
                @{ Name = [string]$_.Name; Manufacturer = $vendor }
            })
            PhysicalDisks = @($disks | ForEach-Object { @{
                Model = [string]$_.Model
                Interface = [string]$_.InterfaceType
                Size = [long]$_.Size
            } })
            Virtualisation = if ($computer.HypervisorPresent -or $cpu.VirtualizationFirmwareEnabled -contains $true) {
                'Available'
            } elseif ($cpu.VirtualizationFirmwareEnabled -contains $false) { 'Unavailable' } else { 'Unknown' }
            Tpm = if ($tpm) {
                if ($tpm.IsEnabled_InitialValue) { 'Available' } else { 'Unavailable' }
            } else { 'Unknown' }
            TpmVersion = if ($tpm) { [string]$tpm.SpecVersion } else { $null }
            SecureBoot = if ($null -eq $secureBoot) { 'Unknown' } elseif ($secureBoot) { 'Available' } else { 'Unavailable' }
            BitLocker = if ($bitLocker) { $bitLocker } else { 'Unknown' }
            Activation = $activation
            PendingRestart = [bool]$pending
        }
    }
    Services {
        $essential = @('WinDefend','MpsSvc','wuauserv','SecurityHealthService','SamSs','RpcSs','Audiosrv',
            'AudioEndpointBuilder','Dhcp','Dnscache','nsi','LanmanWorkstation','PlugPlay','CryptSvc',
            'TrustedInstaller','BFE','bthserv','hidserv','DcomLaunch','Winmgmt')
        $optional = @('Fax','RetailDemo')
        $result = @(Get-CimInstance -ClassName Win32_Service | Sort-Object DisplayName | ForEach-Object {
            @{
                Name = [string]$_.Name
                DisplayName = [string]$_.DisplayName
                State = [string]$_.State
                StartMode = [string]$_.StartMode
                Classification = if ($essential -contains $_.Name) { 'Protected by VORTEX' }
                    elseif ($optional -contains $_.Name) { 'Optional feature service (inventory only)' }
                    else { 'Unknown' }
            }
        })
    }
    Packages {
        $result = @(Get-AppxPackage | Sort-Object Name | ForEach-Object {
            @{ Name = [string]$_.Name; Publisher = [string]$_.Publisher }
        })
    }
    Updates {
        $session = New-Object -ComObject Microsoft.Update.Session
        $searcher = $session.CreateUpdateSearcher()
        $searcher.Online = $false
        $search = $searcher.Search('IsInstalled=0 and IsHidden=0')
        if ($search.ResultCode -ne 2) { throw 'The Windows Update cache query did not succeed.' }
        $systemInfo = New-Object -ComObject Microsoft.Update.SystemInfo
        $result = @{
            Titles = @($search.Updates | ForEach-Object { [string]$_.Title })
            RestartRequired = [bool]$systemInfo.RebootRequired
            Source = 'Local Windows Update cache; open Windows Update to refresh.'
        }
    }
}
ConvertTo-Json -Depth 6 -InputObject $result -Compress
