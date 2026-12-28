# Changelog

## 1.33.1

- **Your own sounds**: pick an mp3, cut out the part you like (up to 30 seconds, with a preview), and it is in every menu where a sound can be picked. They follow the Master and System Sounds volume of the game. `/spotter sounds` has all of them.
- Chat words: "Custom..." in the menu of a word's sound makes one from a file, and a right-click on the word changes how loud it is.
- Chat words: the channels have a button with their name, and everything else is under "Options". New in there: "Ping on my own messages" and "Ping for every match", for a word that is in one message more than once.
- Player search: right-click a name or a folder to give it a sound of its own. "Silence folder" keeps everybody in it quiet until you turn it off again.
- Player search: Ctrl-click selects more than one name, and a right-click then gives all of them a sound, moves them to a folder or deletes them.
- Player search: a right-click on somebody near you opens the menu now, which has everything a click can do. Shift-right-click still does what the options say.
- Player search: names in a folder can be dragged to the last place of the one above. They always ended up one too high.
- Player search: when somebody was near you last is in their line now, and not only in the tooltip. It stays there when a search does not find them.
- Clicks: "Open adventurer plate" can be picked for a click on somebody.
- Fixed: the newest version of a supported plugin that is not a sync plugin had no speaker in the list anymore.

## 1.31.0

- Easter eggs: small, harmless surprises for certain characters. "Disable easter eggs" at the bottom of the options turns them off.
- Player search: hover over a name to see when and where they were near you last. Only the last time, never saved, and gone when you log out.

## 1.29.6

- People you have twice: when they turn off the sync plugin you keep them in, they are resumed in the other one after 8 seconds instead of 30. This matters most when both of you use this option, since only one of you has the pause.
- People you have twice: turning that plugin off yourself resumes everybody after 5 seconds now, also those who came near less than a minute ago.

## 1.29.5

- People you have twice: they are also resumed in the other sync plugin when you pause them in the one you keep them in, for example because that one is slow. Resume them there, and they are paused in the other one again. To hide somebody, pause them in both. Whoever your limits paused or you blocked is not resumed.
- People you have twice: when they are no pair anymore in the sync plugin you keep them in, for example because you turned off ZoneSync, left a syncshell or disconnected the whole plugin, they are resumed in the other one after 5 seconds instead of 30.
- Somebody you resume yourself in that moment is not left alone for good anymore, but paused again when you have them twice again.
- `/spotter log` uses the window of the folder that is open already, instead of opening another one each time.

## 1.29.1

- People you have twice: whoever is paired with you in both PlayerSync and Lightless can be paused in one of them by itself as soon as they come near, so their mods are not downloaded and loaded twice. You pick which one stays, and they are resumed when that one does not have them anymore. Off until you turn it on in the options.
- People who are synced through a plugin Spotter does not know are counted at the top too, in yellow. That one cannot be connected or disconnected there.

## 1.28.4

- The plugin list only shows the main commands. The others still work, and the README has all of them.

## 1.28.3

- Fixed: Spotter had no icon in the list of installed plugins.

## 1.28.2

- Chat words: another example in the text about "Whole words only".

## 1.28.1

- The plugin list has a link to Spotter on GitHub.

## 1.28.0

- Mute sounds from beyond your sync plugins: whoever you hear through a supported plugin that is not a sync plugin gets the green speaker too and counts for "By sound". A click on that speaker mutes them in that plugin, for you only. Whoever is muted keeps a crossed out speaker, and a click on that lets you hear them again.

## 1.27.0

- Player search: a right-click on a folder opens a menu. "Search folder" is "Check everyone" for that folder only, and the folder can be renamed, moved and deleted there. The names of a deleted folder stay in the list.
- The eye is in the middle of its square, and so are the profile, warning and folder icons.

## 1.26.1

- "/tell them" puts the cursor into the chat, so you can type right away.
- The log says when somebody who targeted you does again a moment later, and what happened to them in between.

## 1.26.0

- Clicks on somebody can start a /tell: "/tell them" in the options, under "Clicks". It opens the chat with their name and sends nothing by itself.
- A cross in the search field of the main window clears it.

## 1.25.1

- No black line around the icon and word of a button while the mouse is on it.

## 1.25.0

- "Small icons at the bottom" in the options: the buttons there are as small as those at the top and have no words. Spotter can also be made less high than before.
- All buttons follow the same colors: grey is off, violet is on, and white is the one the mouse is on.

## 1.24.4

- All windows of Spotter are hidden in group pose and come back after it, not only "Targeting you". A command like `/spotter` still shows its window there.

## 1.24.3

- The pause and menu buttons of PlayerSync and Lightless are about as wide as they are high, so there is more room for the names.

## 1.24.2

- The buttons at the bottom have the same room between their words, however long those are.

## 1.24.1

- No lines in the main window anymore, only a bit of room between the parts. "Buttons and lines" in the options is called "Button color" now.

