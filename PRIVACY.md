# Privacy

Rememful remembers what you copy, and that can include private things. This is what it does with them.

**It never sends what you copy anywhere.** There are no accounts, no usage statistics and no crash reports.
Reading text in images is done by Windows on your PC.

**Its only internet connection** is to GitHub, every few hours, to look for a new version and download it. As with
any website, GitHub sees your IP address then, and it counts downloads. Turn off "Update automatically" in Settings
and the app makes no connections at all. The version from the Microsoft Store never makes any: the Store updates it.

**What it stores.** The text, images and file names you copy, the words it can read in those images and where
they are (so that search finds them), the name of the program you copied from, the
names you give to items, and when. Files themselves are not stored, only where they are.

**Text from the screen.** Only when you ask for it, the app takes one picture of your screen. It stays in memory until you have
marked a part and its words have been read, and is never saved. The words become an item like any other text you copy.

**Where.** In `%LOCALAPPDATA%\Rememful` on your PC. The history and images are encrypted for your Windows
account. That protects them from other users of the PC and from someone who takes the disk. It does not
protect them from programs that run under your own account. If something goes wrong, the error is written to `errors.log`
in the same folder; it is not sent to anyone. The version from the Microsoft Store uses the same folder if
it already exists. Otherwise Windows keeps its data in a folder that belongs to the app, under `%LOCALAPPDATA%\Packages`.

**Dragged and opened images.** An image you drag out of the list, or open in another program, becomes a normal file, not encrypted, in the folder for
temporary files of your Windows account, because other programs need one. It is deleted after an hour, or when
Rememful next starts after that.

**What it leaves out.**
- Anything a program marks as private, as many password managers do.
- Anything copied from, or while using, a program on the "never record" list in Settings.
- Everything, while recording is paused.

Not every program marks passwords as private. If yours does not, add it to the list.

**Hidden items.** Card numbers, IBANs and the secret keys of well-known services are covered in the list, and so is any
text you hide yourself. This is against curious eyes, not against programs: the item is stored like any other. Turn on
"Delete hidden items after an hour" in Settings to keep them only briefly.

**How to delete it.**
- One item: Delete. It is removed from the disk right away; Undo works from memory for a few seconds.
- Everything except pinned items: the bin at the top of the list, or "Clear all" in the tray menu.
- Automatically: "Delete unused items after" in Settings removes what you have not copied or pasted for that long, except pinned items.
- Everything saved on disk: turn off "Keep history after a restart" in Settings.
- Uninstalling keeps your history, in case you reinstall. To remove that too, delete the folder above. If the
  Microsoft Store version made its own folder, Windows deletes that when you uninstall it.
