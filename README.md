# KR-44 Revenant

A single-seat PALA heavy fighter for **Nuclear Option 0.35**, inspired by the MiG 1.44 demonstrator. The Revenant pairs a broad delta wing and forward canards with twin afterburning engines. Carry missiles in the ventral bay and use the four wing stations for additional stores.

[Download KR-44 Revenant v1.2.0](https://github.com/XBarni999/KR-44-Revenant/releases/tag/v1.2.0)

## Version 1.2.0 · Blender renders

![KR-44 in PALA Original](docs/screenshots/KR44-Surface.png)

**Blue-grey instrument panel and side consoles**

![Day cockpit](docs/screenshots/Service-Day.png)

**Navigation lights on**

![Night cockpit](docs/screenshots/Service-Night.png)

**30 mm cannon fairing**

![Cannon](docs/screenshots/KR44-Cannon.png)

## Earlier studio views

![Front three-quarter render of the KR-44 Revenant showing its canards and intake](docs/screenshots/kr44-studio-front.jpg)

![Rear three-quarter render of the KR-44 Revenant showing its delta wings and twin exhausts](docs/screenshots/kr44-studio-rear.jpg)

*Studio renders of the KR-44 model with the beta paint maps.*


## In-game screenshots from earlier builds

**Exterior on the flight line**

![KR-44 Revenant on the flight line in Nuclear Option](docs/screenshots/kr44-flight-line.png)

**Cockpit and tactical display**

![KR-44 Revenant cockpit with its HUD and tactical display active](docs/screenshots/kr44-cockpit.png)

*Captured during development before the beta paint update.*


## What you can fly

- A separate fighter with a custom airframe, cockpit, PALA markings and a 31-part damage display
- Three selectable liveries, four cockpit displays, animated controls, landing gear, ventral doors and variable exhaust nozzles
- Twin volumetric afterburners with a warm plume and a cooling glow
- A 30 mm GSh-30-1 cannon, a twin ventral rack and four wing stations for stock weapons and optional Aryx stores
- Exposed internal framing, detachable engines and progressive breakup with weapons that disappear when their mounts break away

## Installation

1. Use Nuclear Option 0.35 with BepInEx 5.4.23.6 and Blueprinter 2.2.2. For extra weapon options, install Aryx Weaponry Expansion separately.
2. Close the game and extract [KR44-Revenant-v1.2.0.zip](https://github.com/XBarni999/KR-44-Revenant/releases/download/v1.2.0/KR44-Revenant-v1.2.0.zip) into the game folder alongside NuclearOption.exe. Replace the previous copy of `BepInEx/plugins/Phantasm.KR44/Phantasm.KR44.dll` if upgrading.
3. Start a single-player Free Flight mission at a base that offers the KR-67. Select **KR-44 Revenant**. Missions with a fixed aircraft roster may require a roster update.

## Flight and compatibility

The KR-44 uses the KR-67 flight systems with its own pitch and roll tuning. AI presets cover interception, patrol and point defence. The optional mixed patrol preset requires Aryx. More external stores add weight, so allow extra room to accelerate after a tight turn.

Structural breakup is a visual layer over the game's native damage model. The latest exhaust and store visibility changes still need flight feedback. AI combat and multiplayer compatibility are unverified.

Please [open an issue](https://github.com/XBarni999/KR-44-Revenant/issues) with a screenshot, mission, loadout, reproduction steps and relevant lines from BepInEx/LogOutput.log.

Community aircraft mod by Phantasm. AI tools assisted with modeling, materials and code.

