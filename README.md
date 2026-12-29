# pc-hand

إيد وعين لوكيل ذكاء اصطناعي على ويندوز، بتشتغل على الشاشات العربية. بلا مفتاح API وبلا موديل خاص فيها: أي وكيل بيقدر يشغّل أوامر على الكمبيوتر بيقدر يستعملها.

*Hands and eyes for an AI agent on Windows, tried on Arabic screens. It has no model and needs no API key: any agent that can run commands can use it. Early release.*

## Build

Uses the C# compiler that ships with Windows. Installs nothing.

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

The build ends by running the rule tests; it must report `failed 0`.

## Use

```
.\hand.exe "open Calculator" "tap Seven" "see"
.\go.ps1 -s seven "open Calculator" "tap Seven" "wait 7"
.\go.ps1 -f seven
```

Names are the ones on your screen, in your language (on an Arabic Windows: `"open الحاسبة" "tap سبعة"`).

| Step | What it does |
|---|---|
| `windows`, `app`, `idle` | what is open, what is in front, when the PC was last used |
| `open NAME`, `in NAME` | bring a window up or start a program; require it to be in front |
| `see [word]`, `read [word]` | list what is on screen with names and positions, or the full text |
| `tap NAME`, `tap id:ID` | a real touch; the same name twice is a stop, not a guess |
| `click`, `right`, `dclick`, `hold`, `double` | mouse and touch variants |
| `type TEXT`, `add TEXT`, `clear` | write in a field and read it back |
| `key COMBO`, `scroll`, `seek NAME` | keys, scrolling |
| `wait NAME`, `gone NAME`, `settle` | wait for the screen instead of sleeping |
| `zoom`, `turn`, `tilt`, `draw`, `drag`, `swipe` | two fingers and paths |
| `shot` | a small picture, only for what has no names |

`go.ps1` puts a whole task in one call: it runs the steps, waits, and prints a short screen. `look` shows the screen in the middle of a task and prints only what is new. `-s NAME` keeps a task that passed its `wait` or `gone` check, `-f NAME` replays it. Typed text is not kept; you give it again at replay.

## Guards

- Steps that look like sending, deleting, paying, signing in, installing or changing settings stop with `NEEDS_APPROVAL`. Run that one step with `--approved` only after the person says yes.
- Password fields, banks, wallets, password managers, sign-in pages and the lock screen are `BLOCKED`.
- It waits while the person is using the mouse or keyboard.

**These guards are a safety net, not a security boundary.** They match words and window names. A dangerous button with an unusual name can pass, and any program running under your account can call the tool, with `--approved` too. Use it only with an agent you watch and trust. See [SECURITY.md](SECURITY.md).

## Known limits

- Tried on one Windows PC with an Arabic interface. Other setups are untested.
- The word list covers Arabic, English and some French. It misses some words, for example `تصفير` (reset to zero).
- `tilt`, dragging files and two screens are not proven.
- `go.ps1` needs a PowerShell execution policy that allows local scripts.

## Measured

On that one PC, tool time only (not the agent's thinking time): six calculator presses with a check, 1.3 s; five tabs of a web app read in one call, 2.2 s.

## Credits

The ideas of returning the screen with every call, batching steps and keeping flows come from reading [Freefall](https://github.com/walidboulanouar/freefall) and [Opensky](https://github.com/saadkamal/opensky). No code was taken from them.

Built with Claude.
