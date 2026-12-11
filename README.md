<div align="center">

<img src="docs/assets/logo.png" width="112" alt="RibbonWin logo: a yellow column between two softer ones">

# RibbonWin

**Keep every window full size. Scroll between them.**

A scrolling-strip window manager for Windows 11, driven by your touchpad.

[![Get it from the Microsoft Store](https://img.shields.io/badge/Microsoft%20Store-Get%20it%20free-FFC233?style=for-the-badge&logo=microsoft&logoColor=0E1430&labelColor=FFFFFF)](https://apps.microsoft.com/detail/9MXBNV74QVRG)
[![Website](https://img.shields.io/badge/ribbonwin.yudee.dev-26305E?style=for-the-badge&logo=googlechrome&logoColor=white)](https://ribbonwin.yudee.dev)

![Windows 11](https://img.shields.io/badge/Windows%2011-22H2%2B-0E1430?logo=windows11&logoColor=white)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![No telemetry](https://img.shields.io/badge/telemetry-none-2EA043)

<img src="packaging/store-screens/01-strip.png" width="900" alt="Windows lined up side by side in one strip, one cut off at the screen edge">

</div>

---

## Why RibbonWin?

Snapping and tiling tools split your screen into ever smaller boxes: open a fourth app and every window shrinks.
RibbonWin does the opposite. Your windows sit **side by side in one horizontal strip that's wider than your
screen**. A new window opens next to the one you're using, **nothing else gets resized**, and you slide along the
strip with **three fingers on the touchpad**, like scrolling a page.

It runs quietly from the tray, needs no config file, and when you pause or quit, every window goes back exactly
where it was.

> Inspired by [Ribbon](https://meetribbon.app) for Mac. RibbonWin is an independent Windows app, not affiliated
> with Ribbon.

## How it works

<p align="center">
  <img src="docs/assets/how-it-works.svg" width="900" alt="Diagram: a strip of windows wider than the screen; the screen frame slides along it">
</p>

- **One strip per monitor and virtual desktop.** Each keeps its own order, widths and scroll position.
- **Columns, not boxes.** Every window is a column of ⅓, ½, ⅔ or full width (press **Ctrl+Alt+R** to step through).
- **Focus follows the strip.** Move to another window and the strip slides until it is fully in view; windows past
  the edge leave a thin sliver so you always know there's more.
- **Stacks.** Put two windows in one column (**Ctrl+Alt+K**); they share its height.
- **Layouts for a moment.** Need a grid? One shortcut arranges the windows into 2, 3, 4, 5 or 6 cells; *Back to the
  strip* restores everything exactly as it was.
- **Safe by design.** Pause or quit and windows return to their original positions. After a crash, the next start
  recovers them from a state file.

## A tour in pictures

<table>
  <tr>
    <td width="50%"><img src="packaging/store-screens/02-swipe.png" alt="Sliding the strip with three fingers"></td>
    <td width="50%"><img src="packaging/store-screens/03-layouts.png" alt="Three windows in a row layout"></td>
  </tr>
  <tr>
    <td align="center"><b>Swipe with three fingers</b><br>The strip follows your fingers and settles on a window.</td>
    <td align="center"><b>Layouts in one shortcut</b><br>Side by side, three in a row, or a grid.</td>
  </tr>
  <tr>
    <td><img src="packaging/store-screens/04-stacks.png" alt="Two windows stacked in one column"></td>
    <td><img src="packaging/store-screens/05-tray.png" alt="The tray flyout with pause, layouts and settings"></td>
  </tr>
  <tr>
    <td align="center"><b>Stacks</b><br>Two windows share one column.</td>
    <td align="center"><b>The tray flyout</b><br>Pause, layouts and settings next to the clock.</td>
  </tr>
  <tr>
    <td><img src="packaging/store-screens/06-settings.png" alt="The Settings window"></td>
    <td><img src="packaging/store-screens/07-welcome.png" alt="The welcome tour"></td>
  </tr>
  <tr>
    <td align="center"><b>Fluent settings</b><br>Light or dark, follows your Windows accent colour.</td>
    <td align="center"><b>A one-minute welcome tour</b><br>Learn the swipes and shortcuts on first run.</td>
  </tr>
</table>

## Gestures

Needs a Precision Touchpad (almost every modern laptop has one).

| Gesture | Tiling on | Tiling paused |
|---|---|---|
| 👆👆👆 **left / right** | Slide the strip; a quick flick goes one window further | Windows' own choice: app switcher (default), switch desktops, or tracks |
| 👆👆👆 **up** | Task View | Task View |
| 👆👆👆 **down** | Show the desktop (up again brings everything back) | Show the desktop |
| **Alt + mouse wheel** | Slide the strip with a mouse | — |

While paused, the app switcher works like Windows' own: keep your fingers down and move **left / right** along a
row, **up / down** between rows, and lift to switch.

> Turn Windows' own three-finger swipes off so the two don't fight: **Settings → Bluetooth & devices → Touchpad →
> Three-finger gestures → Swipes: Nothing**. RibbonWin reminds you if they're on.

## Keyboard shortcuts

| Keys | What it does |
|---|---|
| **Ctrl+Alt+← / →** | Focus the previous / next window (the strip scrolls) |
| **Ctrl+Alt+Shift+← / →** | Move the focused window left / right |
| **Ctrl+Alt+R** | Cycle the width: ⅓ → ½ → ⅔ → full |
| **Ctrl+Alt+K** / **Ctrl+Alt+Shift+K** | Stack into the column on the left / unstack |
| **Ctrl+Alt+Shift+2 … 6** | Layouts: 2 across, 3 in a row, 4, 5 or 6 grid |
| **Ctrl+Alt+Shift+Backspace** | Back to the strip |
| **Ctrl+Alt+Shift+N** | Send the window to the next monitor |
| **Ctrl+Alt+P** | Pause / resume (remembered across restarts) |

Every shortcut can be changed in **Settings › Shortcuts**, which warns about clashes with other apps and AltGr keys.

## Install

- **Microsoft Store (recommended):** [Get RibbonWin](https://apps.microsoft.com/detail/9MXBNV74QVRG). Free, signed,
  updates automatically. Windows 11 22H2 or later.
- **From source:** see [Build](#build-from-source) below.

On first run a short tour explains the basics and asks whether to tile your open windows. Look for the icon in the
tray (click **^** next to the clock if Windows hid it).

## Privacy

RibbonWin works entirely on your PC. It has **no account, no analytics and no telemetry**, and it sends nothing
over the network. Settings and a small log live in `%APPDATA%\RibbonWin`.

## Build from source

You only need the [.NET 10 SDK](https://dotnet.microsoft.com/download), no Visual Studio or Windows SDK.

```powershell
./publish.ps1                          # dist\RibbonWin.exe (needs the .NET 10 Desktop Runtime)
dist\RibbonWin.exe                     # start it; look for the tray icon
dotnet test tests/RibbonWin.Core.Tests # 770+ unit tests for the tiling logic
./publish-msix.ps1                     # the Store package (MSIX)
```

Useful switches: `--diag` lists every window and whether RibbonWin would manage it, `--diag-gestures` shows live
touchpad input, `--preview-ui` opens the tray flyout, Settings or tour without moving any window.

## Under the hood

```mermaid
flowchart LR
    subgraph Input
        T["Precision Touchpad<br/>Raw Input"]
        K["Global hotkeys"]
        W["Window events<br/>SetWinEventHook"]
    end
    subgraph Core["RibbonWin.Core: pure logic, unit-tested"]
        G["GestureRecognizer"]
        S["Strip and Layout<br/>columns, stacks, widths"]
        P["PausedSwipeMapper"]
    end
    subgraph App["RibbonWin: Win32 and WPF"]
        C["TilingController"]
        M["WindowMover<br/>SetWindowPos"]
        U["Tray, Settings, Tour<br/>WPF Fluent"]
    end
    T --> G
    K --> C
    W --> C
    G --> C
    C --- S
    G --> P
    C --> M
    C --- U
```

| Folder | What lives there |
|---|---|
| [`src/RibbonWin.Core`](src/RibbonWin.Core) | The brains: strip geometry, stacks, layouts, gesture recognition, settings, all pure C# with no Windows calls |
| [`src/RibbonWin`](src/RibbonWin) | The app: Win32 interop (window moves, hooks, touchpad, hotkeys), the tiling controller, and the WPF Fluent UI |
| [`tests/RibbonWin.Core.Tests`](tests/RibbonWin.Core.Tests) | xUnit tests for everything in Core |
| [`packaging`](packaging) | MSIX package, logo and Store-art generators |
| [`docs`](docs) | Guide, reference, roadmap and test checklist |

Built with C# and .NET 10: WinForms for the tray icon, WPF with the Fluent theme (Mica, light/dark, your accent
colour) for the windows, and hand-written P/Invoke for everything that touches other apps' windows.

## Documentation

| Doc | For |
|---|---|
| [Guide](docs/GUIDE.md) | A hands-on walkthrough of every feature and what you should see |
| [Reference](docs/REFERENCE.md) | Every setting, rule, edge case and the Store submission notes |
| [Roadmap](docs/ROADMAP.md) | What's next, ranked by what matters most to users |
| [Manual test checklist](docs/manual-test-checklist.md) | Checks to run on real hardware before a release |

## Roadmap highlights

Next up: a position indicator and strip overview so you never lose a window, one-click rules for apps that don't
like being tiled, better handling of apps with a minimum size, and lower memory use. See the full
[roadmap](docs/ROADMAP.md).

---

<div align="center">
<sub>Made by <a href="https://yudee.dev">yudee</a> · <a href="https://ribbonwin.yudee.dev">ribbonwin.yudee.dev</a></sub>
</div>
