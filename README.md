<div align="center">

<img src="docs/assets/logo.svg" alt="Flowmodoro" width="76" height="76" />

# Flowmodoro

**The minimalist floating Flowtime timer for Windows.**  
*Focus for as long as momentum holds. Earn proportional breaks. Keep your screen calm.*

<p>
  <a href="https://github.com/vihaan404/flowmodoro/releases/latest">
    <img src="https://img.shields.io/badge/Download_for_Windows-Flowmodoro--Setup.exe-1D1A16?style=for-the-badge&logo=windows&logoColor=F4EEE3" alt="Download Flowmodoro Setup for Windows" />
  </a>
</p>

<p>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011_(64--bit)-2F6B5A?style=flat-square" alt="Windows 10 / 11 (64-bit)" />
  <img src="https://img.shields.io/badge/Install-No_.NET_or_Admin_Needed-5F7348?style=flat-square" alt="No .NET or Admin Needed" />
  <img src="https://img.shields.io/badge/Privacy-100%25_Offline-C08A26?style=flat-square" alt="100% Offline" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-8A8173?style=flat-square" alt="MIT License" /></a>
</p>

<p>
  <a href="#get-started-in-15-seconds">Download</a> ·
  <a href="#the-floating-hud">Floating HUD</a> ·
  <a href="#minimal-by-default-powerful-on-demand">Modules</a> ·
  <a href="#keyboard-shortcuts">Shortcuts</a> ·
  <a href="#for-developers">Build from Source</a>
</p>

<br />

<img src="docs/assets/dashboard-hero.png" alt="Flowmodoro Dashboard — Washi Ledger, Tasks, Habits, and Focus Trajectory" width="920" />

</div>

---

## Why Flowtime, not Pomodoro?

Traditional 25-minute timers interrupt you right when you finally hit deep focus. **Flowmodoro** adapts to how deep work actually happens:

<table>
  <tr>
    <td width="33%" valign="top">
      <strong>1. Count up, not down</strong><br /><br />
      Start a session and work uninterrupted for as long as your focus holds—whether that's 18 minutes or 95 minutes.
    </td>
    <td width="33%" valign="top">
      <strong>2. Earn proportional rest</strong><br /><br />
      Whenever you naturally finish a block, Flowmodoro calculates your break automatically (<code>5:1</code>, <code>4:1</code>, <code>3:1</code>, or custom). 50m of work earns a 10m break.
    </td>
    <td width="33%" valign="top">
      <strong>3. Native, calm &amp; offline</strong><br /><br />
      A native Windows desktop app crafted like fine stationery. No browser tabs, no sign-ups, no telemetry—all data stays on your PC.
    </td>
  </tr>
</table>

---

## Get Started in 15 Seconds

Built for **64-bit Windows 10 & Windows 11** (`x64`) — no `.NET` install and no Admin password required:

