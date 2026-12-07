# vCMATS requirements and implementation roadmap

Build an original cross-platform vCMATS interface around the controller workflows built into vatSys. Start with a useful Australian radar workspace, then build flight-data and coordination workflows against synthetic traffic before integrating approved VATSIM sessions.

Public Eurocat and TAAATS material informs track and flight-data behaviour. Airservices describes OneSKY as the programme delivering the integrated Civil Military Air Traffic Management System (CMATS). Record CMATS interface details as provisional until a source supports the specific claim. The Airservices FOI draft is maintained separately. [Airservices OneSKY overview](https://www.airservicesaustralia.com/about-us/innovation-and-technology/onesky/) · [ANAO OneSKY audit](https://www.anao.gov.au/work/performance-audit/management-of-the-onesky-contract)

## Starting point

The fork has a .NET 10 and Avalonia client with position selection, map layers, public-feed traffic, expandable tags, speed vectors, history trails and local track assumption. It reads a user's existing vatSys profile, including maps, colours, airports and runway ends, fixes, airways, volumes, sectors, positions, restricted areas and radars. Aircraft position relative to the selected sector helps classify tracks in the display. Shared ownership and operational flight-data updates need an approved network session. [Client overview](../README.md) · [Dataset coverage](vatsys-datasets.md)

Build on the existing `Dataset`, `ITrafficSource`, `TrackStore` and radar layers. Keep routes, flight data and track-state rules in Core. Use Avalonia for the original displays and controls, and `vCMATS-Network` for controller sessions and voice integration. [Network project](https://github.com/vCMATS/vCMATS-Network)

## Implementation sequence

| Priority | Built-in workflow | Acceptance criteria |
| --- | --- | --- |
| 1. Radar workspace | Profile and control-position selection, map layers, pan and zoom, bearing and range, range rings, find, altitude filters, quick look, vectors and history. Add a deterministic offline traffic scenario through `ITrafficSource`. | Open a user-supplied Australia profile and choose an en-route or Cairns approach position. With the public feed off, find a track, measure range and bearing, toggle maps and verify that the active filters and traffic source are visible. |
| 2. Flight data and strips | Use a flight data record (FDR) for flight state, filed and amended route, cleared level, departure and arrival information and controller notes. Resolve fixes and airways from the profile and make unresolved route segments visible. Link radar selection, flight details and strips. | Replay a departure from preactive through activation, track association and jurisdiction. Select it from either the strip or the radar and open the same record. Verify that plan data, local clearances and reported aircraft state are distinguishable. |
| 3. Coordination and VATSIM sessions | Model assume, release, and handoff proposal, acceptance, rejection and completion. Verify development access, client approval and the supported controller protocol with VATSIM, and intended deployment with VATPAC. Integrate approved authentication, observer and controller sign-on, text and supported flight-data updates through `vCMATS-Network`. | An offline two-seat test covers ownership transitions, stale reports, reconnect and disconnection. In an environment authorised by VATSIM, check that the relevant handoff and flight-data changes reach both seats and that read-only modes cannot send controller actions. |
| 4. Voice and position workflows | Integrate AFV under the applicable access terms. Add audio device setup, PTT, primary frequency, transmit/receive status and controller coordination. Add DEL/GND/TWR strips and ground display, APP/DEP runway and SID/STAR options, and ATIS composition and publishing where supported. | Exercise voice, frequency changes, disconnection and reconnect in an approved environment. Complete a representative clearance and departure, an arrival and a controlled ground movement, with the correct maps, traffic and flight information for the position. |
| 5. Advanced simulation tools and distribution | Add route and closest-approach probes, conflict and route-deviation indications, weather and additional workspace tools. Scope datalink against supported capabilities. Finish packaged releases, settings persistence and installation guidance. | Use deterministic scenarios to show when each tool activates, ages out or lacks enough data. Verify install, profile selection, settings and the first scenario on the supported operating systems. |

The built-in vatSys documentation covers profile and position setup, radar tools, track labels, linked strips and flight plans, and VSCS. Its flight thread documents the sequence from preactive flight data through clearance, departure and handoff. Use that sequence to design the first offline controller scenario. [vatSys quick start](https://virtualairtrafficsystem.com/docs/quickstart/) · [Tools](https://virtualairtrafficsystem.com/docs/tools/) · [Flight thread](https://virtualairtrafficsystem.com/docs/flightthread/) · [Strips](https://virtualairtrafficsystem.com/docs/strips/) · [VSCS](https://virtualairtrafficsystem.com/docs/vscs/)

## Working modes

| Mode | Data and available actions | Status |
| --- | --- | --- |
| Offline practice | Synthetic position reports and flight plans. Local records and coordination between simulated seats. | First delivery target. |
| Public traffic display | VATSIM's public position and flight-plan feed. Inspection and clearly labelled local display actions. | Baseline works. Improve status and freshness feedback. |
| Network observer | An approved observer session through `vCMATS-Network`, with access limited to observer capabilities. | Depends on the supported protocol and VATSIM development access. |
| Network controller | An approved controller session with shared operations and voice within the capabilities of the network and position. | Depends on successful integration, VATSIM approval and VATPAC support for local operation. |

VATSIM publishes approved software for network use. VATPAC's controller guide identifies vatSys as its supported controller client, and its coordination guidance describes the built-in voice hotline workflow. Confirm both organisations' current requirements before scheduling shared tests or describing vCMATS as a supported controller client. [VATSIM approved software](https://vatsim.net/docs/policy/approved-software/) · [VATPAC controller guide](https://vatpac.org/controllers/guides/how-to-observe-using-vatSys) · [VATPAC coordination guide](https://vatpac.org/controllers/guides/coordination-guide)

## Functional references

| Reference | Design requirement supported by the source |
| --- | --- |
| [Airservices TAAATS ADS-B guide](https://www.airservicesaustralia.com/wp-content/uploads/UAP_Flight_Ops_Info_Package_V4.0.pdf#page=14) | Keep the source of a track distinct from its ownership and flight-plan status. Show source provenance only when the active input supplies it. |
| [ATSB Eurocat 200 investigation 199502038](https://www.atsb.gov.au/investigations/199502038) | Treat a proposed handoff, an accepted handoff and an ageing track as distinct states with identifiable cues. The report describes an earlier Eurocat installation. |
| [ATSB TAAATS investigation AO-2012-132](https://www.atsb.gov.au/investigations/ao-2012-132) | Keep route, flight-record state, altitude filters and jurisdiction distinct. Make the effect of a filter or state transition apparent when it changes traffic visibility. |
| [vatSys tracks](https://virtualairtrafficsystem.com/docs/tracks/) · [Flight data records](https://virtualairtrafficsystem.com/docs/fdr/) | Build the simulated track and FDR lifecycle so the display can show position, reported altitude, ownership, estimates and clearances according to available data. |

Design vCMATS's own layout, symbols and interactions around those functional requirements. Treat legacy colours, timing and screen layout as evidence specific to their historical implementation. Record a public or released source for each claim about the real CMATS interface. Review rights before reusing documentation, screenshots, software or visual assets. [Airservices FOI](https://www.airservicesaustralia.com/about-us/freedom-of-information/) · [OAIC FOI guidelines](https://www.oaic.gov.au/freedom-of-information/freedom-of-information-guidance-for-government-agencies/foi-guidelines/part-3-processing-and-deciding-on-requests-foi-access)

## Data and verification

- Read existing user-supplied vatSys profiles and use synthetic fixtures for tests in the repository. Check publisher terms before adding profile downloads or distributing third-party datasets or assets. Record the AIRAC and profile revision in Australia integration tests. [Dataset maintainer notes](dataset-maintainers.md) · [VATPAC Australia profile](https://github.com/vatSys/australia-dataset)
- Keep reported aircraft position, filed intent and controller state independently testable. Test feed staleness, unexpected disconnects, unresolved route points, changes of jurisdiction and incomplete plan data with deterministic inputs.
- Verify the radar controls and flight data with the existing Core and headless UI suites and the opt-in Australia profile tests. Exercise approved protocol and voice operations using the approved test environment. [Build and test instructions](../README.md) · [Published profile tests](vatsys-datasets.md#testing-against-a-real-profile)
