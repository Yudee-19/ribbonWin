# RibbonWin roadmap

Ideas and known work for releases after the first Microsoft Store version. The order is the current priority.
Each item says what it solves for users and how it would be built.

## Next up

### 1. Apps with a minimum size (bug)
**Problem.** Some apps (Teams, Spotify, Windows Settings, and so on) refuse to get narrower or shorter than their own
minimum. RibbonWin accepts the size the window takes, but doesn't make room for it, so the window overlaps its
neighbour. Every new user with such an app hits this.

**Fix.**
1. **Learn the minimum by watching.** Windows can't reliably tell one app another app's minimum size, so after
   placing a window, RibbonWin reads back the size it actually took. It already measures this for snap detection. If
   the window is wider or taller than requested, that is its minimum.
   - The minimum is remembered per window, and per app (process name) across restarts, so the next launch gets it
     right with no overlap flash.
   - It is lowered again if the app later accepts a smaller size.
2. **Plan around it.**
   - **Strip:** a column's width is max(width step, minimum width). Neighbours shift instead of being covered.
     Scrolling, gestures, settle and parking all use the real width.
   - **Ctrl+Alt+R:** skips widths the app can't go down to.
   - **Stacks:** if the windows' minimum heights don't fit in the column, the window that doesn't fit becomes its own
     column, with a short notice explaining why.
   - **Layouts:** pick cells that fit. A window that fits no cell stays out of the layout instead of overlapping.
   - **Apps that refuse to shrink at all:** they keep their full width as their own column.

**Already in place:** windows that refuse a size never cause a move/resize loop (SnapDetector baseline and quiet
period).
**Tests:** Core tests for the learning and planning rules. Checklist items for Teams, Spotify, Settings, and a narrow ⅓
column on a laptop screen.
**Size:** medium.

### 2. Lighter on memory
**Measured** on 2026-12-05 (dist build, about 7 minutes up):

| | Value |
|---|---|
| Idle CPU | 0% |
| RAM (working set) | about 120 MB |
| Private memory | 103 MB |
| Peak | 170 MB |
| Threads / handles | 18 / about 1,040 |

Most of this is the .NET runtime plus WPF (the Settings window, the welcome tour and the tray panel). The tiler itself
is small.

**Plan.**
1. Release the WPF windows and their resources after the Settings window or the tour closes, then trim the working
   set. The expected idle use is about 50–70 MB, and the first reopen is slightly slower.
2. Tune .NET's memory settings for a background app (garbage collector settings in the csproj). This saves about 10–20
   MB.

**Check:** measure idle RAM before and after, with Settings opened and closed, and after normal use.

## Features users will love
| # | Feature | What it solves | Notes |
|---|---|---|---|
| 3 | **Quick switcher with search**: a shortcut (e.g. Ctrl+Alt+Space), type "chr", Enter | Finding a window in a strip wider than the screen | Small WPF popup, fuzzy match on app and window title, then the strip scrolls to it |
| 4 | **Rules per app**: default width, always float, never tile, preferred monitor or desktop | "This one app behaves badly" frustration | Extends the Apps page in Settings; rules are stored in settings.json |
| 5 | **Float a window** (Ribbon has this): a shortcut and a tray item to lift one window out of the strip and back | Quick one-off windows such as a calculator or a video call | Simpler than rules; covers most one-off cases |
| 6 | **Strip overview**: hold a key or swipe four fingers to see the whole strip shrunk, then click to jump | Knowing where everything is | Like Task View, but in strip order; can use DWM thumbnails |
| 7 | **Workspaces**: save "Coding" or "Meeting" (apps plus layout) and restore with one click | Switching tasks during the day | Can launch apps that aren't open |
| 8 | **Shortcut cheat sheet**: hold Ctrl+Alt for a second to show an overlay of the shortcuts | New users learning shortcuts | Disappears when released |

### Smaller touches
- **Full-width toggle** (Ribbon's ⌃⌥F).
- **Jump to column 1–9** (Ctrl+Alt+1…9).
- **Center the focused window** option.
- **Remember widths per app** across restarts.
- **Windows' "Custom" three-finger mapping** while paused (any shortcut per direction).
- **Stacks as tabs** (Ribbon's ⌃⌥T).
- **Layouts:** a sideways three-finger swipe while a layout is on currently returns to the strip. The owner chose to
  keep that. A future option could be "swipe does nothing in a layout", or "swipe cycles windows through the cells".
- **Multi-monitor slides:** past a shared monitor edge, windows are hidden until fully on their own screen. The owner
  chose to keep that. A future option could show the window crossing the edge during the slide only.

## Known small issues (not blocking release)
- **`--diag` can spoil the first run.** Running `--diag` before the first real launch writes settings.json. That
  spoils the paused first run and the "shortcuts changed" notice. It mainly affects testers; the fix is small.
- **Repeated keyboard warning.** The AltGr/keyboard-layout warning can repeat when switching keyboard layouts, because
  the noticed set is replaced instead of merged.
- **Backup overwritten.** settings.bad.json is overwritten by a later bad settings file.
- **Screen-reader edge case.** A screen-reader toggle on the tour's Start with Windows switch may not count as touched.
- **App switcher and Task Manager.** Killing RibbonWin from Task Manager in the middle of an app-switcher swipe can
  leave Alt logically held until Alt is tapped.
- **Unverified on real hardware** (also listed in the test checklist):
  - opening the tray panel from the keyboard (Win+B, then Enter);
  - the panel's position when the icon is in the hidden-icons area;
  - restart after a Store update.

## Store and release
- **Name.** Pick the final app name. "RibbonWin" is too close to Ribbon, another company's product.
- **Before the first submission:**
  - Partner Center identity values go into `packaging/RibbonWin.Package/AppIdentity.props`.
  - A privacy policy page.
  - Store listing text and screenshots.
  - The `runFullTrust` justification, which is in the README.
  - Run the Windows App Certification Kit.
- **After launch:** a GitHub issues page as the "Report a problem" link. That is the build-time constant in AppInfo;
  the button stays hidden until it is set.
