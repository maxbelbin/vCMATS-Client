# vCMATS-Client

The vCMATS controller client: the desktop application a controller runs to
work a position on the VATSIM network.

## Scope

- Air situation display: tracks, labels, maps, range rings, alerts
- Flight data: flight plans, strips or electronic flight lists, coordination
- Controller tools: measuring, conflict probes, handoffs, text and voice comms
- Settings, profiles and window layouts
- Packaging: installer and auto-update

## Not in this repository

- VATSIM network and voice code lives in `vCMATS-Network` and is consumed
  here as a dependency.
- Airspace and map data lives in `vCMATS-Data` and is loaded at runtime.
- Anything served over HTTP lives in `vCMATS-API`.

## Layout

| Path | Contents |
| --- | --- |
| `src/` | Application source |
| `docs/` | Design notes specific to the client |

## Related repositories

| Repository | Purpose |
| --- | --- |
| [vCMATS-Client](https://github.com/vCMATS/vCMATS-Client) | The controller client: situation display, flight data, tools, installer and updater |
| [vCMATS-Network](https://github.com/vCMATS/vCMATS-Network) | VATSIM connectivity: network session, authentication and voice |
| [vCMATS-Data](https://github.com/vCMATS/vCMATS-Data) | Airspace, sector, position and map datasets the client loads |
| [vCMATS-API](https://github.com/vCMATS/vCMATS-API) | Backend services the client and website talk to |
| [vCMATS-Website](https://github.com/vCMATS/vCMATS-Website) | Public website: landing page, downloads, accounts |
| [vCMATS-Docs](https://github.com/vCMATS/vCMATS-Docs) | User manual and developer documentation |
| [.github](https://github.com/vCMATS/.github) | Organisation profile and shared community files |

## Status

Staged as an empty base. The technology stack, build steps and licence have
not been decided yet; record them here when they are.
