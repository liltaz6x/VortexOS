# Testing VORTEX OS

Run the build and test script on a Windows x64 machine with the .NET 10 SDK and Pester 5.7.1. Unit tests use synthetic files and mocked settings. The desktop smoke test opens Control Centre and Setup, performs read-only initialization, renders each window, and exits.

The [VM Lab](VirtualMachine.md#test-a-reversible-change) runs the real animation playbook through preview, apply, repeated apply, and rollback in a disposable guest. Its JSON report records that experiment for the exact guest and revision.

For real changes, use a disposable Windows VM with a snapshot and an account created for testing. Record Windows edition, build, revision, virtual hardware, software versions, validation date, operation IDs, and evidence. Check the following behaviors before adding VM evidence to a compatibility manifest.

1. Record the active Windows setting and basic health before each experiment.
2. Preview the change and verify that Windows settings and files stay unchanged.
3. Apply the chosen operation, verify its result, and repeat the operation to check idempotency.
4. Roll back the operation and compare the restored settings with the baseline. Repeat with a simulated process interruption and an external settings change.
5. Reboot the virtual machine and check Windows Update, Defender, networking, audio, input, accessibility, and component servicing. Use physical test hardware for peripherals and gaming software that cannot be validated in a VM.
6. Test Backup using disposable data and an external virtual disk, then verify the copy and report. Use a second disposable VM for the clean Windows Setup walkthrough.
7. Test update alerts, a quiet period, a fullscreen application, a valid signed package, a tampered package, installer execution, and acquisition of a previous signed version.

Benchmark each edition before and after changes. Record idle CPU and RAM, startup entries, time to desktop, verified bytes reclaimed, application launch times, 1% low or percentile frame times, and stability observations. Record the workload, hardware (including an AMD Radeon RX 580-class device where available), Windows build, run counts, and variance. Current local smoke tests measure application behavior only. Performance improvements remain unverified until comparative tests are recorded.

An exploratory 12-second Control Centre sample on the development system recorded a 140.1 MiB working set, 73.3 MiB private memory, 4.16% mean CPU across four visible logical processors, and 20.5 seconds to finish initial inventory. A build was active on the same machine. These observations measure the application and do not establish Windows optimisation gains.
