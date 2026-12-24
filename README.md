# Ad Blocker & Porn Blocker

A free Windows app that blocks ads and adult (18+) sites on the whole PC. No browser extension needed.

![The main window](docs/images/window-home-dark.png)

## What it does

- **Blocks ad and tracking servers** in every browser and most apps on the PC.
- **Cleans pages in Chrome and Edge**: YouTube ads, empty ad boxes, video adverts before films, pop-up tabs and fake "Verify you are human" boxes.
- **Blocks about 965,000 adult sites** when you switch it on in **Options**.
- **Covers nude pictures and videos on every site** (Chrome and Edge), also on X, Tumblr and Reddit. Covered videos make no sound. The app looks at them on your PC; no picture leaves it.
- **Speaks 67 languages** and follows the language of Windows.
- **Tells you about updates** with a Windows note and installs them only when you press the button.

![A covered post](docs/images/covered-post.png)

## Install

1. Download `Ad-Blocker-Porn-Blocker-Setup-0.1.0.exe` from the [releases page](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/releases).
2. Open it. Windows may say **Windows protected your PC** or **Unknown publisher**, because the setup has no paid signature yet. Compare the file with `SHA256SUMS.txt`, then press **More info** and **Run anyway**.
3. Close your browser completely and open it again.

Needs Windows 10 or 11, 64-bit. Nothing else has to be installed.

## What it cannot do

- A browser that uses a **VPN, a proxy or its own secure DNS** goes around the app.
- **Firefox and other browsers** get the server blocking, but not the page cleaning.
- Recognising pictures is never perfect: **some nude pictures still show**, and now and then an ordinary one is covered. Then add the site under **Sites**, **Leave alone**.
- It cannot see **WhatsApp** and other private chats.
- Anyone who uses the PC can switch it off. **It is not a lock for children.**
- YouTube changes often, so its ads can come back until the next update.

More help: [the guide](docs/GUIDE.md).

## How it works, and your privacy

- A small DNS service on your PC answers "nowhere" for names on the block lists. Everything else goes to your usual DNS server.
- To clean pages in Chrome and Edge, a local proxy opens encrypted pages **on your PC only**. For that the setup asks to add a certificate that is made on your PC. Its key never leaves your PC. You can switch page cleaning off.
- Banks, payments, sign-ins, health sites and private messages are passed through unopened.
- No account, no telemetry. The app asks GitHub for updates and sends nothing about you with it.
- Removing the app also removes its data, its certificate and its network settings.

## Build it yourself

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
.\scripts\build.ps1 -Setup
```

## Licence

[MIT](LICENSE). The block lists come from other projects, see [THIRD-PARTY.md](THIRD-PARTY.md).

Crafted by [M. Husnan](https://husnexa.pk).
