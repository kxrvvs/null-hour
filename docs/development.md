# Development and distribution

## Prerequisites

Use a 64-bit Windows 10 or Windows 11 machine with .NET Framework 4.8 and Windows PowerShell. A Git client is useful for source control. Visual Studio, NuGet, the modern .NET SDK, Python, npm and an internet connection are not required for the regular build or test workflow. Python is optional if regenerating the icon.

The build and tests use the framework compiler at `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`. The directory name is the .NET Framework 4.x runtime location. Assembly references are resolved from that framework installation, including the WPF assembly directory.

## Repository layout

```text
null-hour/
  Program.cs               Application entry point and WPF controller
  TimerEngine.cs           Independent timing and persisted state
  ThemeCatalog.cs          Color palettes
  DesktopIntegration.cs    Windows integration helpers
  InstanceCoordinator.cs   Single-instance handoff
  MainWindow.xaml          WPF UI and styles
  app.manifest             Application manifest
  assets/
    null-hour.ico          Application icon
  installer/
    NullHour.iss           Per-user Windows installer
  tools/
    generate_icon.py       Optional icon generator
    Get-InnoSetup.ps1      Verified portable installer compiler
    ProjectVersion.ps1     Version validation
  tests/
    TimerTests.cs          Timing and serialization tests
    InstanceTests.cs       Process handoff and migration tests
    ModeSelectorTests.ps1  WPF dropdown tests
    InlineEditorTests.cs   Editing, interaction and layout tests
  docs/                    User and engineering documentation
    screenshots/           Rendered screenshots used in README
  build.ps1                Compiler invocation
  build-installer.ps1      Installer and portable release packaging
  VERSION                  Release version
  test.ps1                 Test runner
  Start NullHour.cmd       On-demand build and launcher
  README.md                Repository overview
  CONTRIBUTING.md          Contribution workflow
  TODO.md                  Project backlog and change history
  .gitignore               Generated and local development files
```

The actual folder name can differ. `null-hour` is a filesystem-friendly form of the display name.

## Build

Run the build from the repository root.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

`build.ps1` creates `bin/`, invokes the installed C# compiler with `/target:winexe`, `/platform:x64` and `/optimize+`, embeds `MainWindow.xaml`, and supplies the icon and Windows manifest. It stamps the executable with the version in `VERSION`. Use `-OutputDirectory` to choose another output folder. The build uses these standard assembly references.

```text
System.dll
System.Core.dll
System.Runtime.Serialization.dll
System.Drawing.dll
System.Windows.Forms.dll
WindowsBase.dll
PresentationCore.dll
PresentationFramework.dll
System.Xaml.dll
```

The output is `bin/NullHour.exe`. The executable uses the installed Windows .NET Framework assemblies and contains its own XAML and icon. A rebuild from an unchanged source tree requires only the source and checked-in assets. The build script performs no signing or installer packaging.

Choose the command for a normal or minimized startup.

```powershell
.\bin\NullHour.exe
.\bin\NullHour.exe --startup
```

The second command is the minimized launch form consumed by Windows startup. Both forms use the instance coordinator to request a handoff from an existing copy. When manually rebuilding, quit the existing app via its tray menu first so the compiler can overwrite the executable. Launching with `Start NullHour.cmd` invokes the build only if the executable is missing.

Builds targeting the same output directory are serialized across processes. Builds targeting different directories can run independently.

If the framework compiler cannot be found, confirm the required .NET Framework installation. Build errors stop the script before a success message. Keep the error output when reporting a compilation problem.

## Test suite

Run the complete suite in a signed-in Windows desktop session using this command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

No external test framework is installed. `test.ps1` compiles the C# test harnesses into standalone temporary executables, runs the PowerShell selector checks in an STA process, checks their exit codes and deletes temporary executables in `finally` blocks. The desktop tests load the XAML, exercise controls and native window placement, and use isolated temporary state directories under the repository. The instance tests use unique test mutex and event names and a temporary child process. The test runner does not launch the normal application, replace the user's active instance or modify its saved session.

| Suite | Coverage |
| --- | --- |
| `TimerTests.cs` | Timer transitions, formatting and valid limits, preset changes, concurrent service state, stopwatch elapsed time, lap deletion and numbering, alarms, startup page priority, serialization and legacy migration. |
| `InstanceTests.cs` | Cooperative process shutdown, saved-state handoff, legacy state copy and preservation of existing current state. |
| `ModeSelectorTests.ps1` | Borderless selector template, arrow, whole-title click target, selection labels and hiding the currently selected item. |
| `InlineEditorTests.cs` | WPF clock, preset and lap editing, keyboard and drag gestures, alarm controls, double-click actions, live summaries, preferred-mode selection, window sizing, bottom alignment and monitor docking. |
| `ConcurrentBuildTests.ps1` | Two simultaneous builds targeting the same output directory and validation of the resulting executable. |

