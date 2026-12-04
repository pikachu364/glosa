# .NET 11 migration test

## Scope

- Base branch: `chore/update-third-party-notices`
- Test branch: `test/dotnet-11`
- Avalonia packages are kept at `12.2.1`; this branch isolates the .NET target/runtime change.
- No changes are made to `main` or the base branch.

## Changes made

- Changed all nine project target frameworks from `net10.0` to `net11.0`:
  - Glosa.App
  - Glosa.Core
  - Glosa.Midi
  - Glosa.Midi.Windows
  - Glosa.Midi.MacOS
  - Glosa.Midi.Linux
  - Glosa.Midi.Brack
  - Glosa.Cli
  - Glosa.Tests
- Changed CI and Release workflow SDK selection from `10.0.x` to `11.0.x`.
- No `global.json` exists on the base branch, so no pinned SDK version needed changing.
- No NuGet package versions were changed.

## Initial assessment

.NET 11 is generally available (released 2026-11-10), not a preview. It is an STS release supported through 2028-11-14. .NET 10 remains an LTS release, also supported through 2028-11-14.

The project is a multi-platform Avalonia desktop application with Windows, macOS and Linux MIDI backends. The existing CI matrix already builds and tests on all three operating systems, so it is the primary compatibility gate.

## Important compatibility risk

.NET 11 raises the minimum x86/x64 JIT CPU baseline from x86-64-v1 to x86-64-v2. CPUs missing CX16, POPCNT, SSE3, SSSE3, SSE4.1 or SSE4.2 will not run the .NET 11 runtime. ReadyToRun images for Windows and Linux target x86-64-v3, which can cause fallback to JIT on supported CPUs that do not meet that higher R2R target. This must be considered against Glosa's supported hardware, not just CI runner results.

Apple Silicon minimum requirements are unchanged. Linux Arm64 minimum requirements are unchanged; Windows Arm64 minimum requirements are unchanged, although ReadyToRun behavior differs.

## Verification status

- [x] Test branch created from `chore/update-third-party-notices`
- [x] All project target frameworks changed to `net11.0`
- [x] CI SDK selection changed to `11.0.x`
- [x] Release SDK selection changed to `11.0.x`
- [ ] GitHub Actions CI completed successfully on Windows, macOS and Linux
- [ ] Unit tests passed
- [ ] Release publish/package checks passed
- [ ] Actual app startup and MIDI playback checked on each available platform
- [ ] x64 hardware compatibility assessed, especially older CPUs

No successful build, test, publish, startup or playback result is claimed by this document until the corresponding checks have completed.

## Official references

- [.NET 11 announcement](https://devblogs.microsoft.com/dotnet/announcing-dotnet-11/)
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)
- [.NET 11 breaking changes](https://learn.microsoft.com/en-us/dotnet/core/compatibility/11)
- [Minimum hardware requirements updated](https://learn.microsoft.com/en-us/dotnet/core/compatibility/jit/11/minimum-hardware-requirements)
