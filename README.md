# AndroidEmulatorDetector

Heuristic Android emulator detection for Unity.

## Installation

Put `AndroidEmulatorDetector.cs` into `Assets/Scripts/`. No manifest changes are needed.

## Usage

```csharp
var result = AndroidEmulatorDetector.Evaluate();
Debug.Log($"score={result.Score} emulator={result.IsLikelyEmulator} " +
          $"signals={string.Join(",", result.Signals)}");

bool strict = AndroidEmulatorDetector.IsEmulator(threshold: 30);
```

Call it from the main thread. The result is cached for the whole session. In the Editor and on other platforms the result is empty.

## Signals

| Signal | Weight | What is checked |
|---|---|---|
| `qemu_prop` | 60 | `ro.kernel.qemu`, `ro.boot.qemu` |
| `virtual_hardware` | 60 | goldfish, ranchu, vbox86 |
| `sdk_build` | 50 | SDK, Genymotion and similar markers in `Build` |
| `emulator_files` | 50 | QEMU, Genymotion and Nox devices and files |
| `x86_abi` | 30 | x86 in the ABI list |
| `native_bridge` | 30 | ARM translation (houdini, ndk_translation) |
| `generic_build` | 15 | generic/vbox in `Build` |
| `cpu_hypervisor` | 15 | hypervisor flag in `/proc/cpuinfo` |
| `no_accelerometer` | 15 | no accelerometer |

Default threshold: **50**.

## Chromebooks and Google Play Games on PC

They set the `IsChromeOs` and `IsPlayGamesPc` flags and are not treated as emulators, even if `Score` is high. Check the flags separately if you want to block them.

## Limitations

- Rooted emulators with spoofed properties may pass.
- Rare real x86 devices may score 60 (`x86_abi` + `native_bridge`).
- The weights are heuristic. Calibrate them on your own devices.
- For purchase protection and anti-cheat, use server-side verification with the Play Integrity API.

## Before release

- Test real phones and tablets from different vendors.
- Test Android Studio Emulator (x86_64 and ARM64).
- Test BlueStacks, LDPlayer, Nox, MuMu and Genymotion, whichever matter for your audience.

Test a build with IL2CPP and the same stripping level as your release.
