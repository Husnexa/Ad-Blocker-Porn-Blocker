# Guide: when something is not as it should be

Find what you see, then do the steps below it. Nothing here can break your PC, and every choice in the app has an **Undo**.

## Ads and pop-up tabs still come in Chrome or Edge

1. In **Options**, check that **Clean pages** and **Stop pop-up tabs** are on.
2. In **Sites**, check that the site is not under **Leave alone**.
3. Close the browser completely and open it again.

## I use a VPN or a proxy

A VPN or a proxy, also as a browser extension, takes its own way to the internet. That is how it is meant to work, but the browser then does not pass through this app, so pop-up tabs, video adverts and YouTube ads can come through. Some extensions keep this way while they are off.

You decide which one you want to use. The extensions that are on are listed in the browser under `chrome://extensions` or `edge://extensions`, separately for every browser profile.

## A site says "turn off your ad blocker", or its video or button does nothing

The app handles the usual cases by itself in Chrome and Edge:

- Sites that look for an advert file get an empty one, so they carry on.
- Some adverts lay an invisible sheet over the page that takes your clicks. The app lifts it and passes your click to the button you saw. If nothing happens at the first click, click once more.

- Many players show a video advert with a **Skip** button before the film. The app gives the player an empty advert list, on any site, so the film starts at once.

If a site still refuses:

1. Load the page again. If you have a second ad blocker in the browser, switch that one off for the site: the site may have found it and not this app.
2. In **Home**, switch blocking off, load the page and start the video. Switch it on again afterwards. Adverts come through on the whole PC in the meantime.

A few sites check on their own servers whether you have watched the advert. No ad blocker can start those videos without it.

## An empty Chrome window or tab opens when I press Play

Some movie sites first open an empty tab or window and send the advert into it afterwards. If the advert is blocked, the empty window stays behind. The app stops such a window before it opens, if **Stop pop-up tabs** is on. Windows that were already open stay open: close them once.

If they keep coming, see *I use a VPN or a proxy* above.

## A tab I wanted did not open

A small note appears in the corner of the page: *Ad Blocker & Porn Blocker stopped a pop-up tab*. Press **Open it**. If this happens often on a site you trust, add the site under **Sites**, **Leave alone**.

## "Verify you are human" on a film site

Many of these boxes are adverts and not a real check. The app removes the usual ones. If one still appears, do not press it and never follow steps such as pressing **Windows + R** or pasting a text. Close it with the **x** or close the tab.

## A site does not open

- **"Blocked by Ad Blocker & Porn Blocker"**: the app blocked it. The page says how to open it.
- **ERR_ADDRESS_INVALID**: most likely the app blocked it. Open **Blocked**, find the name and press **Allow**.
- **ERR_NAME_NOT_RESOLVED** or **DNS_PROBE...**: the address was not found. That comes from your internet provider or your connection, not from the app.

To be sure, switch blocking off in **Home** and load the page again.

## A site looks broken, or a button is missing

Add the site under **Sites**, **Leave alone**, and load it again. Its ad servers stay blocked, but its pages are no longer changed.

## YouTube videos do not play

The app closes the note "Ad blockers are not allowed on YouTube" and lets the video go on. If YouTube shows that note in place of the video, nothing can close it: switch **YouTube** off in **Options** and load the video again. YouTube's ads then come back, and everything else stays blocked.

Another ad blocker in the browser makes YouTube notice much sooner. Switch it off; this app does the same work.

YouTube changes often, so an update of the app may be needed.

## Adult sites (18+)

