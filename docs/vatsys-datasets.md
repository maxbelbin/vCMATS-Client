# Using vatSys datasets

vCMATS reads vatSys profiles as they are published. A division that already
maintains a vatSys dataset does not have to convert it, learn a second format
or keep two copies in step.

The reader is `VatSysProfileLoader` in `src/vCMATS.Client.Core/Datasets/VatSys`.
It never writes to the profile folder.

## Status

Checked against the VATPAC Australia dataset, AIRAC 2611b
(<https://github.com/vatSys/australia-dataset>):

| | |
| --- | --- |
| Load time | about 0.3 seconds for all 720 maps |
| Read | 9,536 fixes and navaids, 2,607 airports, 817 airways, 720 maps, 306 sectors, 220 volumes, 145 positions, 598 restricted areas, 188 radars, 77 colours |
| Position map references resolved | 719 of 725 |
| Warnings | 9, all of them faults in the data (listed below) |

Every one of the 145 positions paints without error.

Two other profiles, NAT and ATOP Oakland, also load without errors, but they
lean on navigation data that is not part of the profile; see
[Open questions](#open-questions).

## What is read

| File | What vCMATS takes from it |
| --- | --- |
| `Profile.xml` | Name, AIRAC cycle, revision, publish date, update URL, server list |
| `Airspace.xml` | Fixes and navaids, airports with runway ends, airways |
| `Colours.xml` | All colours, including the named custom ones |
| `Maps/**/*.xml` | Maps with their lines, infills, symbols, labels and runways |
| `Volumes.xml` | Boundaries and volumes with their levels |
| `Sectors.xml` | Sectors, callsigns, frequencies, volumes, responsible sectors |
| `Positions.xml` | Positions and groups, type, default centre and range, default maps, sectors |
| `RestrictedAreas.xml` | Areas, levels, line pattern, alerting flag, activation times |
| `Radars.xml` | Sensor name, type, position, elevation, range |

## What is not read yet

Nothing here is a format problem; each is a feature the client does not have yet.

| File or part | Needed for |
| --- | --- |
| `Airspace.xml`: `SystemRunways`, `SIDSTARs` | Route processing, runway assignment |
| `Positions.xml`: strips, CFL levels, controller info, ATIS, manual visibility points | Strip bays, level menus, network sign-on |
| `Labels.xml`, `Strips.xml` | Track label and strip layouts |
| `AlertParameters.xml`, `DefaultJurisdiction.xml`, `SSRAssignment.xml`, `Tracks.xml` | Safety nets, automatic jurisdiction, code allocation |
| `Performance.xml` | Trajectory prediction |
| `ATIS.xml`, `MET.xml`, `CPDLC.xml`, `DEM.xml`, `Misc.xml` | ATIS, weather, datalink, terrain |
| Maps: label borders, labels attached to symbols, infill type and pattern | Finer map detail |
| `Plugins/` | See below |

## Rules the reader follows

These match what vatSys does, so a profile behaves the same in both.

**Coordinates** are ISO 6709 with no separator, in three precisions told apart
by the number of digits before the decimal point:

| Example | Meaning |
| --- | --- |
| `-34.945000+138.526389` | Decimal degrees |
| `-3242.31+15218.90` | Degrees and decimal minutes |
| `-344727.000+1382426.000` | Degrees, minutes and decimal seconds |

**Point references** in maps are slash-separated and may be any of:

| Form | Example |
| --- | --- |
| A coordinate | `-344727.000+1382426.000` |
| A fix, navaid or airport by name | `MAKKA` |
| A navaid with its type (VOR, NDB or TAC), to tell apart two with one name | `CS VOR` |
| A bearing and distance from a point: three digits of degrees **true**, three of nautical miles | `PEA304015`, `ML VOR097015` |
| A stretch of an airway, in either direction | `VALRA.A339.ELBIS` |

When several points share a name, the one nearest the map's `Center` is used.

**Maps** are identified by the folder their file is in plus their `Name`, as in
`Adelaide/ASMGCS_YPAD_RWY`, or by name alone at the top level. Only the
immediate folder counts. One file may hold several maps. `Priority` sets the
drawing order: higher numbers are painted first and 0 ends up on top; a map
with no priority gets 99.

**Lines** take their points from text directly inside `<Line>`, from `<Point>`
children, or both. A line with no `Pattern` uses its map's, and otherwise is
solid. Long legs are drawn as great circles.

**Labels** have a leader line unless `HasLeader` is false. A label with no
`Name` shows the reference it was placed with.

**Colours** come from the map's `Type`, exactly as in vatSys: `System` uses
`PrimaryMap`, `System2` and `Flex` use `SecondaryMap`, the ground types use the
matching `Ground…` colour, and so on. `CustomColourName` overrides the type.

**A position's `DefaultRange`** is the width of the display in nautical miles.

## Where the reader is more forgiving than vatSys

- File names are matched without regard to letter case. Windows and macOS do
  this anyway; Linux does not, so `airspace.xml` for `Airspace.xml` would
  otherwise load on two platforms and fail on the third.
- Map references from positions ignore letter case.
- `Centre` is accepted as well as `Center` on a map.
- Numbers always use a full stop as the decimal separator, whatever the
  regional settings of the machine.
- A fault in one point, map or file is reported and skipped. It never stops
  the rest of the profile loading.

## Faults reported in the Australia dataset

The reader lists these under "Dataset notes" in the client. They are worth
passing to the dataset's maintainers.

| Where | Fault |
| --- | --- |
| `Positions.xml`, YPLM | Uses map `Learmonth/ASMGCS_YPLM_BLD`, which does not exist |
| `Positions.xml`, YBRM | Uses map `Broome/ASMGCS_YBRM_BLD`, which does not exist |
| `Positions.xml`, Brisbane TCU | Uses map `Brisbane/CG_RWY32`, which does not exist |
| `Positions.xml`, three positions | Use map `C_LL_LABELS`, which does not exist |
| `Maps/BAY_NUMBERS.xml` | Coordinate `-272251.70+153071+.97` is malformed |
| `Maps/MILITARY.xml` | Coordinate `--125412.60+1412815.50` is malformed |
| `Maps/CDO.xml` | Point `LEBOD` is not in the profile's `Airspace.xml` |

## Open questions

**How the client gets a profile.** On Windows with vatSys installed, vCMATS
reads the copy vatSys keeps up to date in `Documents/vatSys Files/Profiles`.
It also looks in its own data folder, under `Profiles`. Nothing downloads a
profile yet, which Linux and macOS users will need. `Profile.xml` names the
update server vatSys uses, but fetching from it, or redistributing a dataset,
needs the agreement of whoever publishes it. The Australia dataset repository
carries no licence.

**Points that are not in the profile.** This is the largest gap. When a name
is not in a profile's `Airspace.xml`, vatSys looks it up in a worldwide
navigation database kept in `Documents/vatSys Files/NavData`, in Navigraph's
FSBuild text format. vCMATS does not read that database, so such points are
skipped. How much that matters depends on the profile:

| Profile | Map points given by name that the profile itself does not define |
| --- | --- |
| Australia | 1 |
| NAT (Gander and Shanwick) | about 1,470 |
| ATOP Oakland | about 2,740, because the profile defines no fixes at all |

So the Australia dataset is self-contained, and the other two draw their
coordinate-based maps but lose most named points and airway lines.

The database that ships with vatSys is Navigraph data and its licence forbids
redistributing it, so vCMATS cannot bundle it. The realistic options are to
read the same FSBuild-format folder when the user has one (their vatSys
install, or their own Navigraph subscription), or to build the lookup from an
open source of fixes and navaids. Until one is chosen, profiles other than
Australia are only partly usable.

**Plugins.** The `Plugins` folder holds .NET Framework libraries built against
vatSys's own Windows-only interface. vCMATS cannot load them. Anything a
division depends on a plugin for needs an equivalent in vCMATS.

## Not drawn yet

The map display in the client is a first pass. It does not yet rotate ground
displays by the position's `Rotation`, draw leader lines to labels, draw
centreline tick marks, or draw every symbol shape: stars, hexagons and the
patterned circles appear as plain circles.

## Testing against a real profile

The tests use a small invented profile in
`tests/vCMATS.Client.Tests/Fixtures/TestProfile`, written in the vatSys format
with the irregularities real profiles have. Published datasets are not copied
into this repository.

To run the extra checks against a real one:

```sh
git clone --depth 1 https://github.com/vatSys/australia-dataset.git
VCMATS_VATSYS_PROFILE=/path/to/australia-dataset dotnet test
```

Set `VCMATS_SCREENSHOT_DIR` as well to save what the display painted.
