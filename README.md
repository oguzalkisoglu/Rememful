<img src="logo.svg" width="96" alt="">

# Rememful

[![Downloads](https://img.shields.io/github/downloads/oguzalkisoglu/Rememful/RememfulApp-win-Setup.exe?label=downloads&color=05BC64)](https://github.com/oguzalkisoglu/Rememful/releases/latest)

**[Get it from the Microsoft Store](https://apps.microsoft.com/detail/9PN6L24ZC5WH)**, free and open source.

A clipboard history manager for Windows. It sits in the tray, remembers the text, images and
files you copy, and lets you search them and paste them again.

![Alt+V opens the list over a message, a picture gets larger under the mouse, a search finds a word inside it, and a right-click pastes an address with capitals](docs/demo.gif)

## Features

- **Finds everything you copied:** text, links, images, files and folders, with a filter for each.
- **Searches inside images:** finds the words in your screenshots and marks them in the picture.
- **Copies text from anywhere on the screen:** drag a box over a video, a picture or an error window, and its words are copied.
- **Pins:** keep what you use often. It is never dropped, and has its own filter.
- **Names:** call an item "address", and typing that finds it first.
- **Several at once:** pick a few items and paste them together.
- **Drag and drop:** drag an image, a file or a text from the list straight into another program.
- **Keeps things in sight:** put a text or an image on the screen as a small card that stays in front of all windows.
- **Previews:** rest the mouse on an image or a long text to see it enlarged.
- **Pastes for you:** straight into the window you came from, also as plain text, in capitals, on one line and more.
- **Hold and let go:** hold Alt and press V again to move down the list, as with Alt+Tab. Let go to paste.
- **Edits before pasting:** change a word or a number first; the original stays in the list.
- **Draws on images:** add an arrow or a box to a screenshot, or blur what nobody should see, then paste it.
- **Clean links:** the tracking parts of a link, such as `utm_source`, are left out when you paste it.
- **QR codes:** show a link as a QR code and open it on your phone.
- **Your look:** dark or light, any neon colour, three layouts, your font and size, a see-through background.
- **Hides secrets:** card numbers, IBANs and secret keys are covered in the list, and still pasted in full.
- **Private:** what you copy stays on your PC, encrypted. Password managers can be left out.
- **Up to date:** new versions install themselves.

## Install

**[Get Rememful from the Microsoft Store](https://apps.microsoft.com/detail/9PN6L24ZC5WH)**, for 64-bit Windows 10 or 11.
It is free, installs without warnings, and the Store keeps it up to date.

### Without the Store

Download `RememfulApp-win-Setup.exe` from the [latest release](https://github.com/oguzalkisoglu/Rememful/releases/latest)
and run it. It needs 64-bit Windows 10 (1809) or 11, but no administrator rights. New versions appear here first.
Install only one of the two.

**"Windows protected your PC"?** The installer is not signed yet, so Windows does not know who made it. Click
**More info**, then **Run anyway**. GitHub builds every release from the code you see here, and shows
the checksum (SHA-256) of each file on the release page.

This one installs new versions by itself while you are not using the PC. You can turn that off in Settings.

## Use

After the first start, a short tour shows the best features. You can see it again from Settings.

Press **Alt+V** to open the list. To use other keys, open Settings (the gear), click the button at the top and
press them. If another program already uses Alt+V at the first start, the app picks free keys and tells you; the
tray icon's tooltip shows the current ones.

| Key | Action |
| --- | --- |
| Hold Alt, press V again | Move down one item, or keep V pressed to run down faster and faster; letting go of Alt pastes it |
| Alt+S, or the button beside the bin | Copy text from the screen: drag a box over it (Esc cancels) |
| Tab or Shift+Tab, still holding Alt | Next or previous filter; Esc closes the list |
| Type | Search |
| Up / Down, or move the mouse | Choose an item |
| Page Up / Page Down | Jump six items |
| Enter or click | Paste into the window you came from |
| Shift+Enter or Shift+click | Paste as plain text |
| Tab or Ctrl+Tab | Next filter: All, Text, Links, Images, Files, Folders, Pinned |
| Ctrl+click or Ctrl+Space | Pick several items; Enter then pastes them together |
| Ctrl+P | Pin or unpin |
| Ctrl+N | Give the item a name |
| Ctrl+O, or the button beside Remove | Open the item: an image or a file in its program, a link in the browser, a text in the editor |
| Ctrl+K, or the note button | Keep a text or an image on the screen as a card |
| Ctrl+E | Edit a text, or draw on an image, before pasting it |
| Ctrl+H | Hide or show the content of a text |
| Delete | Remove the item (Ctrl+Z or Undo brings it back for a few seconds) |
| Right-click or Menu key | More: paste a text in another form, edit it first, paste or copy the text in an image, open a link or show it as a QR code, show a file in its folder, see where and when it was copied |
| F2 | Go through the three looks |
| Ctrl++ / Ctrl+- / Ctrl+0 | Larger, smaller, normal size |
| Esc | Close |
| Back button of the mouse | In the settings: save and go back to the list |

Opened from the tray icon or the Start menu, the list pastes too: into the window you used last. Right-click the tray
icon to pause recording, clear the history, or change settings.

### The list

- Click the text of a link to open it, or beside the text to copy it as usual. A long link is cut off; rest the mouse
  on it to see all of it.
- A link is pasted, dragged and opened without its tracking parts, such as `utm_source` or `fbclid`. The list still shows it
  as you copied it. Right after copying, Ctrl+V pastes the original as always.
- **Paste as** in the right-click menu changes a text while pasting: UPPERCASE, lowercase, Sentence case, Capitalize Each
  Word, on one line, or without extra spaces. The item in the list stays as it is.
- **Keep on screen** makes a small card of a text or an image. Drag it anywhere, turn the mouse wheel on it to change its
  size, and close it with the × that appears under the mouse. Cards are gone after a restart; the items stay in the list.
- **Copy text from the screen** works for text that cannot be selected. Hold Alt, press V and then S, and drag a box. The words are
  copied and are the first item in the list. They are read on your PC, in the language named under Search, and small or blurry text can be misread.
- The **Open** button never starts a program or a script. It shows those in their folder instead.
- **Edit** opens a text so that you can change it before pasting. The changed text becomes a new item, and the original
  stays as it is.
- **Edit** on an image opens it in its own window. Choose Arrow, Box or Blur and drag on the image. Arrows and boxes have six
  colours: click one, or press 1 to 6. Ctrl+Z takes back the last mark, Enter pastes, and Esc goes back to the list. The marked image becomes a new item in full size, and the original stays
  as it is. Blurred parts are replaced by large blocks of rough colour, so they cannot be recovered from the new image.
- Pinned items stay in their place in All, and are also listed under Pinned.
- Drag an item into another program, a mail or a folder. The original stays where it is. Texts and links go where you can
  type, not into folders. Of several picked items, dragging one takes all of them.
- Picked items are pasted in the order you picked them, each on its own line. You can search for the next one in between.
  Files are pasted together as files. Images can only be pasted one at a time.
- An item with a name is also pinned. Type the name, or its beginning, and press Enter to paste it. Save an empty name to
  remove it.
- Card numbers, IBANs and the secret keys of well-known services are covered, as in `•••• •••• •••• 1111`. The app cannot
  recognise a normal password: right-click it and choose **Hide content**, and give it a name to find it again. Pasting
  works as always. Images are not covered, and what is covered cannot be searched for.
- Rest the mouse on an item to see its details: kind, size, program, folder and how many days ago you last used it.
- Move the mouse past the top or bottom of the list to keep scrolling.
- The bin at the top clears everything except pinned items. It asks first, because that cannot be undone.
- Drag any edge or corner to resize the window. With few items it is only as high as it needs to be.

### Search

Every item has a coloured icon for what it is: text, link, colour, image, audio, video, PDF, document,
archive, program, code, 3D model or folder. Searching for one of these words, such as "audio", finds them all.
You can also search for the program you copied from. Capitals and accents do not matter: "dusus" finds "Düşüş".

Words in images are read in the background, on your PC, in one language: the first one in your Windows language
list (Settings, Time & language) that has text recognition. After changing that list, restart Rememful and it
reads all images again. Text recognition makes mistakes, so in images a longer word is also found with a wrong
letter or two.

### Settings

![The list in two of its looks: Clean in dark mode, and Timeline in light mode](docs/screenshot.png)

- **Look:** Clean; Polished, with icons on tiles and names that stand out; or Timeline, which groups your items by day.
- **Colours:** dark mode, six ready-made colours, a wheel of neon colours, the opacity of the background, and blur behind it.
- **Category colours:** eight sets, so text, links, images and every other kind have their own clear colour.
- **Background:** see-through, or one of 33 soft colour pictures. Dark mode shows a deep version of each.
- **Text:** font, text size, and the size of the whole window.
- **Number of items to keep:** 300 at first, from 10 to 5000. Pinned items do not count.
- **Delete unused items after:** 1, 7, 30 or 90 days, a year, or never. Copying or pasting an item starts its time again.
  Pinned and named items always stay. New installations start with 30 days.
- **Never record from these programs:** KeePass, KeePassXC, 1Password and Bitwarden are on the list from the start.
- **Keep history after a restart:** on at first, and encrypted for your Windows account.
- **Remove tracking from links:** on at first. Turn it off to paste links exactly as you copied them.
- **Hide card numbers, IBANs and secret keys:** on at first. Hidden items can also be deleted after an hour, unless pinned.
- **Start with Windows** and **Update automatically.** Your version, and when it was last updated, are at the bottom.

## Privacy

What you copy stays on your PC. See [PRIVACY.md](PRIVACY.md).

## Limits

- Texts over 5 million characters are not recorded. Unpinned images are dropped, oldest first,
  once all images exceed 500 MB.
- Windows does not let a normal program paste into one running as administrator. The item is
  still copied, but you may have to press Ctrl+V yourself, or paste from that program's menu.

## For developers

Building needs the .NET 10 SDK.

### Run from the source code

    dotnet run --project src/Rememful

### Build the installer

    powershell -ExecutionPolicy Bypass -File package.ps1

This creates `artifacts/releases/RememfulApp-win-Setup.exe`. It installs for the current user, without
administrator rights, and adds a Start menu entry. Uninstalling keeps your history and settings.

### Build the package for the Microsoft Store

    powershell -ExecutionPolicy Bypass -File package-store.ps1

This creates an `.msix` file in `artifacts/store`, to upload in Partner Center. It needs the Windows SDK.

### Test

    dotnet test tests/Rememful.Tests
    dotnet run --project tests/Rememful.LiveChecks

The second one works with real but invisible windows, so you can keep using the PC. Before a release, add
`-- --full`: that also drives the real app, and takes over the screen, clipboard and keyboard for about a minute.
Exit Rememful first and leave the PC alone meanwhile. Your clipboard is put back afterwards, though unusual
formats may be lost.

### Release a new version

Raise `<Version>` in `src/Rememful/Rememful.csproj`, commit, and push a tag with the same number:

    git tag v1.20.5
    git push origin main v1.20.5

GitHub then tests, packs and publishes it, and installed copies update themselves.

## Licence

[MIT](LICENSE)
