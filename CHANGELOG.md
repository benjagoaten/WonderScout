# Changelog

What's new in each version of WonderScout. The newest version is at the top.

## 1.0.3 – 2026-12-24

### Fixed
- **Clicking a player opens the right one.** The list moved a little as the profile opened, so the player next to the one you clicked could open instead. Double-clicks are safe too.
- **Nation names follow the app's language.** They were always shown in the language FM runs in. Searching works with both names and with the code (e.g. DEN).

## 1.0.2 – 2026-12-17

### Fixed
- **Newgen faces from NG_Regens now show up.** WonderScout skipped the faces the NG_Regens face pack (ngregens.org) gives to newgens. Run NG_Regens, then press Reload under Settings → Graphics.

### New
- **"What's new" window:** after an update, WonderScout shows the patch notes of the new version once. You can open them again under Settings → Introduction.
- **Patch notes in your language:** the notes follow the language you use in the app.

## 1.0.1 – 2026-12-17

### Fixed
- **Positions are right again.** The game stores a player's 15 positions in a different order than WonderScout
  assumed, so wingers, wing-backs and central midfielders could show up on the wrong side or in the wrong line
  (e.g. "M (L), WB (R)" for a player who is "M (RC), AM (R)" in FM). Talent scores, filters, training advice and the
  Club page all use the corrected positions.
- Text no longer gets cut off on the **Development and traits** tab of the player profile.

### Changed
- **Training advice now uses FM's own training focuses**, exactly as you pick them in the game
  (Training → Individual Training Focus): e.g. *Ball Control* (First Touch, Dribbling, Technique) or *Aerial*
  (Heading, Bravery). Each tip shows the focus, all the attributes it trains, and highlights the ones he lacks.
  Goalkeepers get the GK focuses.

## 1.0.0 – 2026-12-16

The first release as **WonderScout** (formerly FM27 Help Toolkit / FM27 Youth Radar).

### New
- **10 languages**, switched live: English, Dansk, Español, Português, Deutsch, Français, Italiano, Türkçe, 中文, Русский.
  Values in any currency from the game.
- **Club page:** any club's squads team by team: first team, B/II team, U21, U19.
- **Player profile as a side panel**, with training advice and traits that would make the player more dangerous
  (and ones to avoid).
- **Welcome guide and tour** for new users.
- **Connects by itself:** notices when FM27 starts and scans as soon as your save is loaded.
- **Send feedback** button for bugs and ideas.
- **Themes:** your club's colours by default, or one of the built-in themes.
- "?" explanations for CA, PA, the talent score and club strength. Copy a player's name for FM's search.

### Changed
- A new, compact look: slimmer menu, filters on one line, denser lists, two-column settings.

### Removed
- Transfer targets and the regen theory.
