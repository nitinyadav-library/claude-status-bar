# Claude Status Bar

A lightweight always-on-top Windows overlay that shows your Claude Code token usage in real time — plan, context window, tokens used/remaining — appearing only when Claude is open.

![Claude Status Bar preview](preview.png)

---

## What it shows

```
● Claude Max   ████████░░░░░░   66.8%  / 200k ctx  │  133.6k  │  3    │  6.2k  │  128.3k  │  ● 66.5k left
                                                       used       in     out      cache       remaining
```

- **Plan badge** — auto-detected from your local Claude Code config
- **Progress bar** — green → amber → orange → red as context fills
- **Live token breakdown** — used / input / output / cache
- **Remaining** — how much context is left this session
- **Smart visibility** — sits just above your taskbar, and only appears while Claude is running
- **Dark & Light modes** — right-click the tray icon to switch

Updates live by reading your local Claude Code session transcripts. No network calls. No accounts. No API keys.

---

## Requirements

- Windows 10 or 11
- [Claude Code](https://claude.ai/code) installed (the desktop or CLI app)
- .NET Framework 4.0 — **already built into Windows, nothing to install**

---

## Install (60 seconds)

1. Download **ClaudeStatusBar.exe** from [Releases](../../releases/latest)
2. Double-click it — the bar appears at the bottom of your screen when Claude is open
3. To auto-start with Windows: add the exe to your Startup folder (`Win + R` → `shell:startup` → drop a shortcut in)

That's it. No installer, no admin rights, no dependencies.

---

## Controls

| Action | How |
|---|---|
| Switch Dark / Light mode | Right-click tray icon → **Switch to Light/Dark Mode** |
| Reset token counts | Right-click tray icon → **Reset Tokens** |
| Show / hide | Double-click tray icon |
| Exit | Right-click tray icon → **Exit** |

---

## How it works

The app reads `~/.claude/projects/**/*.jsonl` — the session transcript files Claude Code writes locally on your machine. It parses the `usage` fields from each assistant message to get accurate token counts.

**No data leaves your machine.** The exe contains zero personal information, no API keys, no account details. Each user's own Claude session data is read from their own local files. The full source is published here so you can verify exactly that before running it.

---

## FAQ

**Does it work with Claude Pro / Claude Free?**
Yes — the plan name and context window are detected from your local Claude config, not hardcoded.

**Does it slow down Claude Code?**
No. It's a separate process that only reads files. Claude Code never knows it's there.

**Does it work on Mac / Linux?**
Not yet — it's a Windows app. A Mac/Linux version may come later.

**Will it break if Claude Code is not running?**
No — the bar simply stays hidden until Claude is open.

**Where are the transcript files it reads?**
`C:\Users\<you>\.claude\projects\**\*.jsonl` — local files only.

---

## Requests, bugs & new features

I actively maintain this app and build the improvements myself, so it stays consistent and reliable for everyone.

**Found a bug? Want a feature? Need it to do something different?**
👉 [Open an issue](../../issues) on this repo, or email me: **nitin03yadav@gmail.com**

Your feedback directly shapes what gets built next. I'd genuinely love to hear how you're using it and what would make it more useful.

---

## License

**Proprietary — free to use, not to modify.** See [LICENSE](LICENSE).

You are free to download and run the app for personal or commercial use, at no cost. The source is published for transparency and security review only — it may not be modified, reused, or redistributed. If you need a change, please reach out (see above) and I'll build it.

© 2026 Nitin Yadav. All rights reserved.

---

*Built to read Claude Code. Shows Claude Code. Made for people who live in Claude Code.*
