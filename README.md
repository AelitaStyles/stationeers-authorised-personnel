# Bureaucracy

MkII ID Access Cards, dual-code wildcard security locks, card expiry, and tablet hacking rigs for *Stationeers*.

## Features

- **MkII Access Cards (`00-0000`):** 2-digit Issuer + 4-digit Badge with a procedural barcode printed on the card and an optional in-game day expiry (`WorldManager.DaysPast`) that fails silently when lapsed.
- **Dual Admin & User Wildcard Locks:** Lock doors, lockers, and access-capable devices with separate Admin and User masks (`04-****`, `04-12**`, `04-1201`). Users can operate the device; only Admins can modify or clear the lock.
- **Security Printer Configuration & Re-encoding:** Configure Issuer, Badge, and expiry on the Security Printer (via UI modal or IC10 logic), and feed existing MkII cards back into the printer to re-encode them without spending fresh ingots.
- **Advanced Tablet Hacking Rig:** Combine an `AdvancedTablet` (with an IC10 chip), a `CrackingCartridge`, and a `CrackingCard` in your off-hand to brute-force MkII locks or clone held badges.
- **Optional Integrations:** Integrates with `DelightfulDiegetics` (extending its diegetic Access Controller screen) and `ModularConsoleReloaded` (exposing MkII card IDs on `StructureConsoleCardReader`).

## Building

```bash
./build.sh
```

## Licence

[MIT License](LICENSE).
