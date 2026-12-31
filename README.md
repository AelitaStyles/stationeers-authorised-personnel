# Authorised Personnel

Access control, security gear, restraints, contraband scanners, area claims, and trader progression for *Stationeers*.

## Features

- **MkII Access Cards (`00-0000`):** 2-digit Issuer + 4-digit Badge, procedural barcode, cosmetic paint, optional day expiry (`WorldManager.DaysPast`; expired cards fail silently). IC10 reads `Setting` (ID) and `Mode` (expiry day).
- **Wildcard Locks:** Separate Admin and User 6-character masks (`04-****`, `04-12**`, `04-1201`) on access-capable devices. Users operate; Admins edit or clear locks. Unlocked devices accept vanilla colour cards.
- **Security Printer:** Set ID, expiry, and auto-increment via Shift+Interact or IC10 (`Setting` / `Mode`). Feed an existing MkII card into a powered printer to re-encode without ingots. Prints armour, weapons, handcuffs, scanners, and claim gear.
- **ID Cracker:** `AdvancedTablet` + IC10 + `Cartridge (ID Cracker)` + off-hand `Cracking Card`. Write probe IDs to `d4`/`d5` `Setting`; read `db` `Setting` (`0` none, `1` User, `2` Admin), `Ratio` (matched ID), `Mode` (cloned ID). Scans held badges to clone/write.
- **Weapons & Restraints:**
  - `Security Baton`: Unpowered toolbelt melee baton (3 hits to incapacitate).
  - `Taser` & `Taser Cartridge`: Battery-powered 12 m stun weapon, 5-shot cartridge, 2.5 s charge, rear LCD. Ignites flammable gas, shorts in water, drains Droid batteries.
  - `Security Pistol` & `Pistol Magazine (18rd)`: Semi-auto sidearm. Grazing metal ricochets, glass/pipe/tank/suit damage, atmospheric ignition, low/zero-G recoil.
  - `Handcuffs`: Toolbelt restraints. Timed cuff drops held items, slows movement, and locks inventory/jump/jetpack. Empty hand escorts/releases; hold Right-Click to frisk (auto-confiscates contraband to floor or held container, lists credentials/licensed items/tools; small stashed items carry a concealment chance defeated by Security Scanners); Shift+Interact uncuffs; 1 to 5 min slip-out timer.
- **Security Scanner & Checkpoints:** Wall-mounted `Security Scanner` (25 W idle / 1000 W scanning, 8 s sweep) checks all carried slots and containers in the cell ahead. Per-scanner 6-bit filter (`Ratio` 0..63: `1` Firearms, `2` Stun/Restraints, `4` Explosives, `8` Hacking/Firmware, `16` Music/Media, `32` Other) via `Circuitboard (Security Scanner Monitor)` or IC10. Pair with `Circuitboard (Security Scanner Control)` or `Kit (Security Scanner Controller)` (Split/Compact wall chips) to interlock Entry/Exit doors.
- **Marine & Security Armour:** Moves Marine Uniform, Helmet, and Body Armour to the Security Printer; renames green pieces to `(Green)`; adds `Marine Helmet (Black)`, `Marine Armor (Black)`, `Security Helmet`, and `Security Armor`; updates female Marine Uniform texture.
- **Area Claims & Room Subclaims:** Place 3+ `Claim Flag` markers (max 30 m apart, with live distance lines; assign Claim ID via Labeller) and run `Motherboard (Claim)` in a Computer linked to a powered `Satellite Dish` aimed at the geostationary `ODA Relay`. Superlinear (`area^1.5`) upkeep; overlapping perimeters cannot activate. Blocks outsider construction, dismantling, mining (`HorizontalQuarry`, `RobotMining`), weapons, player explosives, imported canister bursts, and ID Cracking while leaving doors, devices, weather, and machinery damage open. Four-tab terminal (`Status`, `Members`, `Rooms`, `Relations`) covering live perimeter map and setup, explicit rosters with Admin registration toggle, sealed `Room` leases (`m³`, MkII tenant mask, preset expiry, per-room `Allow Merge`), **Derelict** salvage, mutual **Contested** mode (prep delay, minimum duration lock, ceasefire wind-down), and admin **Server Claims** (`0 W`, no dish, uncontestable, never derelict).
- **Traders:**
  - `CHAC Security` (small pad): Sells `Security Licence` (€15,000), licensed gear, armour, scanners, explosives, and Verified Security Printer Firmware. Carrying the licence is required for all other purchases.
  - `Unregistered Vessel` (small pad): Marked-up gear, hacking tools, music machines, and Bootleg Security Printer Firmware. Merges stock and `ContrabandFirmwareDisk` state with `CozyLiving`.

## Config (`AuthorisedPersonnel.cfg`)

Under `[Progression]` (all `true` by default):

- `RestrictSecurityPrinterToFirmware`: Hides `Kit (Security Printer)` on Autolathes until flashed with Verified or Bootleg firmware; stocks kits and disks on traders.
- `RestrictExplosivesToSecurity`: Moves Mining Charge, Demolition Charge, and Remote Detonator from Tool Manufactory to Security Printer and traders.
- `RestrictMusicMachinesToContraband`: Hides vanilla music machines and sound cartridges on Electronics Printers until flashed with `Contraband Firmware Disk`; stocks them on Unregistered Vessel.

Under `[Claims]`:

- `GracePeriodSeconds` (`600`): Active grace window after power or ODA Relay loss.
- `MaxFlagSpacingMeters` (`30`): Max metres between adjacent Claim Flags.
- `PowerMultiplier` (`1`): Multiplier for claim upkeep power (`0` disables upkeep).
- `InactivityExpiryDays` (`14`): Server-uptime days without member activity before Derelict (`0` disables).
- `PortableCanisterPolicy` (`BlockImportedOutsider`): `BlockImportedOutsider`, `BlockAllOutsider`, or `AllowAll` for portable canister bursts in peaceful claims.
- `ContestPrepSeconds` (`120`): Preparation delay after accepting a contest challenge before protection drops (`0` disables).
- `ContestMinDurationSeconds` (`300`): Minimum live contest seconds before either side may request a ceasefire (`0` disables).
- `ContestCeasefireDelaySeconds` (`120`): Wind-down delay after requesting a ceasefire before protection restores (`0` disables).

Admin console (`claim`, host / dedicated server / `serverrun`): `claim list | info <id> | server <id> [on|off] | derelict <id> | dissolve <id>`.

## Integrations

- **Delightful Diegetics:** Diegetic Access Controller MkII strip, door access checks, checkpoint door panels, inline Security Printer encoder, Labeller claim picker, and firmware upload overlays.
- **Cozy Living:** Shared `Unregistered Vessel` stock, contraband entertainment scanner detection, and unified `ContrabandFirmwareDisk` Electronics Printer unlock state.
- **Modular Consoles Reloaded:** `StructureConsoleCardReader` outputs non-expired MkII ID on `Setting` and expiry day on `Mode` (`0` if expired).
- **More Large Consoles:** Responsive `1x2` and `2x1` layouts for Scanner Monitor and Scanner Control boards.
- **Signage:** Shared per-claim full-banner artwork on Claim Flags via `Shift+Labeller` (icon + text, icon only, or picture only; no arrows).
- **`ContrabandApi` & `AreaClaimApi`:** Public reflection-friendly APIs for third-party contraband rules, claim queries, and automated room subclaim rentals.

## Build

```bash
./build.sh
```

## Licence

[MIT License](LICENSE).
