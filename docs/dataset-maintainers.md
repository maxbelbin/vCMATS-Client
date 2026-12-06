# Notes for dataset maintainers

vCMATS does not have a dataset format of its own. It reads the vatSys profile
a division already publishes, unchanged, so nobody has to learn a new format
or maintain a second copy.

This page is for the people who maintain those profiles, and for anyone adding
data to this repository. The reader itself, the exact format rules it follows
and the list of what is not read yet are in
[vatsys-datasets.md](vatsys-datasets.md).

## For dataset maintainers

- Keep publishing your vatSys profile as you do today. vCMATS reads
  `Profile.xml`, `Airspace.xml`, `Colours.xml`, `Maps/`, `Volumes.xml`,
  `Sectors.xml`, `Positions.xml`, `RestrictedAreas.xml` and `Radars.xml`.
- The client lists anything it could not read under "Dataset notes": a
  malformed coordinate, a point name that is not defined, a position that
  refers to a map that does not exist. These are usually faults vatSys skips
  without saying so.
- vatSys plugins in a profile's `Plugins` folder do not run in vCMATS.

## Do not copy published datasets here

A division's dataset belongs to the division. The VATPAC Australia dataset,
for one, is published without a licence. Link to datasets; do not commit them
to this repository or any other in the vCMATS organisation without the
publisher's written permission.

The tests use an invented profile under `tests/vCMATS.Client.Tests/Fixtures/`
for this reason. CI checks the reader against the published Australia dataset
by fetching it, reading it and throwing it away; it is never stored.

## If supplementary data is added later

vCMATS has no data of its own yet. If it ever needs something a vatSys profile
has no place for, it goes in a `data/` folder at the root of this repository.
Anything there is read on Windows, Linux and macOS, so:

- File and folder names are lower-case, with hyphens instead of spaces.
  Linux treats `YMML.json` and `ymml.json` as different files and the others
  usually do not.
- Text files are UTF-8 without a byte order mark and use LF line endings.
  `.gitattributes` enforces the line endings.
- Numbers use a full stop as the decimal separator.
- No absolute paths and no drive letters.

`tools/check-names.sh` enforces the naming rules under `data/`, and checks
every file in the repository for names that clash by letter case or that
Windows does not allow. It runs on every push and pull request.
