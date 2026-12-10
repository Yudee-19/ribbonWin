# Fix "where's my window" before adding features

RibbonWin's biggest retention risk comes from the scrolling strip itself. Windows go off-screen by design, and in every scrolling window manager studied, users complain most about losing track of them. The highest-value additions are therefore orientation features. The first is the roadmapped strip overview. Two further pieces are not yet on the roadmap: a persistent "where am I" indicator, and centring of a lone window on wide screens. The next tier is robustness work. RibbonWin should never fight misbehaving apps (elevated, UWP, minimum-size and password-manager windows). It should keep the strip intact across monitor changes, sleep and restarts. And it should give users one-click escape hatches. Only after that come power features such as workspaces, a scratch layer and a CLI. The direct competitor, **LeopardWM**, matches or beats RibbonWin on raw features: it has an overview, tabbed columns, a scratchpad, multiple rows and three-finger swipes on by default. It is also free, ships weekly and has grown to **464 GitHub stars since March 2026**. RibbonWin should not try to out-feature it. RibbonWin should win on a different axis. It installs from the Store, signed, with automatic updates, and needs no config file. Its swipes behave like Windows' own while paused, and it should be the tool that "just works" with ordinary apps and on ordinary laptops. No source measures retention directly for any window manager. The priorities below therefore rest on proxies: issue votes, recurring complaints, and what the newest tools invest in.

## Off-screen windows are the churn risk the strip creates