## 1.24.0

- A calmer main window: no boxes around the buttons until the mouse is on them, also for the pause and menu buttons of PlayerSync and Lightless. What is on is violet.
- The sync plugins, the list buttons and the sorting are in one line, with a wide search field under it. The mouse on a sync plugin shows its name. When there are too many for one line, they get their own.

## 1.23.0

- The dot on who targets you has a button at the bottom and a window of its own, or `/spotter dot`. A right-click on the button turns it on and off.
- The color of the buttons and lines can be picked in the options, under the color of Spotter. It is a bit darker from the start now.
- The sorting is at the right end of its line, behind the buttons.

## 1.22.0

- Your sync plugins are at the top of Spotter (PlayerSync, Lightless Sync, Snowcloak, Laci Synchroni): how many of their pairs are around you, and a click connects or disconnects one. A right-click opens its window.
- Other plugins from the server info bar can be added there, under "Sync plugins" in the options.
- What is about the list (lock, other players, NPCs) is next to the sorting now. The buttons at the bottom are bigger and have a name.
- Lines between the parts of the window, and the version in its title.
- The dot on who targets you has a part of its own in the options.

## 1.21.2

- "By last sound" is called "By sound" now, so it fits in the menu.

## 1.21.1

- The speaker is right next to the number or time, also when that is short.

## 1.21.0

- Chat words are not colored in the game's chat bubbles anymore. "Color in chat bubbles", in the menu with the chat channels, brings that back.

## 1.20.2

- The speaker next to the numbers looks like the one of PlayerSync.

## 1.20.1

- Chat words: the colors are picked in a square like everywhere else in Spotter, instead of a wheel.

## 1.20.0

- New sorting "By last sound": whoever plays a modded sound right now is at the top, then by how long ago it was. For PlayerSync and Lightless pairs.
- A speaker is left of the number while sorting by VRAM, triangles or the last sound, for modded sounds of the last 5 minutes. The numbers stay in line.
- Chat words: a button in the bottom right corner picks the chat channels, instead of the color wheel there. A new word looks like the one before it again.

## 1.19.2

- Chat words: a color wheel in the bottom right corner, for new words or for all of them at once. The colors of single words have the wheel too.

## 1.19.1

- The command for the chat words is `/spotter chat` now, instead of `/spotter words`.

## 1.19.0

- Chat words: pick words to notice in the chat, each with its own color and sound. A new button at the bottom opens their window, or `/spotter words`. "Whole words only" leaves out longer words, and "Glow" puts the color around the word instead.

## 1.18.6

- "Every time" really is every time now, without a limit for one person.
- "Wait for the same person" can be set to 1 second and up, in steps of 1 second until 10.

## 1.18.5

- No break anymore between the sounds of different people who target you. One person still sets it off once per second at most.

## 1.18.4

- When different people target you, there is only 1 second between two sounds instead of 2.

## 1.18.3

- On "Every time", there is only 1 second between two sounds instead of 2.

## 1.18.2

- Fixed: with "Wait for the same person" on "Every time", the sound played again and again while somebody kept targeting you.

## 1.18.1

- The small icons of Lightless pairs are hidden too while the numbers of VRAM or triangles are shown.

## 1.18.0

- Options: how long the same person does not set off the sound again after they stopped targeting you, up to 5 minutes. It was always 30 seconds, and still is until you change it.
- While you sort by VRAM or triangles with the numbers shown, PlayerSync's small icons before the pause button are hidden, so the numbers line up.

## 1.17.2

- The green speaker of PlayerSync moves next to the pause button when there is no other icon between them, so there is no gap.

## 1.17.1

- The number you sort by is brighter, and its color can be picked in the options.
- Whoever is over a warning threshold has a yellow number instead of the sign, so there is more room for the name. Mouse over it to see why.

## 1.17.0

- Options: pick what a click, right-click, shift-click and shift-right-click on somebody does: keep the arrow on them, target them, or nothing. It counts for all of Spotter's windows.
- While you sort by VRAM or triangles, the number is behind the names. It can be turned off in the options.
- Player search: a right-click no longer edits a name. Remove it and add it again instead.

## 1.16.2

- Player search: when the arrow is kept on somebody, only their eye lights up, like in the main list.
- "Check everyone" does not light up anymore when you press Shift while typing, for example in the chat.

## 1.16.1

- Player search: "New folder" is a small button with a folder in the bottom right corner.

## 1.16.0

- Player search: whoever is near you is at the top of their folder, the closest first, and goes back to their place a few seconds after they left. Nothing moves while the mouse is on the list.

## 1.15.1

- Player search: checking one name is faster, when they are found and until the next one can be checked. "Check everyone" is as before.

## 1.15.0

