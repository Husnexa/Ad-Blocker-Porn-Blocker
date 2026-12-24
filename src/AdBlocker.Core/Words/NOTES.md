# How to write a language

One file per language, `<code>.txt`, UTF-8 without BOM, one `key = text` per line, the same keys in the same order as `en.txt`. Check it with `python scripts/check_words.py <code>`.

- Translate the meaning, as a native speaker would say it to a friend: short, plain, polite. No word-for-word English. Use the terms Windows and Chrome themselves use in that language (tab, extension, page, settings).
- The app is a small ghost that eats adverts: `sleeping`, `hungry`, `yum`, `eaten` speak about the ghost; `off_below` and `off_above` are the ghost speaking of itself.
- `{0}`, `{1}` and names in braces such as `{allow}` stay exactly as they are. A name in braces is replaced by the text of that key, so it must read well as the name of a button or page (use the quotation marks of the language around it if that reads better).
- Chrome, Edge, YouTube, Reddit, GitHub, Windows, VPN, PC (or the usual word), example.com and (18+) stay.
- `yum`: {0} is the number of adverts eaten today. Choose words that are right for every number, also 1 and 5. The same for `in_all` and `popup_note` ("{app} stopped pop-up tabs: {0}").
- `bp_line`: {0} is a site name, {1} is one of the full sentences `bp_advert`, `bp_adult`, `bp_own`.
- `left_alone`, `always_allowed`, `always_blocked`: small remarks under the name of a site.
- Buttons, kept short (at most about 18 characters): update, allow, leave, block, undo, check, open_app, popup_open, light, dark, and the page names home, blocked, sites, options, guide.
- `leave` = the app does not touch the pages of this site. `block` = nobody on this PC can open it.
- `windows` = follow the setting of Windows; stays "Windows".
- `gone`: the background part (service) of the app does not run.
