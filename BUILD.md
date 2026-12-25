# Build and publish (this file stays in the private repository)

With the .NET 8 SDK and Inno Setup 6: `.\scripts\build.ps1 -Setup`. The setup lands in `release`.

The code is only in `Ad-Blocker-Porn-Blocker-Code` (private). The public `Ad-Blocker-Porn-Blocker` holds the page and the releases, and the app looks there for updates. `python scripts/public_page.py <folder of the public repository>` copies what belongs there.

After a release there, run the workflow "Update from GitHub" here by hand: it updates an older version from the public release.
