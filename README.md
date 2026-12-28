> **Disclaimer:** Spotter was coded exclusively by Claude Opus 5.6, an AI model from Anthropic.

<div align="center">
  <img src="Spotter/images/icon.png" alt="Spotter" width="128" />

  <h1>Spotter</h1>

  <p><strong>See who is around you, and who targets you.</strong></p>
</div>

A Dalamud plugin for Final Fantasy XIV.

- **A list of everyone around you**, colored by the sync plugin you are paired through (PlayerSync, Lightless Sync, Snowcloak, Laci Synchroni). Sort it by name, distance, category, profile, VRAM, triangles or who last played a modded sound (with the numbers, if you like), search it, or lock it so it holds still.
- **Your sync plugins at a glance**: how many pairs of each are around you, and one click to connect or disconnect. People who are synced through a plugin Spotter does not know are counted there too. Others from the server info bar can be added in the options.
- **An arrow above whoever you look for**: hover the eye in front of a name, or click it to keep the arrow there. Shift-click targets them. Which click does what can be changed in the options, for example to open their adventurer plate.
- **Who targets you**: they glow at the top of the list, get a dot in the world, and a small window remembers who did before. It can play a sound too.
- **For PlayerSync and Lightless pairs**: the plugin's own buttons (menu, pause, permissions), how heavy their mods are, and a warning when they are over the warning thresholds you set there. For PlayerSync also their profile.
- **Auto-paused people**: who around you PlayerSync or Lightless paused because of your limits, how heavy they are, and one click to whitelist and resume them.
- **People you have twice**: whoever is paired with you in both PlayerSync and Lightless can be paused in one of them by itself as soon as they come near, so their mods are not downloaded and loaded twice. You pick which one stays, and they are resumed when that one does not have them anymore or you pause them there. Off until you turn it on in the options.
- **Player search**: names you look for, from one world or any. You hear a sound when one of them comes near, and their name gets a color you pick. A button asks the game's own player search whether they are online on your world, also for a name that is not in the list. Folders keep names together (right-click one to search, rename, move or delete it), and whoever is near you is at the top of theirs. Right-click a name or a folder to give it a sound of its own, or to silence the folder. Ctrl-click selects more than one name. Under a name you see when and where they were near you last, also when a search does not find them. Only the last time, never saved, and gone when you log out.
- **Chat words**: words you pick, like your name, are colored in the chat, and you hear a sound when somebody else says one. Each has its own color and sound, and a right-click changes how loud it is. You pick the channels, and whether your own messages count too.
- **Your own sounds**: pick an mp3, cut out the part you like (up to 30 seconds, with a preview), and it is in every menu where a sound can be picked ("Custom..." in there makes a new one). They follow the Master and System Sounds volume of the game.
- **Mute sounds from beyond your sync plugins**: the speaker in the list also shows whom you hear through a supported plugin that is not a sync plugin, and a click on it mutes them there.
- **Colored names in the game**: the names above your pairs can have the color of their sync plugin, one checkbox for each.
- **An eye in the server info bar**, or another symbol you pick, that opens Spotter; a right-click opens who targeted you.
- **Easter eggs**: small, harmless surprises for certain characters. "Disable easter eggs" at the bottom of the options turns them off.

## Commands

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

## Installing

1. Open `/xlsettings` in the game and go to the "Experimental" tab.
2. Paste this link into an empty line under "Custom Plugin Repositories", click the plus, and save:

   ```
   https://github.com/SnomPaw/Spotter/releases/latest/download/repo.json
   ```
3. Look for Spotter in `/xlplugins` and install it. Updates show up there too.

## License

[MIT](LICENSE)
