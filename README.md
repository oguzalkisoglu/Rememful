<img src="logo.svg" width="96" alt="">

# Rememful

[![Downloads](https://img.shields.io/github/downloads/oguzalkisoglu/Rememful/RememfulApp-win-Setup.exe?label=downloads&color=05BC64)](https://github.com/oguzalkisoglu/Rememful/releases/latest)

A clipboard history manager for Windows. It sits in the tray, remembers the text, images and
files you copy, and lets you search them and paste them again.

## Install

Download `RememfulApp-win-Setup.exe` from the [latest release](https://github.com/oguzalkisoglu/Rememful/releases/latest)
and run it. It needs 64-bit Windows 10 (1809) or 11, but no administrator rights.

**"Windows protected your PC"?** The installer is not signed yet, so Windows does not know who made it. Click
**More info**, then **Run anyway**. GitHub builds every release from the code you see here, and shows
the checksum (SHA-256) of each file on the release page.

New versions install themselves while you are not using the PC. You can turn that off in Settings.

## Run from the source code

    dotnet run --project src/Rememful

Press **Alt+V** to open the list. To use other keys, open Settings (the gear), click the button at the top and
press them. If another program already uses Alt+V at the first start, the app picks free keys and tells you; the
tray icon's tooltip shows the current ones.

| Key | Action |
| --- | --- |
| Type | Search |
| Up / Down, or move the mouse | Choose an item |
| Enter or click | Paste into the window you came from |
| Shift+Enter or Shift+click | Paste as plain text |
| Tab | Next filter: All, Text, Links, Images, Files, Pinned |
| Ctrl+P | Pin or unpin |
| Delete | Remove the item (Ctrl+Z or Undo brings it back for a few seconds) |
| Right-click or Menu key | More: copy text from an image, open a link, show a file in its folder, see where and when it was copied |
| Esc | Close |

Every item has a coloured icon for what it is: text, link, colour, image, audio, video, PDF, document,
archive, program, code, 3D model or folder. Searching for one of these words, such as "audio", finds them all.

Search also finds words inside images and marks them in the picture. They are read in the background, on your PC, in one language: the first
one in your Windows language list (Settings, Time & language) that has text recognition. After changing that
list, restart Rememful and it reads all images again. Text recognition makes mistakes, so in
images a longer word is also found with a wrong letter or two. Capitals and accents do not matter: "dusus" finds "Düşüş".

Settings has a dark mode switch, a wheel of neon colours for the theme, and the font, text size and size of the
whole window; all apply immediately. In the list, Ctrl++ and Ctrl+- change the size and Ctrl+0 resets it.
The list has two looks: Clean, and Timeline, which groups your items by day. **F2** in the list switches between them.
Settings also has a slider for the opacity of the background, and a switch for blurring what is behind it.

Click the text of a link to open it, or beside the text to copy it as usual.

Rest the mouse on an image to see it enlarged, or on a long text to read all of it. A moment later the details
appear beside the mouse: kind, size, program, time and folder. They go away when the mouse moves.
The words you searched for are highlighted in both the list and the enlarged text.

Drag any edge or corner to resize the window; the size is remembered.

Opened from the tray icon, the list copies the item instead of pasting it. Right-click the tray
icon to pause recording, clear the history, or change settings.

## Build the installer

    powershell -ExecutionPolicy Bypass -File package.ps1

This creates `artifacts/releases/RememfulApp-win-Setup.exe`. It installs for the current user, without
administrator rights, and adds a Start menu entry. Uninstalling keeps your history and settings.

## Test

    dotnet test tests/Rememful.Tests
    dotnet run --project tests/Rememful.LiveChecks

The second one works with real but invisible windows, so you can keep using the PC. Before a release, add
`-- --full`: that also drives the real app, and takes over the screen, clipboard and keyboard for about a minute.
Exit Rememful first and leave the PC alone meanwhile. Your clipboard is put back afterwards, though unusual
formats may be lost.

Building needs the .NET 10 SDK.

## Release a new version

Raise `<Version>` in `src/Rememful/Rememful.csproj`, commit, and push a tag with the same number:

    git tag v0.9.55
    git push origin main v0.9.55

GitHub then tests, packs and publishes it, and installed copies update themselves.

## Privacy

What you copy stays on your PC. See [PRIVACY.md](PRIVACY.md).

## Limits

- Texts over 5 million characters are not recorded. Unpinned images are dropped, oldest first,
  once all images exceed 500 MB.
- Windows does not let a normal program paste into one running as administrator. The item is
  still copied, but you may have to press Ctrl+V yourself, or paste from that program's menu.

## Licence

[MIT](LICENSE)
