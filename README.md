# Teleport for Hollow Knight: Silksong

[中文](README_zh.md) | [Download](https://www.nexusmods.com/hollowknightsilksong/mods/33?tab=files) | [Changelog](CHANGELOG.md)

Save your current position and warp back to it, even after restarting the game. Keep frequent destinations in **five quick slots** and save as many other locations as you like in **My locations**.

## Install or update

1. Install BepInEx 5 for Silksong. Start the game once, then quit.
2. Extract the ZIP into `BepInEx\plugins\Mhz-Teleport\` in the game folder. Keep `Teleport.dll`, `Gamesave.wav` and `manbo.wav` together.
3. To update, replace the files in your existing mod folder. Keep only one copy of `Teleport.dll`. Your locations and key bindings carry over automatically. Back up any custom WAV files first.

## Save and return

When you have control of your character, press **F6** or click both sticks together **(L3 + R3)**. Either Ctrl key plus backquote also opens the panel. The game keeps running while the panel is open. Taking damage or changing rooms closes it.

- **Quick slots** — Pick an empty slot and select **Save here**. Choose **Warp** or use its shortcut to return.
- **My locations** — Select **Save location** to add a new entry at the top. Open **Details** to check coordinates, overwrite or delete an entry. **Manage** lets you clear all teleport locations after confirmation.
- **Map** — Only slots 1–5 appear on unlocked maps. The overview shows numbers. The quick map and zoomed map show pins. Nearby numbers group together until you zoom in. Rooms without a separate outline use the game's compass marker. You still warp to the saved coordinates.

Use the mouse, arrow keys or D-pad to navigate. Press Enter to confirm and Esc to go back. Scroll or use Page Up and Page Down to turn pages. The panel uses Chinese for either Chinese game setting and English for all other languages.

## Default controls

| Action | Keyboard | Gamepad (Xbox 360 example) |
|---|---|---|
| Open panel | F6 or Ctrl + backquote | L3 + R3 |
| Save to a quick slot, **overwrites immediately** | Left Ctrl + 1–5 | LB + Start + slot |
| Warp to a quick slot, or to the bench if empty | Left Alt + 1–5 | LB + RB + slot |
| Cycle entrances in the current room | Left Alt + 6 | LB + RB + Y |
| Return to the last bench | Left Alt + 7 | LB + RB + B |
| Emergency warp to the starting town station | Left Alt + minus | LB + RB + X |
| Clear all locations after confirmation | Left Alt + 0 | LB + Back + Start |
| Return to the main menu **without saving** | Left Ctrl + F9 | Unbound |

Use the keyboard's number row. Slots 1–4 use D-pad up, down, left and right respectively. Slot 5 uses the bottom face button.

Controllers share bindings by button position. The menu shows the layout the game detects. If Steam Input emulates an Xbox controller, you'll see Xbox labels.

| Controller | Face buttons (bottom, right, left, top) | Save to slot 5 | Warp to slot 5 |
|---|---|---|---|
| PS4 / PS5 | × ○ □ △ | L1 + Options + × | L1 + R1 + × |
| Xbox One / Series | A B X Y | LB + Menu + A | LB + RB + A |
| Switch Pro | B A Y X | L + Plus + B | L + R + B |

## Settings and bindings

Press **Esc** and select **Teleport settings** to adjust map pins, gamepad shortcuts, sound volume, save sound and detailed logging. Select **Apply** to save changes immediately.

- **Rebind** — Open **Keyboard bindings** or **Gamepad bindings**, pick an action and select **Change**. Release all buttons, hold up to three keys or buttons together, then release to preview. Esc cancels. Clearing locations and quitting without saving require at least two buttons.
- **Existing bindings** — Rebinding changes only the selected action. **Restore old keys** appears for devices with custom legacy bindings. **Defaults** restores the shortcuts above.
- **Custom sounds** — Quit the game and replace `Gamesave.wav` (Default) or `manbo.wav` (Alternate) with a WAV of the same name. Restart and choose it under **Save sound**. Set volume to zero to mute it.

## Safe use and troubleshooting

**All game profiles share teleport locations.** Only visit places you can enter and leave at your current progress. Avoid combat, locked arenas, cutscenes, death and respawn. Wait until you regain control before warping again.

| Problem | What to do |
|---|---|
| Still at the entrance or dock | Release quick map (Tab or LB) and let the entrance sequence or boat ride finish. After a 90-second timeout, regain control and warp again. |
| Character off-screen or camera lagging | Stand still for a second or two. If the camera stays behind, try **Cycle entrances** or **To bench**. |
| Trapped near a locked entrance | Cycling entrances cannot check story progress or abilities. Return to the bench or use **Emergency warp**, which works even with no saved locations. |
| No control and the menu won't open | Left Ctrl + F9 returns to the main menu. **Unsaved progress will be lost.** This shortcut is disabled during death, respawn and scene transitions. |

## Locations and configuration

Locations are stored in `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong\TeleportMod\savedata.json`. Each update keeps the previous file as `savedata.json.bak`. If loading fails, the mod switches to read-only mode. To restore, quit the game, keep separate copies of both files, then copy a verified backup to `savedata.json`.

Settings use `BepInEx\config\Mhz.TeleportMod.cfg`. **Apply** creates a backup first. After manual edits, reopen settings or restart the game. In `[Keyboard shortcuts]` and `[Gamepad shortcuts]`, leave a value blank to inherit the original binding or use `-` to unbind it.

Valid per-action settings take priority over shared legacy keys. Legacy fields that match their factory numbers follow the layout above. Custom numbers still use the original button index and appear as `Pad 12`, for example. To make those shortcuts portable, record them again under **Gamepad bindings** and select **Apply**.

The mod uses [Lucide](https://lucide.dev/) icons. The DLL includes the [license notices](https://github.com/Masaicker/TeleportMod-Silksong/blob/main/Art/LUCIDE-LICENSE.txt).
