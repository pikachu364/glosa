# .NET 10 / .NET 11 automatic fallback test

## Scope

- Base: `test/dotnet-11` (itself based on `chore/update-third-party-notices`)
- Test branch: `test/dotnet-10-11-fallback`
- This is an isolated experiment. It does not modify the base branch or merge anything.
- Avalonia remains at 12.2.1; NuGet package versions are otherwise unchanged.

## Intended behavior

- x64 CPUs exposing the complete x86-64-v2 feature set launch the .NET 11 build.
- x64 CPUs missing any required feature launch the .NET 10 build.
- Arm64 builds select .NET 11 because the .NET 11 Arm64 minimum hardware baseline is unchanged.
- Unknown architectures or incomplete CPUID information select .NET 10 (conservative fallback).
- The launcher itself targets .NET 10 and is published self-contained, so it can inspect the CPU before starting either application runtime.

The x86-64-v2 check requires SSE3, SSSE3, CX16, SSE4.1, SSE4.2, POPCNT and LAHF/SAHF. It reads CPUID features exposed to the process, so virtual-machine CPU masking is respected.

## Packaging layout

```text
glosa[.exe]                         # self-contained .NET 10 launcher
runtime/
  net10.0/
    glosa[.exe]                     # self-contained Glosa .NET 10 build
    ...
  net11.0/
    glosa[.exe]                     # self-contained Glosa .NET 11 build
    ...
```

The launcher forwards command-line arguments and preserves the working directory. On macOS and Linux it replaces itself with the selected application using execv, keeping the bundle/process identity attached to the GUI app; on Windows it starts the selected application and waits for its exit. `--print-runtime` prints the selected target without starting the GUI. Setting `GLOSA_FORCE_NET10=1` forces the fallback path for testing; it cannot force .NET 11 on an unsupported CPU.

## Verification checklist

- [ ] All projects restore and build for net10.0 and net11.0.
- [ ] Unit tests pass for both target frameworks.
- [ ] Windows package contains launcher and both app runtimes; dependency verification passes.
- [ ] macOS package contains launcher and both app runtimes; dependency verification passes.
- [ ] Linux package contains launcher and both app runtimes; dependency verification passes.
- [ ] CI confirms automatic .NET 11 selection on its supported runners.
- [ ] CI confirms forced .NET 10 fallback through `GLOSA_FORCE_NET10=1`.
- [ ] Actual GUI startup and MIDI playback work with both runtimes.
- [ ] A physical x64 machine without x86-64-v2 selects .NET 10 and starts successfully.
- [ ] macOS app-bundle behavior (Dock, file-open events and activation) is checked with the launcher/child-process arrangement.

No build, test, startup, playback or old-CPU compatibility result is claimed until the corresponding check has passed.

## Notes

The fallback protects x64 CPUs that do not meet .NET 11's JIT baseline. It does not make unsupported operating systems supported, and it does not guarantee that every third-party native plugin or driver works with both runtimes.
