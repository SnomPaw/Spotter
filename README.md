> **Disclaimer:** Spotter was coded exclusively by Claude Opus 5.6, an AI model from Anthropic.

<div align="center">
  <img src="Spotter/images/icon.png" alt="Spotter" width="128" />

  <h1>Spotter</h1>

  <p><strong>See who is around you, and who targets you.</strong></p>
</div>

A Dalamud plugin for Final Fantasy XIV.

- **Find people**: a list of everyone around you, and the focus target arrow above whoever you look for, with one click.
- **All your sync pairs in one list**: PlayerSync, Lightless Sync, Snowcloak and Laci Synchroni. For PlayerSync and Lightless you can sort by VRAM, triangles or who last played a modded sound, and pause people right there.
- **Pause people you have twice**: whoever is paired with you in both PlayerSync and Lightless is paused in one of them, so their mods do not load twice. Off until you turn it on.
- **Get pinged in chat**: pick words, like your name, and hear a sound when somebody says one. Your own mp3s work too.
- **See who targets you**, now and before.

Also in there: a player search that tells you when somebody you look for comes near, a list of who was auto-paused, and colored names above your pairs.

## Installing

1. Open `/xlsettings` in the game and go to the "Experimental" tab.
2. Paste this link into an empty line under "Custom Plugin Repositories", click the plus, and save:

   ```
   https://github.com/SnomPaw/Spotter/releases/latest/download/repo.json
   ```
3. Look for Spotter in `/xlplugins` and install it. Updates show up there too.

## Commands

`/spotter` opens the list, and everything else can be reached from there.

<details>
<summary>All commands</summary>

| Command | What it does |
|---|---|
| `/spotter` | Opens Spotter, unfolds it when it is minimized, or brings it to the front |
| `/spotter target` or `/spotter ptom` | The same for the window with who targeted you |
| `/spotter paused` | Who around you was auto-paused |
| `/psearch` or `/spotter search` | The names you look for |
| `/spotter chat` | The words to notice in the chat |
| `/spotter sounds` | Your own sounds from files |
| `/spotter dot` | The dot in the world on who targets you |
| `/spotter options` | The options |
| `/spotter log` | The log file, for when something does not work |

</details>

## License

[MIT](LICENSE)
