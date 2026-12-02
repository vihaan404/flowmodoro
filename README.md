<div align="center">

# Flowmodoro

**A minimalist, floating Windows desktop Flowtime timer & deep-work companion.**  
*Work as long as your focus lasts • Earn proportional breaks • Bank unused rest in your Break Vault*

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-2F6B5A?style=flat-square)](https://microsoft.com/windows)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-1D1A16?style=flat-square)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/License-MIT-C08A26?style=flat-square)](LICENSE)

</div>

---

## Download & Run (Windows 10 / 11)

No coding tools or `.NET` installation required:

1. Go to the [**Latest Release**](https://github.com/vihaan404/flowmodoro/releases/latest) page.
2. Under **Assets**, download **`Flowmodoro.exe`**.
3. Put it in a folder where you want to keep it (e.g. `Documents\Flowmodoro` or your Desktop) and double-click **`Flowmodoro.exe`**.
4. *(First time only)* Because this is an independent open-source app without a paid Windows code-signing certificate, Windows SmartScreen may show *"Windows protected your PC"*. Click **More info** → **Run anyway**.

> **Tip:** Flowmodoro runs quietly in your system tray (bottom-right taskbar). Hover over the floating timer to reveal controls, or right-click it anytime to open the Dashboard & Settings.

---

## Why Flowmodoro?

Traditional Pomodoro timers force you to stop after an arbitrary 25 minutes—often right when you finally enter deep focus. **Flowmodoro** adapts to your natural rhythm:

1. **Count-Up Flow**: Start the timer and stay immersed for as long as your focus holds.
2. **Proportional Breaks**: Whenever you're ready to rest, Flowmodoro calculates your break automatically from your focus time (e.g., at `5:1`, 50 minutes of focus earns a 10-minute break).
3. **The Break Vault**: End a break early or stop a focus session? Unused earned break time is automatically banked into your persistent **Break Vault**. Withdraw `+5m` when you want a longer rest, or let your Vault absorb overtime drift automatically.

Designed with a calm, warm **Japanese stationery** aesthetic (washi paper, sumi ink typography, sage & terracotta accents) so it stays legible without visual clutter.

---

## Features

### Minimal by Default, Powerful When You Want It
Fresh installs start clean with just the floating Flowtime pill, Ghost Mode, Daily Tasks, Focus Stats, and audio cues—no setup wizard and no clutter. Open **Settings → Chapter 0 (Features & modules)** anytime to turn on extra systems:
* **Break Vault** *(optional)*: Bank unused break time into a persistent Vault and withdraw `+5m` during breaks.
* **Overtime / Drift Tracking** *(optional)*: Count overtime past break expiry instead of returning calmly to Idle—with a separate toggle for **Side Drift** vs **Center-Screen Drift Takeover**.
* **Test Arena** *(optional)*: Schedule timed practice quizzes/exams with pre-flight portal reminders and post-session scorecards.
* **Morning Ignition & Perpetual Mode** *(optional)*: Enable `First Blood` morning ignition, `Start with Windows`, or `Non-Neutral Mode` whenever you want stricter accountability.

### Adaptive Floating HUD
* **Ghost Mode**: Fades into a tight, unobtrusive timer pill when your cursor moves away, and smoothly expands on hover (showing the **`Alt + X`** global shortcut right on the main button).
* **Smart Screen-Edge Docking**: Drag the floating pill anywhere on your screen; it anchors cleanly to whichever corner or edge you dock it near so expanding drawers never push it off-screen.
* **Pause & Resume**: Interruptions happen—pause an active `FLOW` session without losing your elapsed time, then resume right where you left off.
* **5-Minute Micro-Commitment Bar**: A subtle progress line across the first 5 minutes of `FLOW` to help beat starting friction.

### Daily Focus Tasks & Recurring Habits
* **HUD Task Drawer**: Toggle today's tasks directly beneath the clock, quick-add inline, double-click to edit, drag to reorder, and pin your `#1` task to the HUD while in `FLOW`.
* **Recurring Daily Habits**: Configure daily habits in the Dashboard so they auto-populate each morning.
* **4:00 AM Local Study-Day Rollover**: Late-night sessions after midnight still count toward the same study day.

### Crash-Safe Persistence & Audio
* **Smart Stop & Exit Protection**: Closing the app or putting your PC to sleep automatically settles active focus/break state so you never lose tracked focus.
* **Rolling Backups & Recovery**: Data is saved atomically in `%APPDATA%\Flowmodoro\` with rolling `.bak` backups and automatic recovery after unexpected shutdowns.
* **Focus Trajectory & Stats**: Real-time metric cards, Focus Trajectory progression chart, daily history, and focus trim tools.
* **Audio Cues & Custom Ambient Soundscape**: Built-in mechanical **Clock Tick** and **Bell Ding** sounds, synthesized presets, custom `.wav`/`.mp3` cue picker, and an optional Ambient Soundscape toggle where you can pick any `.mp3`/`.wav`/`.m4a` track on your PC.

---

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| **`Alt + X`** | Start Flow / Skip Warmup / Take Break / Bank Break Early |
| **`Ctrl + Alt + P`** | Pause / Resume active Flow session |
| **`Ctrl + Alt + T`** | Toggle Today's Tasks drawer on the HUD |
| **`Ctrl + Alt + D`** | Complete the `#1` uncompleted task |

---

## Building from Source

### Prerequisites
* **Windows 10 or Windows 11**
* **[.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (Windows Desktop / WPF workload)

### Commands
```powershell
# Clone the repository
git clone https://github.com/vihaan404/flowmodoro.git
cd flowmodoro

# Run the automated test suite
dotnet test tests/Flowmodoro.Tests/Flowmodoro.Tests.csproj

# Run in development mode
dotnet run --project src/Flowmodoro/Flowmodoro.csproj

# Publish a standalone single-file Flowmodoro.exe (no .NET runtime needed on target PC)
dotnet publish src/Flowmodoro/Flowmodoro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

---

## Privacy & Local Data

Flowmodoro is **100% offline and local-first**—no accounts, no cloud sync, and no telemetry. All settings and focus history live on your PC inside `%APPDATA%\Flowmodoro\`:
* `settings.json` — HUD position, opacity, focus-to-break ratio, motivational text, and audio preferences.
* `data.json` — Break Vault balance, daily focus stats, tasks, habits, and Test Arena history.

---

## License

Distributed under the **MIT License**. See [LICENSE](LICENSE) for details.