- Player search: folders. "New folder" at the bottom right makes one, names can be dragged in and out, and a click opens or closes it. A right-click renames or moves it. Removing one keeps the names in it.
- Player search: dragging a name to the top or bottom of the list scrolls it.
- Fixed: pairs were yellow, as if they had another sync plugin, for a moment after a zone change.

## 1.14.4

- Player search: after Enter you can type the next name right away. Enter in the empty field lets go of it.

## 1.14.0

- Player search: when several of your names are together, that is one sound instead of one for each.
- After a quick lookup the magnifier becomes an X that closes the game's search window.
- Auto-paused: the heads are at the left of their columns, with the little arrow behind the word.

## 1.13.1

- The yellow sign says "Over your warning threshold" instead of "Over your limits", which sounded like the auto-pause.

## 1.13.0

- Player search: who is found online now shows with the map they are in. A tick next to "Check everyone" turns that off. Names that are too long are cut off, and the tooltip has all of it.
- Looking up a name that you typed leaves the game's search window open, to see more there.
- The answers no longer say which world you are on, and are forgotten when you travel to another one.

## 1.12.1

- Player search: a looked up name only comes with a home world when that is not the world you are on.

## 1.12.0

- Player search: while you type a name, the button that adds your target becomes a magnifier. It looks up whether they are online without adding them to the list.

## 1.11.0

- The list can be sorted by triangles, and the options have ticks for which ways to sort are in the menu.
- Auto-paused: click Name, VRAM or Triangles to sort by it, and again to turn that round.
- No sound from the player search anymore for somebody who is already near you when Spotter is loaded again.

## 1.10.1

- The game's search window closes by itself once Spotter has its answer, unless it was open before.

## 1.10.0

- Fixed: nobody from PlayerSync showed as auto-paused, because the released 1.15.6.4 keeps the reason in another place than the code that was read for it. Resume works with that version too now.
- Player search: names are written the way the game does ("MIo RA" becomes "Mio Ra"), a right-click edits one, and dragging moves it. No sound anymore for somebody who is already near you when you add them.
- `/psearch` opens the player search.
- "Targeting you" is hidden in group pose and comes back after it.

## 1.9.0

- Player search: a button behind each name asks the game whether they are online on the world you are on. It uses the game's own `/search` with their first or last name, and finds the right person in the results.
- "Check everyone" does that once for the whole list, one after the other. It needs Shift.

## 1.8.0

- Player search (the binoculars at the bottom, or `/spotter search`): add names, for one home world or any. When one of them comes near you, Spotter plays a sound and their name gets a color you pick, in the list and in the game. Off in PvP.
- The buttons at the bottom can be dragged to another place. The options have a button that puts them back.

## 1.7.0

- "Auto-paused" also has who Lightless paused because of your limits. Resume puts them on Lightless's whitelist.
- People who were paused right when they came near you are recognized now, if they came online after Spotter was loaded or were online then.

## 1.6.0

- New window "Auto-paused" (the pause button at the bottom, or `/spotter paused`): who around you PlayerSync paused because of your limits, with their VRAM and triangles. Resume puts them on PlayerSync's whitelist and syncs with them again.

## 1.5.2

- The names in the game lose their color while a pair is paused: by you, by them, or automatically because of your limits.

## 1.5.1

- Opening Spotter or its options from Dalamud's plugin list works in the main menu too.

## 1.5.0

- Spotter and "Targeting you" each have their own option to fade when not in use, and their own slider for how far.
- Everything is hidden in the main menu and comes back once you are in the game with a character.

## 1.4.0

- Pick what Spotter shows in the server info bar: the eye, or any symbol of the game's font. The game draws those itself, so they go under its windows like the rest of the bar.

## 1.3.3

- The eye and the dots go up to the frame of the game's windows at the top and at the sides.

## 1.3.2

- The eye in the server info bar and the dots are not cut off a bit above the game's windows anymore.

## 1.3.1

- No empty brackets anymore on people without a title or free company tag.

## 1.3.0

- Options for the colored names in the game: whether friends and party members keep the game's color, and whether free company tags and titles are colored too.

## 1.2.1

- Friends and the people in your party or alliance keep the name color the game gives them.

## 1.2.0

- The names above your pairs can have the color of their sync plugin in the game too. One checkbox for each plugin, behind its color in the options.

## 1.1.3

- `/spotter log` first writes how things are and how fast Spotter draws, so it does not have to be closed for that.

## 1.1.2

- A new icon: a cat that peeks up at the arrow.

## 1.1.1

- Who targeted you is still known after Spotter was built or loaded again, until the game is closed.
- The dot also shows on somebody who logged out and in again since they first targeted you.

## 1.1.0

- Option "Not on top while "Targeting you" is open": who targets you does not also go to the top of Spotter then.
- The log says more: windows, sync plugins, changed settings, and how many people are around. Never who.

## 1.0.0

- The first version of Spotter.
- A log file for each session, opened with `/spotter log`.