- The switch is in **Options** and is off at first.
- The app knows about 965,000 such sites. New ones appear every day, so a few can come through. Add those under **Sites**, **Block**.
- An ordinary site can be on the list by mistake. Open **Blocked** and press **Allow** next to it.
- On X, Tumblr and Reddit, posts that the site itself marks as 18+ are covered or blurred in Chrome and Edge, and their videos make no sound. On X and Tumblr a post without a mark is covered too if its account, tags or links show that it is 18+. To block a site for sure, add it under **Sites**, **Block**.
- On every other site the app looks at each picture as it loads and covers the nude ones. A video stays blurred until its first frame has been looked at, and each new scene is looked at right away; it is blurred and silent while it shows a nude person or sex. On X, Reddit, Tumblr, Facebook, Instagram and in picture search the app is stricter than in shops and news. All of this happens on your PC, and no picture is kept or sent anywhere.
- Recognising is never perfect. Some nude pictures still show, a video can show one for a moment before it is blurred, a video that the page does not let the app read is judged only by its preview picture, and now and then an ordinary picture is covered. If that happens on a site you need, add it under **Sites**, **Leave alone**.
- Not looked at: YouTube, Netflix and other large film sites, video calls, pictures smaller than 100 dots, and programs other than the browser, such as WhatsApp.
- If a site still opens right after you switch this on, close the browser completely and open it again.
- Anyone who uses this PC can switch it off. It is not a lock for children.
- The app cannot see what people send you in WhatsApp and other private chats, so nothing is covered there.

## Windows warns me about the setup

Windows may say *Windows protected your PC* or *Unknown publisher*, because the setup has no paid signature yet. Download it only from the releases page of this project and compare the file with `SHA256SUMS.txt`. Then press **More info** and **Run anyway**.

## What works where

| | Chrome and Edge | Other browsers and apps |
|---|---|---|
| Ad and tracking servers | blocked | blocked |
| Adult sites (18+) | blocked | blocked |
| Nude pictures and videos on other sites | covered | no |
| Pop-up tabs, video adverts, empty boxes, YouTube | yes | no |
| "Blocked by" page | yes | no, the site just does not open |

A browser with its own **secure DNS**, its own proxy or a VPN goes around the app. This includes profiles with a proxy in anti-detect browsers.

Some ads can stay. A site can put a video advert into the film file itself, and Facebook and Instagram, for example, send ads from the same servers as their posts.

## How do I learn about an update?

The app looks for a new version once a day and each time you open its window. When there is one, a blue bar at the top of the window says so on every page: press **Update** there. If the window is closed, Windows shows a note in the corner, once for each version, and the ghost beside the clock gets a red dot. Click the note to open the window. Nothing is installed without your click. You can switch this off in **Options**, **Look for updates**.

<img src="images/window-update-light.png" alt="The main window with a blue bar on top: Version 1.2.0 is here, and an Update button" width="640">

## What the app changes on this PC

- It sets the DNS of the PC to itself.
- For Chrome and Edge it sets a proxy file on this PC, and a certificate that is made on this PC. Its key is held by the service of the app and never leaves the PC.
- Pages of known banks, payment and sign-in sites, and WhatsApp, are not opened by the app. A bank it does not know is recognised by its first page or its sign-in page, and from then on it is not opened either. To be sure from the first moment, add your bank under **Leave alone**. What the app opens is not stored or sent anywhere.
- Some editions of Windows cannot open AVIF pictures, which a few sites send. The app cannot check those, so with 18+ blocking on they are covered. Microsoft's free **AV1 Video Extension** from the Store brings them back.

Removing the app in the Windows settings takes all of this back and deletes your choices.

## Still stuck?

Open an issue on GitHub with the address of the site, your browser, and what you saw. Leave out private things such as passwords or account pages.

## Another language

The app follows the language of Windows. To choose another one, open **Options** and pick it under **Language**. There are 67: Afrikaans, Albanian, Amharic, Arabic, Armenian, Azerbaijani, Bengali, Bulgarian, Burmese, Catalan, Chinese (simplified), Chinese (traditional), Croatian, Czech, Danish, Dutch, English, Estonian, Filipino, Finnish, French, Georgian, German, Greek, Gujarati, Hebrew, Hindi, Hungarian, Indonesian, Italian, Japanese, Kannada, Kazakh, Khmer, Korean, Latvian, Lithuanian, Macedonian, Malay, Malayalam, Marathi, Nepali, Norwegian, Pashto, Persian, Polish, Portuguese (Brazil), Portuguese (Portugal), Punjabi, Romanian, Russian, Serbian, Sindhi, Sinhala, Slovak, Slovenian, Spanish, Swahili, Swedish, Tamil, Telugu, Thai, Turkish, Ukrainian, Urdu, Uzbek, Vietnamese. The page shown in place of a blocked site and the note about stopped tabs use the same language. The setup opens in the language of Windows too.

Each language is one text file in `src/AdBlocker.Core/Words`. A correction there is all that is needed.
