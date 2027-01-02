# OKB Folder Layout

This folder hosts the OpenKneeboard (OKB Out) pluginweb dashboard resources.

- `OKB.html` - main shell that links CSS and JS assets
- `css/OKB.css` - extracted OKB styles
- `js/okb-01-core.js` - core state/constants/preferences
- `js/okb-02-data-map.js` - data shaping + map payload helpers
- `js/okb-03-flightplan.js` - flight-plan and timeline logic
- `js/okb-04-samap.js` - SA map rendering and overlays
- `js/okb-05-bootstrap.js` - render loop, event wiring, bootstrap
- `assets/OKB-SamThreatRanges.json` - SAM threat ranges source data
- `assets/OKB-LsoCoachingRules.json` - generated LSO coaching rule data
- `js/okb-lso-coaching-rules.js` - lazy LSO rule asset loader
- `docs/OKBHelpDoc.html` - OKB help documentation source
- `docs/OKB-SamThreatRanges-Reference.md` - SAM reference notes
- `OKB-OUT-PROPRIETARY-LICENSE.md` - OKB asset/license notice

## LSO coaching rule asset

From the repository root, run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Generate-LsoCoachingRules.ps1` after editing the two `VAICOM\WIP Temp\VAICOM_LSO_*.csv` files. Add `-Check` to validate the inputs and verify that the generated asset is current without writing it. Section separators have an `=== area ===` title, `FALSE` and otherwise empty cells; they may appear before the header or between entries and are not exported. Pattern separators may omit one empty cell, as in the current CSV. The generator rejects invalid headers, rule row shapes, IDs, rule keys, stage combinations, severities, and booleans. It exports Pending and disabled rules, but the debrief uses only enabled rules. US, FTP, FTD and PIO are matched as literal codes only; their real DCS and AIRBOSS notation and availability remain unverified.

The JSON root contains `feedback` and `patterns` arrays, with original CSV column names. `Severity` is numeric, `Enabled` is boolean, and all other fields (including zero-padded `ID`) are strings. Empty optional fields remain empty strings. The asset and loader are embedded in VAICOM.dll and served under `/okb/assets/` and `/okb/js/`; Light uses the same VAICOM.dll. Rebuild VAICOM after regenerating the asset so the embedded resources are refreshed, then rebuild Light when preparing its distribution.

Consumers can call `window.OkbLsoCoachingRules.load()` for a cached Promise of the data. `getState()` returns `{ status, data, error }` with status `idle`, `loading`, `ready`, or `error`. Failures reject the Promise and a subsequent `load()` retries; no request is made until `load()` is called. This loader does not perform coaching or filter by review status.