Users who switch to scrolling window managers praise one thing above all: new windows never reflow the others. Hacker News users describe the model as having a "really low barrier to entry" and say it "just clicked". One user left xmonad after 14 years ([HN](https://news.ycombinator.com/item?id=45461500)). The same threads name the cost. **Off-screen windows are hard to find**, there is no persistent count of what is out of view, and a lone window on an ultrawide sits pinned to the left edge, which "sucks to look at". Commenters call the overview "definitely worth the upgrade" precisely because it fixes getting lost ([HN](https://news.ycombinator.com/item?id=45461500)). A blogger who otherwise loves niri says the main weakness is "no at-a-glance indicator of how wide the current workspace is" ([davidyat.es](https://davidyat.es/2026/01/28/niri/)). LWN's description of niri makes the same point: older windows scroll off to the left, and users have to build a mental model of where they went ([LWN](https://lwn.net/Articles/1025866)). Reviewers also describe "a big learning curve" that some users never get past ([It's FOSS](https://itsfoss.com/niri-window-manager/)).

Every mature scrolling tiler has answered this with orientation aids:

- niri has a zoom-out overview and an Alt-Tab with live previews in strip order ([niri v25.11](https://github.com/niri-wm/niri/discussions/2917)).
- PaperWM shows a minimap while the modifier is held, plus a coloured **position bar** for the viewport ([PaperWM](https://github.com/paperwm/PaperWM)).
- Paneru, the open-source base of Mac Ribbon, has an overview grid and a menu-bar workspace indicator ([Paneru](https://github.com/karinushka/paneru)).
- On Windows, LeopardWM and wiri both ship an overview ([LeopardWM](https://github.com/jcardama/LeopardWM); [wiri](https://github.com/jolionlands/wiri)).

The overview is already on RibbonWin's roadmap. The cheaper and more constant companion is not. That companion is a thin position bar or tray-icon state showing how many columns lie left and right of the viewport. It should sit alongside optional centring for a single or focused column, using niri's `never`/`always`/`on-overflow` modes ([niri wiki](https://github.com/YaLTeR/niri/wiki/Configuration:-Layout)).

Recovery matters as much as orientation. Mac Ribbon returns windows to the frames they had when it first saw them on quit ([meetribbon.app](https://meetribbon.app)). LeopardWM ships `panic-revert`, `release-all-windows`, safe mode and a `doctor` command ([LeopardWM](https://github.com/jcardama/LeopardWM)). RibbonWin's crash recovery and remembered pause already cover part of this. A visible "bring every window on-screen" item in the tray flyout would close the remaining gap for users who panic.

## LeopardWM is a free, fast-moving feature match, but unsigned and outside the Store

LeopardWM is a niri/PaperWM-style scrolling tiler for Windows. Its feature list overlaps RibbonWin's almost entirely and exceeds it in places ([LeopardWM README](https://github.com/jcardama/LeopardWM)):

- 1–4 rows per workspace and 9 workspaces per monitor
- width and height presets, and centring modes
- **tabbed columns that persist across restarts**
- a scratchpad and sticky windows
- an overview on Ctrl+Alt+Space
- rules by class, title or exe
- **three-finger swipes on by default**
- drag-to-merge columns
- animations that switch off on battery and respect reduced motion
- Win11 Snap Layouts disabled on managed windows
- a WebView2 Mica settings GUI, alongside a live-reloading TOML file
- a PowerToys Shortcut Guide export
- English and Simplified Chinese UI
- a Yasb-compatible websocket for status bars
- about 40 CLI subcommands

It is GPL-3.0 and free (it takes donations through Buy Me a Coffee). It shipped v0.4.3 on 6 December 2026, three releases in one week ([GitHub](https://github.com/jcardama/LeopardWM)).

LeopardWM also has real weaknesses, and RibbonWin can exploit them:

- **Its binaries are not code-signed, so SmartScreen warns on install.** It is **not in the Microsoft Store** and installs via winget, Scoop, MSI or zip ([LeopardWM](https://github.com/jcardama/LeopardWM)).
- Users must set Windows' three- and four-finger gestures to "Nothing" by hand. Raw Input compatibility varies by device.
- Elevated windows stay floating unless LeopardWM runs as admin, and running as admin breaks drag-and-drop from normal apps.
- Its tracker shows the problems every Windows tiler has: Task Manager and Control Panel windows drift 9px and grow on each re-apply (#212), the desktop flashes when moving a window between workspaces (#224), new windows open on the wrong monitor (#223), and users ask for per-monitor default widths (#213) ([LeopardWM issues](https://github.com/jcardama/LeopardWM/issues)).

RibbonWin also asks users to change the Windows gesture setting by hand, so gesture setup is not yet an advantage. It could become one if the welcome tour detects the setting and deep-links straight to the touchpad page.

The broader Windows field shows where RibbonWin sits:

| Tool | Scrolling strip | Stacks/tabs | Touchpad gestures | GUI settings | Microsoft Store | Licence/price |
|---|---|---|---|---|---|---|
| **RibbonWin** | Core | Stacks (tabs roadmapped) | 3-finger, plus Windows-like while paused | Native WPF Fluent | Yes (in review) | Free |
| LeopardWM | Core | Tabbed columns | 3-finger, on by default | WebView2 + TOML | No, unsigned | Free, GPL-3.0 |
| komorebi | Yes, since 2025 | Stacks | Not mentioned | komorebi-gui (scope unclear) | No | **$10/mo commercial** |
| GlazeWM | No | No (top request) | No | No (YAML) | No | Free, GPL-3.0 |
| Seelen UI | Not mentioned | Stacks | Unknown | Yes | Yes | Free, AGPL-3.0 |
| wiri | Core | Tabbed columns | Not mentioned | Native | No, unsigned | Free, MIT |

Sources: [komorebi](https://github.com/LGUG2Z/komorebi), [komorebi pricing](https://lgug2z.com/software/komorebi), [GlazeWM](https://github.com/glzr-io/glazewm), [Seelen UI](https://github.com/eythaann/Seelen-UI), [wiri](https://github.com/jolionlands/wiri).

Komorebi added a scrolling layout in 2025 ([issue #1434](https://github.com/LGUG2Z/komorebi/issues/1434)), so "scrolling" alone no longer sets RibbonWin apart. Its commercial licence does create an opening, because developers who tile at work must pay **$110 a year** ([lgug2z.com](https://lgug2z.com/software/komorebi)). GlazeWM has **442 open issues**, no Windows release since March 2026, and has turned its attention to a macOS port ([v3.10.0](https://github.com/glzr-io/glazewm/releases/tag/v3.10.0)). Its users are plausible converts, especially since **stacking is its most-voted request (94 votes)** ([GlazeWM issues](https://github.com/glzr-io/glazewm/issues)).

The case for differentiation is clear. RibbonWin should not try to match LeopardWM's CLI, websocket and TOML surface feature for feature. A solo developer cannot out-ship a weekly open-source cadence. RibbonWin should own the audience LeopardWM structurally underserves: people who will not install an unsigned binary, run winget or edit a config file. That means company laptops where the Store is the allowed channel (an unverified but plausible point), touchpad laptop users, and people who want the strip to feel like a native part of Windows. The Store listing should state plainly what LeopardWM cannot: "**signed, from the Microsoft Store, updates itself, free for work use, no config files, and when paused your swipes work exactly like Windows**."

## Competitors are praised for zero setup and punished for fighting apps

On Windows, the complaints cluster around apps that will not obey a tile, not around missing features:

- Komorebi's open bugs include password managers whose process DACL blocks management (#1778), windows whose minimum size exceeds their tile (#1785), and resize oscillation with apps that round their own size (#1783) ([komorebi issues](https://github.com/LGUG2Z/komorebi/issues)).
- GlazeWM users name apps that ignore assigned dimensions as the main problem ([GlazeWM #105](https://github.com/lars-berger/GlazeWM/issues/105)).
- UWP ApplicationFrameWindow apps leak across workspaces ([GlazeWM issues](https://github.com/glzr-io/glazewm/issues)).
- Workspacer has Chromium windows that turn black on layout switches (#171) ([workspacer issues](https://github.com/workspacer/workspacer/issues)).
- Flashes of the bare desktop or taskbar on workspace switches appear in GlazeWM (#1455), LeopardWM (#224) and komorebi (#1771).

State persistence is the other recurring demand. Requests include restore after a forced exit (GlazeWM #79) and remembering a window's monitor after a monitor change (komorebi #989). Persistence fixes headline GlazeWM's latest release ([v3.10.0](https://github.com/glzr-io/glazewm/releases/tag/v3.10.0)). The learning curve shows up too: **komorebi's most-voted issue ever is a request for walkthrough videos** (#18) ([komorebi #18](https://github.com/LGUG2Z/komorebi/issues/18)).

Snapping tools teach a complementary lesson. FancyZones is the "safer mainstream pick" but "requires configuration before useful" and never moves windows for you ([StackBriefly](https://stackbriefly.com/blog/window-management-software-2026-fancyzones-displayfusion-aquasnap-rectangle-moom); [dev.to](https://dev.to/kasuken/the-reason-why-i-felt-in-love-with-microsoft-powertoys-4p7h)). RibbonWin's automatic arrangement answers exactly that. Coexistence still matters. FancyZones users fight Win+Arrow overrides ([PowerToys #13162](https://github.com/microsoft/PowerToys/issues/13162)), and reviewers warn that running two window managers causes erratic resizing ([Unstore](https://unstore.io/discover/best-apps-for-window-management-desktop/)). PowerToys Workspaces cannot restore snapped state, and windows visibly launch and then jump into place ([MS Learn](https://learn.microsoft.com/en-us/windows/powertoys/workspaces)). A RibbonWin workspace that relaunches apps directly into strip order would fill a gap Microsoft's own tool admits to. In 2026 PowerToys also shipped Alt-drag move and resize (Grab And Move) and a same-app switcher on Alt+` (Window Hopper) ([0.99](https://devblogs.microsoft.com/commandline/powertoys-0-99-is-here-new-monitor-controls-easier-window-management-and-dock-upgrades/); [0.101](https://devblogs.microsoft.com/commandline/powertoys-0-101-is-here-window-hopper-insider-updates-and-command-palette-compact-mode/)). RibbonWin's defaults should avoid both chords.

On the Mac, paid snapping apps lose users over reliability rather than features. Magnet reviewers say it "forgets the windows settings each time I restart" and doesn't relaunch after a reboot ([App Store](https://apps.apple.com/ca/app/magnet/id441258766?mt=12)). Swish users praise its intuitive gestures but want customisable grids and complain that it lags new OS releases ([Product Hunt](https://www.producthunt.com/products/swish/reviews)). Several patterns recur across the sticky Mac apps:

- a live preview before committing an action ([Loop](https://github.com/MrKai77/Loop))
- repeat-to-cycle sizes ([Rectangle](https://github.com/rxhanson/Rectangle))
- layouts that apply automatically when a display connects ([Rectangle Pro](https://rectangleapp.com/pro))
- stash-at-edge windows that slide out when the cursor reaches the edge ([Rectangle Pro](https://rectangleapp.com/pro))
- per-gesture toggles with a short built-in tutorial ([Swish](https://highlyopinionated.co/swish/))

Mac Ribbon itself, which RibbonWin ports, spent its first nine releases almost entirely on gesture feel and multi-monitor fixes ([changelog](https://meetribbon.app/changelog)):

- turning finger swipes off by default, so the OS's own gestures were not taken over
- rejecting resting fingers and jitter
- a fling model based on recent samples
- no fake mouse moves that steal focus
- moving windows back when macOS relocates them to another display

Those are the areas where RibbonWin users will also judge quality first.

## Prioritized recommendations: orientation and robustness first, power features later

Effort ratings below are judgement calls for a solo developer working in the existing WPF/Win32 codebase, not measured estimates. "New" means the item is not on docs/ROADMAP.md. "Roadmap" means the research supports raising its priority or shaping how it is built.

| Priority | Recommendation | Status | Evidence of impact | Effort |
|---|---|---|---|---|
| **P0** | Position indicator: a thin bar or tray-icon badge showing columns off-screen left and right | New | Top scrolling-WM complaint; PaperWM's position bar; GlazeWM #891 tray indicator (16 votes) | Low |
| **P0** | Strip overview, opened by a four-finger swipe or a hotkey, with DWM thumbnails in strip order | Roadmap #6, raise | "Worth the upgrade" because it fixes getting lost; LeopardWM, wiri, niri and Paneru all have one | Medium |
| **P0** | Built-in rules for known troublemakers (elevated/Task Manager, UWP frames, password managers, games and fullscreen, VMs/RDP), shown in Settings with one-click float or ignore | Extends roadmap #4 | Most common Windows tiler complaint; FancyZones documents a long "can't be zoned" list | Medium |
| **P0** | Minimum-size apps fix, plus a test matrix (Task Manager, Settings, Electron, Bitwarden, large-min-width apps) | Roadmap #1 | Komorebi #1785/#1783, LeopardWM #212 | Medium |
| **P0** | "Put all windows back on-screen" tray item, and frames restored on quit | New (partly covered by crash recovery) | LeopardWM's panic-revert and release-all; Ribbon restores frames on quit | Low |
| **P1** | Centring modes (never / always / on-overflow) and centring of a single column | Roadmap "smaller touches", raise | Lone window stuck left on ultrawides; LeopardWM and niri have it | Low |
| **P1** | Strip persistence across monitor attach/detach, sleep, resolution change and restart; a per-monitor default width | Partly new | Komorebi #989, GlazeWM #79 and v3.10.0, LeopardWM #213/#223, Magnet reviews | Medium–High |
| **P1** | Float toggle plus a scratch layer for chat and music apps, summoned and hidden by one key | Float is roadmap #5; scratch layer is new | Explicit HN request; PaperWM, LeopardWM | Low–Medium |
| **P1** | Stacks as visible tabs that persist across restarts; a cycle-within-stack key | Roadmap, raise | GlazeWM's top two requests (94 and 56 votes); LeopardWM persists tabs | Medium |
| **P1** | Conflict detection: PowerToys FancyZones Win+Arrow override, Grab And Move, AltSnap, AquaSnap, DisplayFusion snapping; yield the Snap bar and Snap Assist on managed windows | New | FancyZones conflicts; reviewers warn against running two window managers; LeopardWM disables Snap Layouts | Low–Medium |
| **P1** | Gesture-setting deep link in the tour (open the touchpad settings page and detect the change live) | Improvement | LeopardWM leaves this manual; it is a key friction at first run | Low |
| **P2** | Quick switcher scoped to strip, monitor or app, with a delayed UI so a quick tap is instant | Roadmap #3 | niri's Alt-Tab design; PowerToys Window Hopper | Medium |
| **P2** | Hold-to-show shortcut and gesture cheat sheet, with per-gesture toggles and animated demos in Settings | Roadmap #8, extend | PowerToys Shortcut Guide pattern; Swish's toggles and tutorial; komorebi #18 | Low |
| **P2** | Repeat-to-cycle widths, jump to column N, full-width toggle, maximize-to-edges that stays in the strip | Roadmap smaller touches | Rectangle, Loop, niri 25.11 | Low |
| **P2** | Named workspaces that relaunch apps into strip order with their widths | Roadmap #7 | Fills PowerToys Workspaces' "no re-snap" gap | High |
| **P2** | Auto-apply a preset or workspace when a display or dock connects | New | Rectangle Pro's display triggers | Medium |
| **P3** | Edge peek: off-screen columns show a sliver and slide in on cursor contact | New | Ribbon's sliver; Rectangle Pro and Loop stash | Medium |
| **P3** | Dim unfocused columns or add an optional focus border; animation-off and reduced-motion options | New | DisplayFusion dimming; LeopardWM is battery- and reduced-motion-aware; HN complaints about distracting animation | Low–Medium |
| **P3** | URI scheme or small CLI plus settings export/import | New | Loop's `loop://`; PowerToys CLIs; every Windows tiler has IPC | Medium |
| **P3** | Virtual-desktop awareness: one strip per Windows desktop, remembered | New | FancyZones forgets per-desktop layouts (#6967); komorebi #505 | High |

Three items are deliberately left out. RibbonWin should not replace the taskbar or shell: Seelen UI's tracker shows the cost in BSODs and Explorer-restart breakage ([Seelen issues](https://github.com/eythaann/Seelen-UI/issues)). It should not add a full text-config power layer, which is LeopardWM's and komorebi's ground. And it should not attempt multi-row workspaces before the overview exists, because extra dimensions make getting lost worse.

## Store mechanics and onboarding convert installs into habits

Several retention levers need little feature work.

**Onboarding.** NN/g's test of 70 users found that people who read slide-deck tutorials did no better (91% vs 94% task success) and rated tasks harder ([NN/g](https://www.nngroup.com/articles/mobile-tutorials/)). It recommends contextual "pull" help, while allowing tutorials for genuinely novel interaction models when they are interactive and can be replayed ([NN/g](https://www.nngroup.com/articles/onboarding-tutorials/)). RibbonWin's welcome tour should therefore have the user perform each swipe with live feedback, and it should be replayable from the tray. One-time contextual hints can follow later. For example, after a user has scrolled several windows off-screen, a single hint can point to the overview or the switcher.

**Rating prompt.** Use `RequestRateAndReviewAppAsync` only after sustained use. Microsoft's sample skips the prompt if the user was asked in the last three months and only re-prompts between version changes. Store policy requires every rating to reach the Store whatever star the user picks, so prompts cannot be gated on happy users ([MS Learn](https://learn.microsoft.com/en-us/windows/uwp/monetize/request-ratings-and-reviews)). A separate, clearly labelled "Send feedback to the developer" link gives unhappy users somewhere to go other than a one-star review.

**What's New.** After Store auto-updates, use a quiet badge in the tray flyout rather than a modal at launch, following NN/g's warning against "push revelations".

**Notifications.** Keep them almost nonexistent and respect Focus Sessions. Microsoft warns that too many interruptions lead users to turn the channel off ([MS Learn](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-ux-guidance)).

**Usage counters and crash reports.** Any usage counters should stay on the device and drive only hints and rating eligibility. That preserves RibbonWin's no-telemetry promise, and it matches PowerToys, whose diagnostics are off by default ([PowerToys](https://raw.githubusercontent.com/microsoft/PowerToys/main/DATA_AND_PRIVACY.md)). Partner Center already supplies crash and review data without any in-app telemetry.

**Store listing.** Use 5–8 screenshots at 1366x768 or larger with benefit captions, plus a trailer of 60 seconds or less showing the touchpad fling ([MS Learn](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images)). Indie developers report that the Store mainly works as a **trust signal** rather than a reach channel ([HackerNoon](https://hackernoon.com/lite/pc-workman-168-80-downloads-800-hours-and-why-im-building-for-microsoft-store)). That reinforces the case for making signed, self-updating, Store-delivered install the headline difference from LeopardWM.

**Monetization.** If it is ever needed, the low-risk pattern is a free core with an optional supporter add-on that never limits tiling or gestures. Evidence that donations pay is weak ([pixls.us](https://discuss.pixls.us/t/why-isnt-foss-software-being-distributed-trough-microsoft-apple-and-steam-store/21692/2)).

**Caveat.** No public retention, churn or Store-review data exists for any Windows window manager. Reddit threads could not be read. The priorities above should be checked against RibbonWin's own Partner Center reviews and crash reports once 1.0.0 is live.

## Conclusion

The research shifts the question from "which features are missing" to "which failure makes someone uninstall in the first week". For a scrolling strip, the answers are losing a window, an app that refuses to tile, and a layout that falls apart after a monitor change or reboot. Each of these is cheaper to fix than shipping workspaces or rows, and each matters more to a casual Store user than to the power users LeopardWM and komorebi court. Mac Ribbon's own changelog points the same way: early quality is judged on gesture feel and multi-monitor behaviour, not on feature count.

RibbonWin's durable advantage is distribution and defaults, not features. LeopardWM can copy any feature within weeks. It cannot easily become signed, Store-delivered, free of config files and Windows-native in feel without changing what it is. RibbonWin should therefore ship the orientation and robustness tier first, market the trust and zero-setup story explicitly against unsigned GitHub tilers and komorebi's paid licence, and let its own Store reviews decide what comes after.
