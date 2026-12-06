#!/usr/bin/env bash
# Fails if any tracked file has a name that will not work the same way on
# Windows, Linux and macOS. Run from the repository root.
set -euo pipefail

status=0
files="$(git ls-files)"

report() {
  local title="$1" list="$2"
  if [ -n "$list" ]; then
    echo "$title"
    echo "$list" | sed 's/^/  /'
    status=1
  fi
}

# Linux keeps Maps/YMML.json and maps/ymml.json apart; Windows and macOS
# usually treat them as one file, so one silently overwrites the other.
report "Names that differ only by letter case:" \
  "$(echo "$files" | tr '[:upper:]' '[:lower:]' | sort | uniq -d)"

# Source files follow .NET naming, so the lower-case rule applies only to the
# supplementary data folder. See docs/dataset-maintainers.md.
report "Names under data/ with upper-case letters or spaces (use lower-case and hyphens):" \
  "$(echo "$files" | grep -E '^data/' | grep -E '[A-Z ]' || true)"

report "Names with characters Windows does not allow:" \
  "$(echo "$files" | grep -E '[<>:"|?*\\]' || true)"

report "Names ending in a dot or space:" \
  "$(echo "$files" | grep -E '[. ](/|$)' || true)"

report "Names reserved by Windows:" \
  "$(echo "$files" | grep -i -E '(^|/)(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.[^/]*)?(/|$)' || true)"

if [ "$status" -eq 0 ]; then
  echo "All file names are portable."
fi
exit "$status"
