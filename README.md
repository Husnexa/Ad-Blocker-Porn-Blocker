# Ad Blocker & Porn Blocker

A free Windows app that blocks ads and adult (18+) sites on the whole PC. No browser extension needed.

[![Release](https://img.shields.io/github/v/release/Husnexa/Ad-Blocker-Porn-Blocker)](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/releases/latest) [![Setup on a clean Windows](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/actions/workflows/setup.yml/badge.svg)](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/actions/workflows/setup.yml) [![MIT licence](https://img.shields.io/github/license/Husnexa/Ad-Blocker-Porn-Blocker)](LICENSE)

**[Download for Windows 10 and 11](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/releases/latest)**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/window-home-dark.png">
  <img src="docs/images/window-home-light.png" alt="The main window: 1,284 ads and trackers blocked today, and a chart of the last seven days" width="860">
</picture>

*The numbers and names in these pictures are examples.*

## Before and after

![A made-up news page with three adverts, then the same page through the app: the adverts and their boxes are gone](docs/images/before-after.gif)

A made-up page, opened without the app and then through it.

## What it does

- **Blocks ad and tracking servers** in every browser and most apps on the PC.
- **Cleans pages in Chrome and Edge**: YouTube ads, empty ad boxes, video adverts before films, pop-up tabs and fake "Verify you are human" boxes.
- **Blocks about 965,000 adult sites** when you switch it on in **Options**.
- **Covers nude pictures and videos on every site** (Chrome and Edge), also on X, Tumblr and Reddit. Covered videos make no sound. The app looks at them on your PC; no picture leaves it.
- **Speaks 67 languages** and follows the language of Windows.
- **Tells you about updates** at the top of its window and with a Windows note, and installs them only when you press the button.

<img src="docs/images/covered-post.png" alt="A covered post: a blurred area with the ghost, the sign 18+ and the words Blocked by Ad Blocker &amp; Porn Blocker" width="480">

## A look around

![The pages of the app one after the other: Home, Blocked, Sites, Options and Guide](docs/images/tour.gif)

## Install

1. Download `Ad-Blocker-Porn-Blocker-Setup-0.1.2.exe` from the [releases page](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/releases/latest).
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
- To clean pages in Chrome and Edge, a local proxy opens encrypted pages **on your PC only**. For that the setup asks to add a certificate that is made on your PC. Its key is held by the service, never leaves your PC, and is destroyed when you remove the app. You can switch page cleaning off.
- Known banks, payment, sign-in, health and private message sites are passed through unopened: about 200 by name, others by words in their address, by the owner in their certificate, or by their first page or sign-in page once it has been opened. Add any site you want to keep closed from the start under **Leave alone**.
- No account, no telemetry. The app asks GitHub for updates and sends nothing about you with it.
- Removing the app also removes its data, its certificate and its network settings.

## Build it yourself

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
.\scripts\build.ps1 -Setup
```

## Support

Questions, problems or ideas: email **[support@husnexa.pk](mailto:support@husnexa.pk)** or [open an issue](https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/issues).

Website: **[husnexa.pk/apps/ad-blocker-porn-blocker](https://husnexa.pk/apps/ad-blocker-porn-blocker/)**

## License

[MIT](LICENSE). The block lists come from other projects, see [THIRD-PARTY.md](THIRD-PARTY.md).

Crafted by **M. Husnan**
