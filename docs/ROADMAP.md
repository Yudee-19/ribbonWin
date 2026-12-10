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

## Features, by priority
Ranked by the competitor research in `reports/Window manager features for RibbonWin.md` (2026-12-11). The main
finding: users leave a scrolling tiler for three reasons. They lose a window off-screen, an app refuses to tile, or the
layout falls apart after a monitor change or reboot. Fix those before adding power features.

### P0: trust and orientation (do first)
| # | Feature | What it solves | Notes |
|---|---|---|---|
| 3 | **Position indicator**: a thin bar at the screen edge or a tray-icon badge showing how many columns are off-screen left and right | "Where did my window go?", the top complaint about every scrolling tiler | New. Low effort. PaperWM has a position bar |
| 4 | **Strip overview**: a four-finger swipe or a hotkey shows the whole strip shrunk, in strip order; click to jump | Knowing where everything is | Raised from "later". DWM thumbnails. LeopardWM, niri and Paneru all have one |
| 5 | **Built-in rules for troublemakers**: admin/elevated windows and Task Manager, Store-app frames, password managers, games and full-screen apps, VMs and Remote Desktop; Settings shows each with one-click "float" or "ignore" | "This app behaves badly", the most common complaint about Windows tilers | Extends rules per app (#11). Ship sensible defaults |
| 6 | **"Put all windows back on-screen"** tray item; windows also go back to their original frames on quit | A guaranteed way out, so users feel safe trying it | New. Low effort. Crash recovery already covers part of it |
| — | **Apps with a minimum size** (#1 above), plus a test list: Task Manager, Settings, Teams, Spotify, Electron apps, Bitwarden | Overlapping windows | Already planned |

### P1: robustness and first-run polish
| # | Feature | What it solves | Notes |
|---|---|---|---|
| 7 | **Center a lone window** and centering modes (never / always / when the strip overflows) | One window stuck at the left of a wide screen | Low effort |
| 8 | **Keep the strip intact** across monitor plug/unplug, sleep, resolution change and restart; a default width per monitor | Layouts falling apart | Medium–high effort. Common complaint about Komorebi, GlazeWM and Magnet |
| 9 | **Float a window** (Ribbon has this) plus a **scratch layer**: one key shows or hides chat and music apps above the strip | One-off windows such as a calculator, call or player | Float is low effort; the scratch layer is new |
| 10 | **Stacks as tabs** (Ribbon's ⌃⌥T), kept across restarts, with a key to cycle within a stack | GlazeWM's two most-voted requests (94 and 56 votes) | Medium effort |
| 11 | **Rules per app**: default width, always float, never tile, preferred monitor | Fine-tuning for power users | Apps page in Settings; stored in settings.json |
| 12 | **Conflict detection**: notice PowerToys FancyZones, Grab And Move, AltSnap, AquaSnap or DisplayFusion snapping, and step aside from Windows' Snap bar on managed windows | Two window tools fighting each other | Low–medium effort |
| 13 | **Gesture setup in the tour**: a button opens the touchpad settings page and the tour notices live when swipes are set to Nothing | The main first-run friction (LeopardWM leaves it manual too) | Low effort |

### P2: power features
| # | Feature | Notes |
|---|---|---|
| 14 | **Quick switcher with search** (e.g. Ctrl+Alt+Space, type "chr", Enter), scoped to the strip, monitor or app; the popup appears after a short delay so a quick tap stays instant | Fuzzy match on app and title, then the strip scrolls to it |
| 15 | **Cheat sheet**: hold Ctrl+Alt for a second to show the shortcuts and gestures; Settings gets a toggle and a short demo per gesture | Swish and PowerToys Shortcut Guide pattern |
| 16 | **Width and column shortcuts**: repeat to cycle widths, jump to column 1–9 (Ctrl+Alt+1…9), full-width toggle (Ribbon's ⌃⌥F), maximize to the screen edges while staying in the strip | Rectangle, Loop, niri |
| 17 | **Workspaces**: save "Coding" or "Meeting" (apps, order, widths) and restore with one click, launching apps that aren't open | High effort. Fills PowerToys Workspaces' "doesn't re-snap" gap |
| 18 | **Apply a layout or workspace when a display or dock connects** | Rectangle Pro has display triggers |

### P3: later
- **Edge peek:** off-screen columns show a sliver and slide in when the cursor touches the edge.
- **Focus cues:** dim unfocused columns or an optional focus border; an animations-off / reduced-motion option.
- **Automation:** a `ribbonwin://` link scheme or small command line, plus settings export and import.
- **One strip per Windows virtual desktop**, remembered (high effort).
- **Windows' "Custom" three-finger mapping** while paused (any shortcut per direction).
- **Layouts:** a sideways swipe while a layout is on currently returns to the strip. The owner chose to keep that. A
  future option could be "swipe does nothing in a layout", or "swipe cycles windows through the cells".
- **Multi-monitor slides:** past a shared monitor edge, windows are hidden until fully on their own screen. The owner
  chose to keep that. A future option could show the window crossing the edge during the slide only.

### Avoid
- **Replacing the taskbar or shell** (Seelen UI's path): that is where its blue screens and Explorer breakage come from.
- **Several rows per monitor** before the overview exists.
- **Feature-matching LeopardWM**, a free open-source scrolling tiler for Windows that ships weekly. Compete on what it
  can't easily copy: signed, in the Microsoft Store, self-updating, free for work use (Komorebi charges $110 a year),
  no config files, and swipes exactly like Windows while paused.

## Retention and Store habits
- **Tour:** make it interactive (the user does each swipe, with live feedback) and replayable from the tray. Later, show
  one-time hints in context, e.g. after several windows are off-screen, point to the overview.
- **Rating prompt:** `RequestRateAndReviewAppAsync` only after sustained use, at most once per version and once every
  three months. Store policy forbids asking only happy users; add a separate "Send feedback to the developer" link.
- **What's new:** a quiet badge in the tray panel after an update, not a pop-up.
- **Notifications:** almost none; respect Focus Sessions.
- **Usage counters:** if any, kept on the device and used only to time hints and the rating prompt. No telemetry;
  Partner Center already gives crash and review data.
- **Store listing:** 5–8 screenshots at 1366×768 or larger with benefit captions, and a trailer of 60 seconds or less
  showing the touchpad fling.
- **Money, if ever:** an optional supporter add-on that never limits tiling or gestures.
- **Check these priorities** against RibbonWin's own Store reviews and crash reports now that 1.0.0 is live.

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
- **1.0.0** is live in the Store as RibbonWin (identity `yudee.RibbonWin`).
- **1.0.1** package built (`RibbonWin_1.0.1.0_x64.msix`, unsigned, for Partner Center), ready to submit. It carries:
  the yellow/navy logos in the app and the package, the paused state remembered across quit, restart and reboot, the
  up/down rows in the paused app switcher, and the switcher's shorter steps.
- **After launch:** a GitHub issues page as the "Report a problem" link. That is the build-time constant in AppInfo;
  the button stays hidden until it is set.
