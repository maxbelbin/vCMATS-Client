# vCMATS-Client

vCMATS is a desktop ATC simulator and VATSIM controller client in development
for Windows, Linux and macOS. The current build opens vatSys profiles and
displays traffic from VATSIM's public feed. The project is building familiar
controller workflows in an original interface.

## Scope

- Air situation display: tracks, labels, maps, range rings, alerts
- Flight data: flight plans, strips or electronic flight lists, coordination
- Controller tools: measuring, conflict probes, handoffs, text and voice comms
- Settings, profiles and window layouts
- Packaging: installer and auto-update

## Not in this repository

- Controller sessions and voice integration are planned through `vCMATS-Network`.
- Airspace and map data. The client reads the vatSys profile a division
  already publishes; see [Datasets](#datasets).
- Anything served over HTTP lives in `vCMATS-API`.

## Stack

| | |
| --- | --- |
| Language and runtime | C# on .NET 10 |
| UI | [Avalonia](https://avaloniaui.net/) 12, which draws the same interface on every platform |
| View models | CommunityToolkit.Mvvm |
| Tests | xUnit v3, with Avalonia's headless platform for UI tests |

## Datasets

vCMATS uses vatSys datasets directly, so divisions keep the format and the
tools they already have. Point the client at a profile folder and it reads
the airspace, maps, colours, sectors, positions, restricted areas and radars
from it without changing anything.

On start-up the client looks for a profile in its own data folder under
`Profiles`, then in `Documents/vatSys Files/Profiles`, which is where vatSys
keeps them on Windows. **Open profile** loads one from anywhere else.

The whole VATPAC Australia dataset loads in about a third of a second.
[docs/vatsys-datasets.md](docs/vatsys-datasets.md) has the detail: what is
read, what is not yet, the format rules, and the open questions.
[docs/dataset-maintainers.md](docs/dataset-maintainers.md) is for the people
who maintain those profiles, and sets the rule that published datasets are
never committed to this repository.

## Traffic and interface

The client shows live traffic from VATSIM's public data feed over the
dataset's maps: track symbols, history dots, speed vectors and tags. Flights
inside the airspace of the selected position are picked out, pointing at a
track expands its tag, and clicking one opens its callsign menu.

The public feed is read-only. Assume and de-assume in the callsign menu are
local display actions. Controller sessions and shared coordination are planned.

The radar workspace draws on built-in vatSys workflows and public descriptions
of Australian Eurocat and TAAATS operations. **Maps** and **Traffic** toggle the
side panels. Search traffic by callsign or filed airport and select a row or
track for the reported and filed flight details. **Bearing & range** measures
between map points or tracks. See the [interface reference](docs/hmi-reference.md)
for public sources and the [roadmap](docs/roadmap.md) for implementation milestones.

## Supported platforms

| Platform | Targets |
| --- | --- |
| Windows 10 and 11 | `win-x64`, `win-arm64` |
| Linux | `linux-x64`, `linux-arm64` |
| macOS | `osx-arm64` (Apple silicon), `osx-x64` (Intel) |

## Windows launcher and setup

Run `vCMATS-Setup-win-x64.exe` on an x64 Windows PC, then open **vCMATS
Launcher** from the Start menu or desktop. Setup installs for the current
user and includes a self-contained copy of the client. The launcher checks
for a newer stable release when it starts. Choose **Install update** when
one is available, or **Launch vCMATS** to use the installed version,
including when the update service is unavailable.

The Windows update channel is the [maxbelbin/vCMATS-Client releases page](https://github.com/maxbelbin/vCMATS-Client/releases).
The launcher checks the Windows ZIP against GitHub's SHA-256 digest before
installing it. It keeps the bundled client and installs updates in separate
version folders. Profiles and user settings live outside the application
folders and are preserved during setup and uninstall.

Building the Windows setup and update ZIP on Linux requires the .NET 10 SDK,
NSIS and `zip`.

```sh
bash tools/installer/build-win-x64.sh 0.1.0
```

The setup and update assets are written to `out/installer`. The
[launcher workflow](.github/workflows/launcher-release.yml) can build test
packages manually. A published stable `vMAJOR.MINOR.PATCH` release in the
fork gets verified Windows assets attached by the workflow.

## Layout

| Path | Contents |
| --- | --- |
| `src/vCMATS.Client/` | The Avalonia application: windows, views, view models, the map display |
| `src/vCMATS.Launcher/` | Windows launcher interface and client update engine |
| `src/vCMATS.Client.Core/` | Platform-neutral logic with no UI dependency |
| `src/vCMATS.Client.Core/Datasets/` | The dataset model, and the vatSys profile reader under `VatSys/` |
| `src/vCMATS.Client.Core/Traffic/` | Tracks, and the reader for VATSIM's public data feed |
| `src/vCMATS.Client.Core/Hmi/` | Interface rules that need no screen, such as what a tag says |
| `tests/vCMATS.Client.Tests/` | Unit tests and headless UI tests, with an invented profile as the fixture |
| `docs/` | Design notes and dataset maintainer notes |
| `tools/check-names.sh` | Fails on file names that do not work on every operating system |
| `.github/workflows/ci.yml` | Build and test on all three operating systems |
| `.github/workflows/names.yml` | Runs the file name check on every push, docs included |

## Build and run

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download), then:

```sh
dotnet run --project src/vCMATS.Client
dotnet test
```

To produce a self-contained build for one target, which needs no .NET install
on the machine that runs it:

```sh
dotnet publish src/vCMATS.Client -c Release -r linux-x64 --self-contained -o out/linux-x64
```

Any target can be published from any operating system.

## Writing code that works everywhere

- Get directories from `AppPaths`. It follows each system's convention:
  `%APPDATA%` and `%LOCALAPPDATA%` on Windows, `~/Library` on macOS, and the
  XDG directories on Linux. Do not build these paths by hand.
- Join paths with `Path.Combine`, never with a literal `\` or `/`.
- Treat file names as case-sensitive. Linux is, and Windows and macOS usually
  are not, so a wrong-case name works on your machine and fails on another.
- Keep operating-system calls out of `vCMATS.Client.Core`. When a feature
  needs one, define an interface in Core and implement it per platform.
- Check `PlatformInfo.Current` rather than calling `OperatingSystem` directly,
  so the supported set stays in one place.
- Do not add a package that only works on one platform without a fallback for
  the others. Audio and global hotkeys are the usual offenders.

## Continuous integration

Every push to `main` and every pull request builds and tests on Windows,
Ubuntu and macOS. Version tags (`v*`) and manual runs also publish
self-contained builds for all six targets as workflow artifacts.

While this repository is private, macOS runners use the Actions minute
allowance ten times faster than Linux, and Windows twice as fast.

## Not done yet

- Connecting to the network as a controller. Traffic is read-only, so there
  are no clearances, no ownership shared with other controllers and no voice.
- Offline scenarios, flight data records, strips and coordination. See the
  [roadmap](docs/roadmap.md).
- Downloading a dataset. A profile has to be on the machine already.
- Installers and automatic updates for Linux and macOS, and native ARM64
  setup for Windows. The launcher's Windows setup and update channel use x64.
- macOS app bundle, code signing and notarisation. Without these, macOS will
  warn before running the build.
- Windows code signing.
- Linux packages (AppImage, deb, Flatpak).
- Application icon.

## Related repositories

| Repository | Purpose |
| --- | --- |
| [vCMATS-Client](https://github.com/vCMATS/vCMATS-Client) | The controller client: situation display, flight data, tools, installer and updater |
| [vCMATS-Network](https://github.com/vCMATS/vCMATS-Network) | VATSIM connectivity: network session, authentication and voice |
| [vCMATS-API](https://github.com/vCMATS/vCMATS-API) | Backend services the client and website talk to |
| [vCMATS-Website](https://github.com/vCMATS/vCMATS-Website) | Public website: landing page, downloads, accounts |
| [vCMATS-Docs](https://github.com/vCMATS/vCMATS-Docs) | User manual and developer documentation |
| [.github](https://github.com/vCMATS/.github) | Organisation profile and shared community files |
