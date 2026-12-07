# Controller interface reference

vCMATS uses its own interface to implement familiar built-in vatSys workflows. Public Australian Eurocat and TAAATS material describes how real displays communicated comparable states and supported coordination. OneSKY is Airservices' programme to introduce the integrated Civil Military Air Traffic Management System. The sources below describe historical systems, research or vatSys. Detailed claims about the CMATS controller interface await documentation specific to CMATS. [Airservices OneSKY overview](https://www.airservicesaustralia.com/about-us/innovation-and-technology/onesky/)

## Public functional references

| Reference | What it documents | Application to vCMATS |
| --- | --- | --- |
| [Airservices history of Australian air traffic services, PDF page 19](https://www.airservicesaustralia.com/wp-content/uploads/PPJ016963-History-of-Air-Traffic-Services-Centenary-Celebrations_D04.pdf#page=19) | Eurocat was the ATC component of the Australian Advanced Air Traffic System (TAAATS). | Use Australian TAAATS material when identifying Eurocat workflows relevant to this project. |
| [Airservices ADS-B Flight Operations Information Package, PDF pages 14–16](https://www.airservicesaustralia.com/wp-content/uploads/UAP_Flight_Ops_Info_Package_V4.0.pdf#page=14) | TAAATS displays radar, ADS-B and predicted positions together and makes the position source visible. The package explains how ADS-B identification can associate a report with the stored flight plan. | Store track provenance and the associated flight record independently. Show only the provenance supplied by a live or synthetic source. |
| [NASA and Airservices In-Trail Procedure simulation study, figure 3](https://ntrs.nasa.gov/api/citations/20120002577/downloads/20120002577.pdf#page=22) | The Melbourne Eurocat-X-based TAAATS simulator presents the air situation display, an auxiliary display for flight information, communications controls and meteorological information. | Keep the radar view central. Make flight information, communications state and weather reachable while the controller keeps traffic in view. |
| [NASA and Airservices simulation study, figures 4–7](https://ntrs.nasa.gov/api/citations/20120002577/downloads/20120002577.pdf#page=23) | The report illustrates distinct symbols for radar, ADS-B, ADS-C and a computed flight-plan position. | Give observed, predicted and stale information distinguishable presentation when the data supports those states. Use original symbols and layout. |
| [ATSB Eurocat 200 investigation 199502038](https://www.atsb.gov.au/investigations/199502038) | The 1995 report describes proposed and accepted handoffs and indications for ageing tracks in an interim radar system. | Make pending handoffs and accepted ownership easy to distinguish on both seats. Surface a track's age independently of its ownership. |
| [ATSB TAAATS investigation AO-2012-132](https://www.atsb.gov.au/investigations/ao-2012-132) | The report describes flight-record amendment, route-adherence alerts, altitude filters, inhibition and jurisdiction transfer during an event. | Make active filters visible. Keep an aircraft's reported state, flight plan, local display state and ownership distinguishable throughout coordination. |
| [ATSB investigation AO-2014-074, figure 6](https://www.atsb.gov.au/investigations/ao-2014-074) | An Airservices display reproduction illustrates route and tag presentation. The report describes a brief route preview on accepting jurisdiction. | Link a track and its route to the associated handoff state. |
| [vatSys Tools](https://virtualairtrafficsystem.com/docs/tools/) · [Tracks](https://virtualairtrafficsystem.com/docs/tracks/) · [Flight Thread](https://virtualairtrafficsystem.com/docs/flightthread/) | Built-in simulation workflows for display, measurement, route and flight-plan tools, track states, activation and handoff. | Implement the underlying controller tasks with the project's own controls and appearance. Test the departure and handoff sequence with repeatable traffic. |

## Progress

| Workflow | Current state |
| --- | --- |
| Opening a control position | Works with an existing vatSys profile. Position selection centres the display, adjusts range and applies profile maps and sector context. |
| Air situation display | Maps, pan, zoom, track symbols, vectors and history dots are available. Configurable filters, quick look and find are planned. |
| Labels | Hover expands the label. Available report and filed data includes callsign, altitude, climb or descent, requested level, speed, aircraft type and destination. The expanded tag adds departure, flight rules, squawk, heading and vertical rate where present. |
| Bearing and Range | Choose **Bearing & range** and click two map points or tracks. The line follows any anchored tracks. The readout uses magnetic bearing when the selected position defines variation, true bearing otherwise, and metres for a ground display or nautical miles elsewhere. Press **Esc** to close it. |
| Flight records | The public feed supplies a read-only plan summary when filed. Route resolution, local flight data records, clearances and selectable strips are planned. |
| Ownership and handoff | The callsign menu can assume and de-assume a track for the local display. Shared ownership and handoff depend on a network session. |
| Traffic and session | **Live traffic** polls VATSIM's public data feed at intervals of at least 15 seconds. A controller session, network observer sign-on and voice are planned. |

Time estimates for track anchors and multiple concurrent lines are still to be added. [vatSys Bearing and Range Line](https://virtualairtrafficsystem.com/docs/tools/#bearing-and-range-line)

For the milestone sequence, working modes and acceptance checks, see the [implementation roadmap](roadmap.md).
