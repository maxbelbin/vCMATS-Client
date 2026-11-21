# Interface reference

There is no public description of the real CMATS controller interface (see
the note at the end). The closest thing available is CoFrance, the French
vACC's EuroScope plugin, which reproduces the look and behaviour of modern
Thales systems. This page records what vCMATS can and cannot take from it,
and how far the client has got.

## What CoFrance is

| | CoFrance (v1) | CoFrance v2 |
| --- | --- | --- |
| Repository | [vaccfr/CoFrance](https://github.com/vaccfr/CoFrance), archived | [vaccfr/CoFrance-v2](https://github.com/vaccfr/CoFrance-v2) |
| Source code | C++, about 3,000 lines | Not published; a compiled `CoFrance.dll` |
| Licence | GPL v3 | None stated |
| Documentation | None | A 46-page user manual |
| Also in the repository | — | Configuration files, maps, fonts, sounds |

Its manual says it was "inspired by real ATM systems such as those from
Thales Group" and is not affiliated with Thales.

## What can be used

**The manual, as a description of behaviour.** How a tag is arranged, what
each field does when clicked, what the menus offer, how coordination is
shown, which tools and lists exist. vCMATS implements that behaviour in its
own code. The checklist below follows the manual's structure.

## What cannot be used

- **The plugin itself.** It is a Windows library that EuroScope loads. It
  draws on EuroScope's radar screen and gets its traffic, flight plans and
  network connection from EuroScope. It cannot run on its own, and not on
  Linux or macOS at all.
- **The v2 code.** It is not published.
- **The v1 code.** It is GPL v3, so reusing or translating it would require
  vCMATS to be released under the GPL as well. It is also small, old, and
  written entirely against EuroScope's interfaces, so there is little to gain.
- **The v2 configuration, maps, fonts and sounds.** The repository states no
  licence, which means no permission to copy them. vCMATS takes its maps and
  colours from the vatSys profile it is given instead.

The French vACC is the party to ask if any of this should change.

## What a standalone client has to supply itself

EuroScope gives a plugin all of the following. vCMATS has to build each one.

| Need | State in vCMATS |
| --- | --- |
| Maps, sectors, positions, colours | Done: read from a vatSys profile |
| A picture of the traffic | Partly: VATSIM's public data feed, read-only, about every 15 seconds |
| A connection to the network as a controller | Not started. Needs the `vCMATS-Network` library and VATSIM's approval of the client |
| Flight plans that can be edited, clearances, ownership shared with other controllers | Not started; depends on the network connection |
| Routes turned into points on the map | Not started. Navigation data is out of scope for now; only what the profile defines is used |
| Voice | Not started |

Until the network connection exists, vCMATS is a display, not a controlling
client. "Assume" in the callsign menu is local to the client and tells nobody.

## Progress against the reference

Section numbers are those of the CoFrance v2 manual.

| Reference | Feature | State |
| --- | --- | --- |
| 3.1 | Tag expands when pointed at | Done |
| 3.1 | `@` before the callsign of a flight with no flight plan | Done |
| 3.1 | Seen / not seen | Not started |
| 3.2.1 | Speed vectors with selectable length | Done |
| 3.2.1 | Altitude, group and terminal-area filters, quick look | Not started. Aircraft on the ground are left off air displays |
| 3.2.2 | History dots with selectable number | Done |
| 3.2.2 | Radar menu, find, views, inset windows | Not started |
| 3.2.2 | Tag anti-overlap | Not started |
| 3.3 | Callsign menu: assume, de-assume | Done, local only |
| 3.3 | Transfer, release, skip, point, hold, lost, sequence | Not started; need the network |
| 3.4 | Track menu: individual vector, track ring, flight leg | Not started |
| 3.5.1 | Tag: speed and type, callsign, level with climb or descent arrow and filed level, destination | Done |
| 3.5.1 | Tag: cleared level, waypoint, heading, exit level and point, next sector | Not started; need clearances and route processing |
| 3.5.2–3.5.14 | Popups to assign level, speed, heading, direct, hold, runway and so on | Not started |
| 3.5.15 | CPDLC | Not started |
| 3.5.16 | Extended tag | Partly: departure, destination, flight rules, squawk, heading, vertical rate |
| 3.6 | Coordination | Not started |
| 3.7 | Flight leg, bearing and distance, separation tool, range rings | Not started |
| 3.9–3.10 | Alerts: STCA, conflict detection, intrusion | Not started |
| 3.13 | Lists: sector, holding, departure and others | Not started |
| 3.14 | Maps on and off | Done |

Track colours come from the vatSys profile: `Jurisdiction` for flights you
have assumed, `Announced` for flights in your airspace, `NonJurisdiction`
for the rest. "Your airspace" is the volumes of the sectors the selected
position lists.

## Traffic source

Traffic comes from VATSIM's public data feed. The client looks up the feed's
address in the network's status document, fetches it no more often than every
15 seconds, and reads only callsign, position, altitude, speed, heading,
squawk and flight plan. Names and member numbers in the feed are never read.
**Live traffic** in the toolbar turns it off.

The feed is enough to develop the display against real traffic. It is not a
substitute for a network connection: it says nothing about who controls a
flight or what they have cleared it to do.

## About the real system

Airservices has published what CMATS will do, in outline, and nothing about
how its screens look or behave. The system is not in service until late 2027
at the earliest. vCMATS therefore models a modern Thales-style interface in
general, not CMATS itself, and should not claim otherwise.
