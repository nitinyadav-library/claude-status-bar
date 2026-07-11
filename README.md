# Claude Status Bar

A lightweight always-on-top Windows overlay that shows your Claude Code token usage in real time — plan, context window, tokens used/remaining — across every app, every window, every session.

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

Updates every 10 seconds by reading your local Claude Code session transcripts. No network calls. No accounts. No API keys.

---

## Requirements

- Windows 10 or 11
- [Claude Code](https://claude.ai/code) installed (the desktop or CLI app)
- .NET Framework 4.0 — **already built into Windows, nothing to install**

---

## Install (60 seconds)

1. Download **ClaudeStatusBar.exe** from [Releases](../../releases/latest)
2. Double-click it — the bar appears immediately at the top of your screen
3. To auto-start with Windows: right-click the system tray icon → **Add to Startup**

That's it. No installer, no admin rights, no dependencies.

---

## Controls

| Action | How |
|---|---|
| Toggle show/hide | **Pause** key, or double-click tray icon |
| Reset token counts | Right-click bar or tray → **Reset Tokens** |
| Move to bottom | Right-click tray → **Position → Bottom** *(coming soon)* |
| Exit | Right-click tray → **Exit** |

---

## How it works

The app reads `~/.claude/projects/**/*.jsonl` — the session transcript files Claude Code writes locally on your machine. It parses the `usage` fields from each assistant message to get accurate token counts.

**No data leaves your machine.** The exe contains zero personal information, no API keys, no account details. Each user's own Claude session data is read from their own local files.

---

## Build from source

If you'd prefer to compile it yourself (recommended for verification):

```powershell
# Windows — .NET Framework 4 csc.exe (built into Windows)
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /target:winexe /optimize+ /out:ClaudeStatusBar.exe `
    /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll `
    ClaudeStatusBar.cs
```

Single source file. No NuGet packages. No external dependencies.

---

## FAQ

**Does it work with Claude Pro / Claude Free?**
Yes — the plan name and context window are detected from your local Claude config, not hardcoded.

**Does it slow down Claude Code?**
No. It's a separate process that only reads files. Claude Code never knows it's there.

**Does it work on Mac / Linux?**
Not yet — it's a Windows WinForms app. Mac/Linux ports welcome via PRs.

**Will it break if Claude Code is not running?**
It just shows 0 tokens until a session starts. No errors.

**Where are the transcript files it reads?**
`C:\Users\<you>\.claude\projects\**\*.jsonl` — local files only.

---

## License

MIT — free to use, modify, share, build on.

---

*Built with Claude Code. Reads Claude Code. Shows Claude Code.*
