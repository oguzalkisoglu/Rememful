# Texts for the Microsoft Store

What to enter in Partner Center for each part of the submission.

## Pricing and availability

All markets, public, free.

## Properties

- Category: Productivity
- Does the product access, collect or transmit personal information? Yes (it stores what the user copies, only on their PC)
- Privacy policy: https://github.com/oguzalkisoglu/Rememful/blob/main/PRIVACY.md
- Website: https://github.com/oguzalkisoglu/Rememful
- Support: https://github.com/oguzalkisoglu/Rememful/issues

## Store listing (English, United States)

### Description

Rememful remembers what you copy, so you can find it and paste it again. Press Alt+V, click an item, and it lands in the window you were working in.

It keeps text, links, images, files and folders. Type a word to search them all. Rememful even finds words inside your screenshots and marks them in the picture.

Everything stays on your PC. The history is encrypted for your Windows account. There is no account to create, there are no ads, and nothing you copy is sent anywhere. Many password managers mark what they copy as private, and Rememful leaves that out. You can also name programs it should never record.

What you can do:
• Search text, links, files and the words in images
• Pin what you use often, or give it a name and type that name to find it
• Pick several items and paste them together
• Drag an item straight into another program
• Paste links without tracking parts such as utm_source
• Show a link as a QR code and open it on your phone
• Copy the text out of an image
• Choose dark or light mode, your colour, font, size and one of two layouts

Rememful is free and open source.

### Short description

Finds everything you copied, even the words inside your screenshots. Private, encrypted and free.

### Product features

- Search everything you copied: text, links, images, files and folders
- Finds words inside screenshots and marks them
- Pins and names for what you use often
- Paste several items at once
- Drag and drop into other programs
- Links without tracking, and QR codes for your phone
- Encrypted history that stays on your PC
- Dark and light mode in the colour you like

### Search terms

clipboard manager, clipboard history, copy paste, screenshot search, snippets, OCR, clipboard

### Screenshots

The four pictures in `Screenshots`, in that order.

### Store logos

The pictures in `Logos`: `poster` is the 9:16 poster art, `box` the 1:1 box art, and the three `tile` files are the display images.

## Submission options

### Why the app needs runFullTrust

Rememful is a WPF desktop program for the classic Windows desktop. It needs full trust to listen for clipboard changes while it runs in the notification area, to register a system-wide keyboard shortcut that opens its window, and to paste the chosen item into the program the user came from. These desktop functions are not available to an app in an app container. It does not ask for administrator rights, does not install services or drivers, and does not send any clipboard content over the internet.

### Notes for certification

After starting, Rememful runs in the notification area and shows no window. Copy some text, then press Alt+V to open the list, or click the elephant icon in the notification area. If another program already uses Alt+V, Rememful picks other keys and says which in a notification. Click an item to paste it. No account or sign-in is needed. To exit, right-click the icon and choose Exit.
