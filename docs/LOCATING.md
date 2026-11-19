# How the player data was located (and how to redo it after a patch)

Everything here is **read-only**. Nothing is ever written to the game.

## 0. Where the data lives

FM27 is a Unity game, but the C# side (`GameAssembly.dll`, IL2CPP) only holds the UI. The game
database (people, clubs, nations) belongs to SI's native C++ engine in
`fm_Data\Plugins\x86_64\game_plugin.dll` (~390 MB). So IL2CPP tools (Il2CppDumper etc.) are not
what we need here. We need tools that understand **native C++ objects**.

`game_plugin.dll` is protected: its PE sections have scrambled names and there is a ~300 MB
writable+executable section. That's why we do **not** use code signatures (AOB patterns in machine
code). We find the data through **RTTI class names** and **heap objects** instead.

## 1. Find a player's strings

1. Pick a player whose exact name you know (e.g. one in your squad).
2. `FM27YouthRadar find-string "Bundgaard"`: lists every copy of the name in memory.
   In FM27 names are UTF-8 strings stored as `[int32 byte length][bytes]`.
3. (Cheat Engine alternative: *Memory Scan Options → Value type: String*, untick *UTF-16*,
   search the surname.)

## 2. Find what points to the string

Objects hold *pointers* to strings, so look for 8-byte values equal to the string's address
(the address of the length field).

* Tool: `find-ptr 0x<address> 0x10`
* Cheat Engine: *Add address → right click → "Find out what accesses this address"* / pointer scan.

Around such a pointer you will see several more name pointers (first name, surname, full name)
and, a few bytes later, the UID (Filip Bundgaard: `2000018980` = `0x7735DE24`).

## 3. Identify the object type with RTTI

Every C++ object with virtual functions starts with a **vtable pointer** into `game_plugin.dll`.
MSVC stores the class name next to the vtable:

```
vtable[-1]  -> CompleteObjectLocator { sig=1, offset, cdOffset, rvaTypeDescriptor, rvaClassDesc, rvaSelf }
TypeDescriptor + 0x10 -> ".?AVACTUAL_PLAYER@db@@"     (= class db::ACTUAL_PLAYER)
```

`dump 0x<object>` marks pointers into `game_plugin.dll`. Following the first one this way gave
`db::ACTUAL_PLAYER`. (ReClass.NET shows the same thing automatically: *RTTI* column.)

Useful classes found:

| RTTI name | objects in the test save | meaning |
|---|---|---|
| `.?AVACTUAL_PLAYER@db@@` | ~90,000 | every player |
| `.?AVCLUB@db@@` | ~47,000 | clubs |
| `.?AVNATION@db@@` | 251 | nations |
| `.?AVTEAM@db@@` | | first team / B team / U19 of a club |
| `.?AVMATCH_PLAYER@simatch@@` | few hundred | match-engine copies, **not** the database |

`rtti db::ACTUAL_PLAYER` finds the vtable and counts the objects. That's the **"player list"**:
every heap object that starts with that vtable value. The tool finds them with one parallel scan
of the heap (about 1 s for ~8 GB).

## 4. Map the fields

Offsets are measured from the object start (where the vtable pointer is). How each was confirmed:

| Field | Offset | How it was confirmed |
|---|---|---|
| CA / PA | `0x264` / `0x266` (int16) | Over all 89,781 players: the only pair always in 1..200 with CA ≤ PA for 100.00 %; averages 79 / 103 |
| UID | `0x294` (int32) | equals the UID in the name records |
| full / first / second / common name | `0x2C8` / `0x2D8` / `0x2E0` / `0x2E8` | decoded strings; first/second/common go through a shared *name entry* (`entry+0 -> string`) |
| nationality | `0x2F0` -> `db::NATION` | 100 % of objects point to a NATION object |
| date of birth | `0x310` day-of-year, `0x312` year | year in 1950..2026 for 100 %; day 1 = 1 January, checked against real birthdays (Messi 175/1987 = 24 June, Haaland, Mbappé, Yamal) |
| current club | `0x130` -> `db::TEAM`, `team+0x30` -> `db::CLUB` | checked against Saka → Arsenal, Kane → Bayern, Messi → Inter Miami, Haaland → Man City |
| previous club | `0x390` -> `db::CLUB` | Kane → Tottenham, Van Dijk → Southampton (looked like "club" at first, but it isn't) |
| market value | `0x234` (int32, base currency) | best correlation with CA among large int fields; checked in game: Filip 2,986,251 × 8.70 = "26 mio. kr.", Ambæk 26.4M × 8.70 = "230 mio. kr."; 300,000,000 = "Ikke til salg" (Messi) |
| currency | `nation+0x100` -> `db::CURRENCY_RECORD`: name `+0x18`, symbol `+0x30`, rate `+0x38` (float) | Danish Krone, "kr.", 8.70 |
| female flag | byte `0x2A1`, bit `0x10` | set for all 143 women found by the women's-name flag (name entry `+0x12` = `06`), 0 of 3,000 men; 145 in the whole save. Not to be confused with `team+0x0A`, which marks youth teams (age limit at `team+0x2C`) |
| object size | `0x3C8` | the same fields repeat every 0x3C8 bytes (objects are packed) |
| nation name / code | `nation+0x18` / `nation+0x28` | "Danmark" / "DEN" |
| club name / nation | `club+0xC0` / `club+0xD8` | "Randers FC" / → Danmark |

Statistical method (what the `probe` analyses did): read N objects, then for each offset check the
value range, how often it holds, and relations to other fields (CA ≤ PA, year ranges, pointer
targets by RTTI class). A guess is accepted only if it holds for (almost) every object **and**
matches a few players you can check in the game.

## 5. The in-game date

Ages need the current in-game date, stored as `(int16 day-of-year, int16 year)`. It is not a
global variable in `game_plugin.dll`; it lives on the heap. Find it like a Cheat Engine
"exact value → next scan" search:

```
FM27YouthRadar calibrate-date 2028-03-22     (the date FM shows)
... press Continue in FM until the date changes ...
FM27YouthRadar calibrate-date 2028-03-23     (the new date)
```

The first run found ~24,000 matches, and after one day ~1,350 were left. The tool then groups the
survivors by the RTTI class that owns them. One class, `TRANSFER_MANAGER`, has exactly **one**
object in the game, and its field at `+0x7F4` followed the date. That became:

```
"signatures": { "rtti.gameDate": ".?AVTRANSFER_MANAGER@@" }
"offsets":    { "game.dateOffset": "0x7F4" }
```

The reader finds that object in the same heap scan as the players, so no address is stored.
Pitfall: with multiple inheritance an object can contain extra vtables. The owner search uses the
RTTI "offset" field to get back to the real object start (the first guess was `+0x7DC`, measured
from a secondary vtable 0x18 bytes into the object).

## 6. After a game patch

1. `info`: a new Steam build has no profile. Paste the printed block into `config/offsets.json`.
2. Copy `module`, `signatures` and `offsets` from the previous profile into the new one.
3. `scan`: if the layout changed, the sanity checks (CA/PA range, birth date, nation pointer)
   stop the scan with a "layout does not match" message instead of showing garbage.
4. If the RTTI names are found but checks fail, redo steps 1–4 for the moved fields.
   Usually only a few offsets shift. The `stats`-style check (a field always in 1..200 etc.) finds
   them again quickly.
5. Redo `calibrate-date` (the date's address changes with every build).