1. Open the [**Latest Release**](https://github.com/vihaan404/flowmodoro/releases/latest) page and download **`Flowmodoro-Setup.exe`**.
2. Run **`Flowmodoro-Setup.exe`** and click **Install** (adds Start Menu search, an optional Desktop shortcut, and launches Flowmodoro when finished).
3. Hover over the floating timer—or press **`Alt + X`** from any app—to start your first Flow session. Right-click the timer anytime to open the Dashboard & Settings.

> [!NOTE]
> **Upgrades & Windows SmartScreen:** Upgrading is just running the new `Flowmodoro-Setup.exe`—it cleanly overwrites the old version and keeps all your history and settings intact. Because Flowmodoro is an independent open-source app without a paid Windows code-signing certificate, Windows may show *"Windows protected your PC"* once on the installer—click **More info** → **Run anyway**.

---

## The Floating HUD

Designed to sit quietly on top of your editor, browser, or PDFs without ever competing for attention. Drag it near any corner or screen edge and it anchors cleanly so expanding drawers never push it off-screen.

<table>
  <tr>
    <td width="46%" align="center" valign="middle">
      <img src="docs/assets/hud-ghost.png" alt="Ghost Mode compact floating pill" width="320" /><br />
      <strong>Ghost Mode</strong><br />
      <sub>Fades into a compact pill the moment your cursor leaves, with a subtle 5-minute progress ring to help beat starting friction.</sub>
    </td>
    <td width="54%" align="center" valign="middle">
      <img src="docs/assets/hud-flow.png" alt="Expanded Flow HUD with Alt+X shortcut" width="420" /><br />
      <strong>Hover to Control</strong><br />
      <sub>Hover reveals your pinned #1 task, earned break readout, and one-tap controls—hovering the action button reveals the <code>Alt+X</code> global shortcut.</sub>
    </td>
  </tr>
</table>

<div align="center">
  <br />
  <img src="docs/assets/hud-tasks.png" alt="Floating HUD with inline task drawer" width="430" /><br />
  <strong>Inline Task Drawer</strong><br />
  <sub>Keep today's priorities right under the clock. Quick-add with Enter, drag to reorder, double-click to edit, or press <code>Shift+Enter</code> to add and jump straight into Flow. If you don't add tasks, it stays completely out of sight.</sub>
</div>

---

## Minimal by Default. Powerful on Demand.

Fresh installs start clean with just the floating Flowtime pill, Ghost Mode, Tasks & Daily Habits, Focus Stats, and tactile audio cues (**Clock Tick** & **Bell Ding**).

Whenever you want stricter accountability or extra workflows, open **Settings → Chapter 0 (`Features & modules`)** and toggle on only what you use:

<div align="center">
  <br />
  <img src="docs/assets/settings-modules.png" alt="Flowmodoro Settings — Chapter 0 Features & Modules" width="880" />
</div>

<br />

| Module | What it unlocks |
| :--- | :--- |
| **Break Vault** | Bank leftover break time when you end a break early, withdraw `+5m` whenever you need extra rest, and track your Vault balance on the HUD & Dashboard. |
| **Overtime / Drift Tracking** | Count overtime (`+MM:SS`) past break expiry instead of returning calmly to Idle—and optionally deduct overtime from your Break Vault. |
| **Center-Screen Drift Takeover** | Choose between **Side Drift** (stays calmly docked where you placed the HUD) or **Center-Screen Takeover** (moves & scales to screen center until you resume work). |
| **Test Arena** | Schedule timed practice quizzes & mock exams with pre-flight portal reminders, launch tracking, and post-session scorecards. |
| **Custom Ambient Soundscape** | Pick any `.mp3`, `.wav`, or `.m4a` track on your PC for looping background audio with a HUD volume drawer and right-click 50% ducking. |
| **Audio Cues & Presets** | Bundled mechanical **Clock Tick** and **Bell Ding**, six synthesized presets, master volume, and custom `.wav`/`.mp3` cue pickers. |

---

## Keyboard Shortcuts

All shortcuts work globally from anywhere on Windows and can be **rebound anytime in Settings → Chapter ii (`Global Hotkeys`)** (with automatic conflict detection if another app already uses a shortcut):

| Default Shortcut | Action |
| :--- | :--- |
| **`Alt + X`** | Start Flow / Take Break / End Break (or Bank to Vault) |
| **`Ctrl + Alt + P`** | Pause / Resume an active Flow session |
| **`Ctrl + Alt + T`** | Toggle Today's Tasks drawer on the HUD |
| **`Ctrl + Alt + D`** | Complete your `#1` uncompleted task |

---

## Privacy & Crash-Safe Storage

Flowmodoro is **100% offline and local-first** with zero Windows Notification Center popups. Putting your PC to sleep or closing the app automatically settles active focus sessions (60 seconds or longer), and active sessions write crash-recovery checkpoints every 30 seconds after the first minute.

All data lives as readable JSON in `%APPDATA%\Flowmodoro\` with atomic writes, rolling `.bak` backups, and automatic crash recovery:
* `settings.json` — HUD anchor position, Ghost Mode opacity, Flow ratio, custom hotkeys, enabled modules, and audio preferences.
* `data.json` — Daily focus history, tasks, recurring habits, and optional Vault / Test Arena records.

---

## For Developers

<details>
<summary><strong>Build, test &amp; publish from source (.NET 8 WPF)</strong></summary>

### Prerequisites
* **OS:** Windows 10 or Windows 11
* **SDK:** [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows Desktop / WPF workload)

### Commands
```powershell
# Clone the repository
git clone https://github.com/vihaan404/flowmodoro.git
cd flowmodoro

# Run the automated xUnit test suite (154 tests)
dotnet test tests/Flowmodoro.Tests/Flowmodoro.Tests.csproj

# Run in development mode
dotnet run --project src/Flowmodoro/Flowmodoro.csproj

# Publish a standalone single-file Flowmodoro.exe (no .NET runtime needed on target PC)
dotnet publish src/Flowmodoro/Flowmodoro.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o publish
```

</details>

---

## License

Distributed under the **MIT License**. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for bundled open-source font notices.
