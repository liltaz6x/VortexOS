# Run VORTEX OS in a Windows VM

VORTEX OS runs inside a Windows guest. The alpha installer provides the Control Centre, Setup and diagnostics. The separate VM Lab exercises the real playbook engine with one reversible setting.

## Create a disposable guest

- On a Windows 11-compatible x64 host, use the [official Windows 11 x64 ISO](https://www.microsoft.com/software-download/windows11) or [Microsoft's 90-day Enterprise evaluation](https://www.microsoft.com/en-us/evalcenter/download-windows-11-enterprise). A Hyper-V guest needs Generation 2, Secure Boot and a virtual TPM. Microsoft's Windows 11 guest requirements also cover the host CPU. [Microsoft VM requirements](https://learn.microsoft.com/en-us/windows/whats-new/windows-11-requirements#virtual-machine-support)
- For an older x64 host, use Windows 10 Enterprise LTSC 2021 if you already have the media and licence. Alternatively, use the official Windows 10 22H2 ISO and a suitable Windows licence for a short-lived, isolated lab. Regular servicing for 22H2 ended on 14 October 2025. [Microsoft Windows 10 download](https://www.microsoft.com/software-download/windows10) · [LTSC 2021 lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/windows-10-enterprise-ltsc-2021)
- For an evaluation on older hardware, Microsoft's Windows Server 2025 x64 ISO offers **Standard Evaluation (Desktop Experience)**. Use it for GUI and engine smoke testing. Windows client compatibility needs a separate client guest. Microsoft requires internet activation for the evaluation within 10 days. [Server 2025 evaluation](https://www.microsoft.com/en-gb/evalcenter/download-windows-server-2025) · [Server hardware requirements](https://learn.microsoft.com/en-us/windows-server/get-started/hardware-requirements)
- Use Hyper-V if it is available, or create a guest in Oracle VirtualBox. Allocate **2 vCPUs, 6 GB RAM, and an 80 GB dynamically allocated virtual disk** as a starting point. Attach the ISO as a virtual DVD. Select manual installation in VirtualBox, and install Windows from the VM console onto the new virtual disk. [Create a Hyper-V VM](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/create-a-virtual-machine-in-hyper-v) · [Create a VirtualBox VM](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/create-vm.html)
- If the hypervisor reports that hardware virtualisation is unavailable, check **Task Manager → Performance → CPU → Virtualisation** on the host and consult the device manufacturer's firmware instructions for Intel VT-x or AMD-V.

## Run the alpha

1. Copy `VortexOS-Setup.exe` and `VortexOS-VM-Lab.zip` into the guest. Download the installer from the [VORTEX OS 0.1.1-alpha release](https://github.com/liltaz6x/VortexOS/releases/tag/v0.1.1-alpha) on the host if needed. Transfer a folder containing only the test files. [Hyper-V file transfer](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/enhanced-session-mode) · [VirtualBox file transfer](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/guestadditions.html)
2. Inside the guest, install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0). Run `VortexOS-Setup.exe`. In VORTEX Setup, choose **Use existing installation** because Windows is already installed in the guest. Microsoft's .NET support for Windows 10 covers LTSC and Enterprise editions. [Supported .NET operating systems](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)
3. Open **VORTEX OS Control Centre** from the guest Start menu. Open **Overview** for the system scan and **Optimisation** for the preview. The signed alpha keeps its shipped build and revision gate, so **Diagnostic only** is expected on a new guest.
4. For a read-only UI trial, extract `VortexOS-Portable.zip` from the same draft and open `Vortex.ControlCentre.exe` instead of installing the application.

## Test a reversible change

Take a VM checkpoint or snapshot with the guest ready. Extract the VM Lab ZIP inside the guest, open PowerShell in that folder as the same signed-in account, and run:

```powershell
.\Vortex.VmLab.exe --probe
.\Vortex.VmLab.exe --run
```

The lab recognises Hyper-V and VirtualBox guest identities and accepts only the candidate Windows x64 builds listed for the animation operation. It previews the change, temporarily turns off window minimise animation, verifies it, checks that reapplying makes no further change, and restores the original value. A successful run saves a JSON report under `%LOCALAPPDATA%\VortexOS\VmLab`.

If the probe shows animation is already disabled, open `SystemPropertiesPerformance.exe` in the guest and check **Animate windows when minimizing and maximizing**, then retry. If a run is interrupted, use `.\Vortex.VmLab.exe --recover` from the same guest account, or restore the VM checkpoint. Copy any reports you want to keep before restoring a snapshot. [Hyper-V checkpoints](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/checkpoints) · [VirtualBox snapshots](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/working-with-vms.html)

The report covers one real operation on that guest and Windows revision. See [release validation](Testing.md) for the remaining health and compatibility checks.

## Build the lab from source

Use the .NET 10 SDK on Windows x64 from the repository root. The published helper uses the guest's installed runtime.

```powershell
dotnet publish tests/Vortex.VmLab -c Release -r win-x64 --no-self-contained -o artifacts/vm-lab
```