The suite measures and arranges WPF controls at several window sizes. Native monitor checks use the current desktop's available monitors and taskbars, so an interactive Windows session is best for complete verification. The tests report failures through nonzero exit codes. A passing run's console output includes a count of the timing checks and the WPF editor checks along with the instance and mode-selector summaries.

## UI screenshots

The test runner can also render the interface to PNG using isolated sample data. Specify the optional render directory argument.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1 -RenderDirectory .\bin\screenshots
```

The output includes each mode and inline editor at supported render sizes. Screenshot names such as `mode-0-380.png`, `mode-1-380.png` and `mode-2-380.png` use the mode index followed by the window width. The lap deletion test also renders `lap-delete-380.png` to show the Stopwatch with example lap records. Files in `docs/screenshots/` are selected 380-wide renders from a successful test run and are intentionally included in source control.

When changing the visual design, update these files from a new successful render as needed.

```powershell
Copy-Item -LiteralPath .\bin\screenshots\mode-0-380.png -Destination .\docs\screenshots\timer.png
Copy-Item -LiteralPath .\bin\screenshots\lap-delete-380.png -Destination .\docs\screenshots\stopwatch.png
Copy-Item -LiteralPath .\bin\screenshots\mode-2-380.png -Destination .\docs\screenshots\alarm.png
```

Use test data in documentation screenshots and review each image before sharing. Application state and generated screenshots in `bin/` are excluded from the source repository.

## Icon

The icon already exists under `assets/` and is included in the repository. Its generator is a small Python script using `struct`, `zlib` and `pathlib`. It builds a 32 × 32 pixel design and writes a PNG-backed ICO file. Regenerate it with an installed Python 3 interpreter using this command.

```powershell
python .\tools\generate_icon.py
```

The running tray icon is generated separately by `Desktop.UpdateIcon` from the active clock value. Changing the static icon does not modify that rendering code.

## Packaging locally

Install Inno Setup 6.7.1 or download the pinned portable compiler with the following command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Get-InnoSetup.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-installer.ps1
```

The download is verified against a pinned SHA-256 hash and installed in `.tools/`. To use an existing compiler, pass `-CompilerPath "C:\path\to\ISCC.exe"` to `build-installer.ps1`. Review the [Inno Setup licensing terms](https://jrsoftware.org/inno-setup/) for your use.

The packaging script builds into `bin/package/` and writes the following files to `dist/`.

| File | Purpose |
| --- | --- |
| `NullHour-Setup-<version>-x64.exe` | Per-user installer with Start menu shortcut and uninstaller. |
| `NullHour-<version>-x64.exe` | Portable executable. |
| `SHA256SUMS.txt` | Checksums for both downloads. |

Use `-SkipBuild` to package an existing `bin/package/NullHour.exe` with the matching version. The installer checks for .NET Framework 4.8 or later. It prompts users to quit a running copy before installing or uninstalling, updates an existing null:hour startup path during installation, and removes the matching startup entry on uninstall. Saved sessions in `%LOCALAPPDATA%\NullHour` are retained.

## Publishing a release

From `main`, bump the version before committing a release.

```powershell
.\bump-version.ps1
git add -A
git commit -m "Update"
git push
```

The script increments the patch version. Use `.\bump-version.ps1 -Part minor` or `-Part major` for larger releases. You can also edit `VERSION` directly. If `VERSION` is already updated for the release, skip the first command. Each component must be at most 65534. Review `git status` before staging all changes.

When a push changes `VERSION` on `main`, GitHub runs the tests, builds both downloads, checks installation, upgrade and removal, then creates the matching tag and publishes the release with checksums. A version already assigned to another commit causes the release job to stop. If publication fails, rerun the failed workflow after fixing the problem.

For code changes that should stay unreleased, skip the version bump and use the same Git commands. Pushes to `main` and pull requests still build and upload workflow artifacts. When using a pull request, the release starts when the version change reaches `main`.

## Sharing the repository

Commit the source files, XAML, manifest, original icon and generator, build and test scripts, tests and documentation. `bin/` is deliberately ignored, as are temporary and local development files. The app's live data is outside the cloned repository. Saved sessions, stopwatch exports and backup files should stay out of source control.

Generated `bin/`, `dist/` and `.tools/` files stay outside source control. The release workflow attaches the installer, portable executable and checksums to the GitHub release. The app requires the Windows .NET Framework runtime.

Before sharing a new version, build from a clean source checkout and run the full suite. Check the tray restore behavior, all three independent clocks, notifications, and process handoff in a normal desktop session. If the interface has changed, refresh the documentation screenshots.

The repository owner can select a project license. The generated executables are unsigned.

For a source-level explanation of data contracts, timing behavior and Windows integration, see [architecture](architecture.md).
