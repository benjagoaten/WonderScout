# Translations

The app's texts are written in Danish in the code (`L.T("...")`, `{l:T '...'}`); the Danish text is the key.

- `keys.json`: every key, in a fixed order (new keys are added at the end, so the numbers never change).
- `<code>.txt`: one line per translation, `number|text` (the number is the key's place in keys.json).
  A missing line falls back to English, then to Danish.
- `extract.py src keys_new.json`: lists every key used in the code (to find new ones).
- `build.py tools/i18n src/FM27YouthRadar.App/i18n`: checks the `{0}` placeholders and writes the JSON files the app loads.
