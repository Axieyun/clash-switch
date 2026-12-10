# Clash Switch

**After you connect, align your local environment to where the exit is — and check every place that leaks your real identity.**

[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D4?logo=windows&logoColor=white)](#)
[![.NET](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?logo=dotnet&logoColor=white)](#)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Release](https://img.shields.io/badge/release-v1.7.0-blue)](https://github.com/Axieyun/clash-switch/releases/latest)
[![PowerShell](https://img.shields.io/badge/PowerShell-5.1+-blue)](https://docs.microsoft.com/powershell/)

[中文](README.md) | **English**

![Screenshot](docs/screenshot.png)

---

## What it does

Your proxy works, but five things still give you away:

| Problem | Consequence | What this tool does |
|---|---|---|
| **DNS leaks** | Your ISP sees every domain you visit | IP-based encrypted DoT + fixes Windows multi-homed resolution |
| **WebRTC leaks** | Pages get your real public IP | Writes Chrome/Edge enterprise policy — measured: ICE candidates 6 → 0 |
| **Timezone mismatch** | IP says Japan, clock says Beijing | Aligns to exit timezone (170 mappings) |
| **Language mismatch** | IP says Korea, sites serve Chinese | Aligns to exit language (143 mappings) |
| **TUN fake-enabled** | Config says on, adapter never created | Consistency check names the problem |

## Features

> **About the IP addresses in this document**
>
> Every node IP, exit IP and resolver IP below is a **placeholder**, rewritten to
> the RFC 5737 documentation ranges (`192.0.2.x` / `198.51.100.x` / `203.0.113.x`).
> Real node addresses are credential-grade secrets and are not published.
>
> Only public DNS (`1.1.1.1` / `8.8.8.8` / `223.5.5.5` …) is left as-is — that is
> product configuration, not anyone's privacy.

**Core**

- **Global TUN mode** — zero-domestic DNS + TUN/gvisor + timezone/language alignment, one click
- **Local direct mode** — TUN off + domestic DNS + Beijing timezone + Chinese browser
- **WebRTC protection** — five tiers, defaults to `disable_non_proxied_udp` (measured effective)
- **Continuous monitoring** — checks key state every 30s–15min, reports only, never modifies
- **Single-item restore** — four independent buttons to roll back one thing at a time
- **Consistency check** — distinguishes "TUN healthy" from "config says on but adapter missing"

**Exit-IP profiling — two independent sources, cross-checked**

- `ip-api.com` + local rules (rDNS keywords, built-in ASN table, Tor exit list)
- **Scamalytics** — fraud score 0–100, datacenter / server / VPN / Tor / public proxy,
  five external blacklists (Firehol, IPsum, Spamhaus, IP2ProxyLite, X4Bnet), connection type
- The two run concurrently (~2 s total) and the **more conservative verdict wins**:
  misjudging an exit costs you the account, over-judging costs one extra switch
- Private addresses are skipped entirely — no request is made

**Diagnostics**

- `--selftest` — read-only check of config integrity, exit detection, timezone/language mappings
- `--ip-risk [ip]` — exit-IP profile from both sources, with a cross-check verdict (exit 2 = high risk)
- `--scamalytics [ip]` — Scamalytics only (second source, for debugging)
- `--webrtc-test` — actually runs headless Chrome to detect WebRTC leaks
- `test-dns-leak.ps1` — local-only DNS leak test, no third-party site needed

**UI**

- **Dual themes** — dark/light switchable at runtime, title bar and tray menu follow
- **System tray** — close minimizes to tray, right-click for quick mode switching
- **Status badges** — rounded pills showing ok / warn / error
- **Animations** — badge color transitions, pulsing monitor dot, button hover feedback
- **Rounded corners** — native DWM on Win11, Region fallback on Win10
- **Tooltips** — every control has one

## Screenshots

| Dark (default) | Light |
|---|---|
| ![](docs/screenshot.png) | ![](docs/light.png) |

Colors from VS Code Dark+ and GitHub Light / Notion — low-saturation neutrals.

---

## Prerequisite: you need a working proxy client first

**This project does not provide any proxy service and does not manage subscriptions.**
It only aligns your local environment (timezone, language, WebRTC, DNS) to wherever
your proxy exits — *after* you are already connected.

So step one is to **install a client**. Two options:

### Option A: download from the official site (recommended)

**<https://clashplus.io>**

| Platform | Link |
|---|---|
| Windows x64 | <https://clashplus.io/ClashPlus-1.2.7-x64-setup.exe> |
| macOS Intel | <https://clashplus.io/ClashPlus-1.2.7-x64.dmg> |
| macOS Apple Silicon | <https://clashplus.io/ClashPlus-1.2.7-arm64.dmg> |
| Android / iOS / Linux | see the official site |

**Pros**: always the latest version, verifiable origin, official distribution
carries no redistribution concerns.
**Cons**: requires access to clashplus.io — which may be unreachable if you
have no proxy yet.

### The chicken-and-egg problem

The only inconvenience: reaching clashplus.io may itself require a working proxy.

**This repo no longer ships an offline installer.** It previously carried a 1.2.6
backup, now removed — it is third-party **closed-source commercial software**
(`All rights reserved`), redistribution grants no license, and it was a 34 MB
unsigned binary.

If you are stuck at this step you can:

- tether through a phone hotspot or borrow a node temporarily, install, then update
- or use any other client you can obtain (see "Supported clients" below)

→ See **[downloads/README.md](downloads/README.md)**

### Other clients work too

Full automation (the "Global TUN mode" that rewrites DNS/TUN config) only works
with **mihomo-kernel clients**: Clash Verge Rev, Clash for Windows, Mihomo Party,
Clash Plus.

With other clients (v2rayN, sing-box, Hiddify…) the timezone alignment, language
alignment and WebRTC protection still work — only the automatic config rewriting
does not.

Open-source clients you can legally redistribute:

- [Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev) — GPL-3.0
- [FlClash](https://github.com/chen08209/FlClash) — GPL-3.0
- [mihomo](https://github.com/MetaCubeX/mihomo) — MIT (kernel)

---

## Two Ways To Use It

### 1. GUI (recommended)

Download **`ClashSwitch.exe`** from the [latest release](https://github.com/Axieyun/clash-switch/releases/latest) and double-click it.

> Changing the timezone and network adapter needs administrator rights.
> If the app starts without them, it offers to relaunch elevated
> (the orange button at the bottom right does the same at any time).

**The exit IP can be hidden.** Click the `隐藏` (Hide) button at the right of the
"Exit IP" row and the address becomes `***.***.***.***`; the button then reads
`显示` (Show). The choice is remembered in
`%LOCALAPPDATA%\ClashSwitch\settings.ini`, so it survives restarts.

Hiding masks only the IP address — **country, city and timezone stay visible**,
so a screenshot or screen share proves the tool picked the right region without
revealing your proxy server. The log and `--selftest` output are masked too.

> The button labels are in Chinese (`隐藏` / `显示`) even though the rest of the
> README is English — the UI itself is Chinese-only.

The window has three sections:

```
┌─ Status ───────────────────────────────────────────┐
│  Clash exe     auto-detected client path           │
│  Config dir    auto-detected config directory      │
│  TUN           on / off (with adapter name)        │
│  DNS           encrypted IP-based / domestic       │
│  TUN stack     gvisor / system / mixed             │
│  Timezone      current zone + UTC offset           │
│  Browser lang  Accept-Language + UI locale         │
│  Exit IP       IP + country + city + timezone [hide]│
└────────────────────────────────────────────────────┘
┌─ Actions ──────────────────────────────────────────┐
│  [ Global TUN ]  [ Local direct ]  [Refresh] [Dir] │
│  □ skip tz  □ skip lang  □ keep UI cn  □ no restart│
│  Manual country: [  ]  (2-letter, e.g. JP/KR/US)   │
└────────────────────────────────────────────────────┘
┌─ Log ──────────────────────────────────────────────┐
│  [1/5] Detecting proxy exit …                      │
└────────────────────────────────────────────────────┘
```

### 2. Command line (for automation)

```powershell
# Status
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Status

# Global TUN
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode proxy

# Local direct
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode local
```

Or double-click **`start.cmd`** for a numeric menu.

**Options**

| Flag | Effect |
|---|---|
| `-NoTimezone` | Leave the system timezone alone |
| `-NoLang` | Leave the browser language alone |
| `-LangHttpOnly` | Change only the HTTP header, keep the Chinese UI |
| `-Lang ja` | Force a specific language |
| `-ManualCountry JP` | Force a country (useful when detection fails) |
| `-NoRestart` | Don't restart Clash |
| `-ClashExe <path>` | Point at a specific Clash executable |

---

## What Each Mode Does

| Item | Global TUN | Local direct |
|---|---|---|
| TUN | On, `stack: gvisor` | Off |
| `auto-route` | On | — |
| Clash DNS | `tls://1.1.1.1` `8.8.8.8` `1.0.0.1` `8.8.4.4` | `223.5.5.5` `119.29.29.29` |
| Adapter DNS | `1.1.1.1, 8.8.8.8` | `223.5.5.5, 119.29.29.29` |
| Adapter IPv6 | Disabled | Enabled |
| **System timezone** | **Follows proxy exit** | **Beijing UTC+8** |
| **Browser language** | **Follows exit country** | **Follows system** |

Execution order:

```
[1/5] Detect proxy exit   IP -> country -> city -> timezone (7 IP + 6 geo sources)
[2/5] Write Clash config  Zero-domestic DNS + TUN + gvisor
[3/5] System settings     Adapter DNS / disable IPv6 / system timezone
[4/5] Browser language    Accept-Language / UI locale
[5/5] Restart Clash       And wait for TUN to come back
```

---

## Why These Settings (Each One Fixes a Measured Bug)

### 1. DNS must use **IP-based** encrypted protocols

```
x  https://dns.cloudflare.com/dns-query     domain-based, must resolve itself first
x  https://doh.pub/dns-query                domain-based + domestic server
v  tls://1.1.1.1                            IP-based, direct TLS
```

A domain-based DoH resolver needs a **plaintext query** to resolve its own hostname
first, and that plaintext query gets hijacked by the ISP before encryption begins.

Measured: a plaintext UDP query to `1.1.1.1` from Jiangsu Mobile was answer-spoofed
as `192.0.2.32`. So the config looked perfect while the leak report still showed
a China Mobile resolver.

IP-based DoT connects straight to the IP — **nothing to hijack**.

### 2. The TUN stack must be `gvisor`

```
system / mixed  ->  routes through Windows TCP/IP -> AV WFP drivers intercept -> all time out
gvisor          ->  user-space stack, bypasses WFP                         -> works
```

Measured with Huorong Security: with `mixed` the TUN adapter was Up, routes were
correct, DNS resolved to fake-ip — but `Get-NetAdapterStatistics` showed **packet
counters stuck at 0** and every connection timed out. `gvisor` fixed it instantly.

If you use another AV (360, Kaspersky, …) and TUN doesn't work, try this first.

### 3. Adapter DNS must be `1.1.1.1`, **never `127.0.0.1`**

```
x  127.0.0.1   loopback doesn't enter TUN; ICS (Internet Connection Sharing)
               answers on port 53 and forwards to the ISP -> leak
v  1.1.1.1     traffic to its port 53 enters TUN and is caught by dns-hijack
```

### 4. Adapter IPv6 must be disabled

AAAA queries go over IPv6, and many routing rules only handle IPv4 — DNS bypasses
the proxy entirely.

### 5. Clash keeps its config in two places

```
%APPDATA%\<client>\
  shared_preferences.json    the real source (when overrideDns=true)
  profiles\<id>.yaml         the subscription (when overrideDns=false)
  config.yaml                GENERATED! Manual edits get overwritten every launch
```

**Subscriptions auto-sync and overwrite the profile**, so the script writes both.

### 6. A Clash launched with admin rights dies when the script exits

`Start-Process` children die with their parent. The script launches Clash through
`explorer.exe` so it escapes the process tree.

### 7. Browser language lives in JSON; the registry is ignored

Measured: writing `HKCU\Software\Google\Chrome\intl.accept_languages` does
**absolutely nothing**.

The real locations:

```
%LOCALAPPDATA%\Google\Chrome\User Data\Default\Preferences
  intl.accept_languages     source of the HTTP Accept-Language header
  intl.selected_languages   must stay in sync

%LOCALAPPDATA%\Google\Chrome\User Data\Local State
  intl.app_locale           UI locale, decides navigator.language
```

And `accept_languages` **must not contain hand-written q-values** (browsers compute
them, and you get duplicates):

```
x  "ja,ja-JP;q=0.9,en;q=0.8"   header becomes ja,ja-JP;q=0.9;q=0.9,...
v  "ja,en-US,en"               header becomes ja,en-US;q=0.9,en;q=0.8
```

---

## Region Support

### Timezone: 170 mappings

Covers the major proxy locations across Asia, Europe, the Americas, Oceania and Africa.

```
Asia     Japan Korea China Hong Kong Macau Taiwan Mongolia Singapore Malaysia
         Thailand Vietnam Indonesia Philippines Brunei Cambodia Laos Myanmar
         India Pakistan Bangladesh Sri Lanka Nepal Bhutan Maldives Afghanistan
         Kazakhstan Uzbekistan Kyrgyzstan Tajikistan Turkmenistan UAE Saudi
         Qatar Kuwait Bahrain Oman Iraq Jordan Lebanon Syria Yemen Palestine
         Israel Turkey Iran Georgia Armenia Azerbaijan Russia (all zones)

Europe   UK Ireland France Germany Austria Switzerland Liechtenstein Netherlands
         Belgium Luxembourg Spain Portugal Italy Malta Greece Cyprus Sweden
         Norway Denmark Finland Iceland Poland Czechia Slovakia Hungary Romania
         Bulgaria Croatia Slovenia Serbia Bosnia Montenegro N. Macedonia Albania
         Russia Ukraine Belarus Moldova Lithuania Latvia Estonia

Americas US (4 zones) Canada Mexico Guatemala Costa Rica Panama Cuba
         Dominican Rep. Puerto Rico Honduras El Salvador Nicaragua Belize Jamaica
         Trinidad Haiti Brazil Argentina Chile Colombia Peru Venezuela Ecuador
         Bolivia Paraguay Uruguay Guyana Suriname

Oceania  Australia (5 zones) New Zealand Fiji PNG Guam New Caledonia Samoa Tonga

Africa   South Africa Egypt Nigeria Kenya Ethiopia Ghana Tanzania Uganda Morocco
         Algeria Tunisia Libya Senegal Ivory Coast Cameroon Mauritius Madagascar
```

**Three fallback layers**: built-in table -> .NET IANA support (Win11 / .NET 6+)
-> keep the current zone and warn.

Every Windows ID was validated against `TimeZoneInfo.GetSystemTimeZones()`.
This caught a real bug: `Europe/Minsk` was mapped to a non-existent
`Minsk Standard Time`; the correct ID is `Belarus Standard Time`.

### Language: 143 mappings

```
JP -> ja    KR -> ko    CN -> zh-CN   HK -> zh-HK   TW -> zh-TW
SG -> en-SG MY -> ms    TH -> th      VN -> vi     ID -> id
DE -> de    FR -> fr    NL -> nl      ES -> es     IT -> it
GB -> en-GB US -> en-US CA -> en-CA   AU -> en-AU  BR -> pt-BR
RU -> ru    TR -> tr    AE -> ar      IL -> he     IN -> en-IN
... (143 total)
```

Change nodes, run once, everything follows.

> Example: with the exit at `198.51.100.11 KR Seoul`, the self-test reports
> `Asia/Seoul -> Korea Standard Time` and `KR -> ko`. One click sets the system
> timezone to Korean time and the browser language to Korean.

---

## Supported Clients

Auto-detected by running process -> common install paths -> registry uninstall keys:

- Clash Plus (MyClash)
- Clash Verge / Clash Verge Rev
- Clash for Windows
- Mihomo Party
- Any mihomo-kernel client using `shared_preferences.json`

Config directory search order:

```
%APPDATA%\Clash Plus\Clash Plus
%APPDATA%\clash-verge
%APPDATA%\io.github.clash-verge-rev.clash-verge-rev
%APPDATA%\mihomo-party
%APPDATA%\Clash for Windows
%USERPROFILE%\.config\clash
```

Override with `-ClashExe <path>`.

---

## Cross-Checking the Exit IP (v4.4)

One source is not a verdict. The app asks two of them at the same time:

| Source | What it contributes |
|---|---|
| `ip-api.com` + local rules | `hosting` / `proxy` / `mobile` flags, ASN, rDNS keywords, Tor list |
| **Scamalytics** | fraud score 0–100, datacenter/server/VPN/Tor/public-proxy, five external blacklists |

Then it takes **the more conservative of the two**.

Real case, `192.0.2.61`:

```
ip-api       -> VPN/proxy, high risk
Scamalytics  -> fraud score 33/100, Tor Exit Node=Yes, listed on Firehol + IPsum
combined     -> critical (local heuristics never identified it as Tor)
```

Two counter-intuitive facts worth knowing:

1. **A low fraud score does not mean you pass AI risk control.** AWS Tokyo scores
   5/100 but is still `Datacenter=Yes` + `Server=Yes`; Claude/ChatGPT treat it as a datacenter.
   So "datacenter/server" is floored at *medium* risk instead of copying Scamalytics' "low".
2. **Score is not the level.** 50 still reads `Medium Risk`. Read the page's own label.

Scamalytics' official API needs a signup, but the public `/ip/{ip}` page is free, has no
auth, and already contains every field of the free tier — so the app scrapes that page.
The full reverse-engineering write-up (endpoint probing, page structure, measured fields,
rate-limit findings, how to repair the parser after a redesign) is in
[docs/scamalytics-reverse-engineering.md](docs/scamalytics-reverse-engineering.md).

---

## Verifying It Works

### DNS leak

Open <https://ip.net.coffee/dns/> and click **Deep Test** (深度测试), not Quick Test.

Pass = "No DNS leak detected" and every row marked correct.

### Language

Open <https://httpbin.org/headers> and read `Accept-Language`.

Or in the console:

```javascript
navigator.language      // should match your proxy country
navigator.languages
```

### Timezone

```powershell
Get-TimeZone | Select Id, BaseUtcOffset
```

### Built-in self-test

```powershell
.\ClashSwitch.exe --selftest
```

Read-only — it changes nothing. Results are also written to `selftest.txt` next to
the exe.

Sample output:

```
[1] Read Clash config
  [OK] outer 15 keys / inner 11 keys
  nameserver: tls://1.1.1.1, tls://8.8.8.8, tls://1.0.0.1, tls://8.8.4.4
  stack:      gvisor

[2] JSON round-trip (memory only, nothing written)
  [OK] nameserver preserved
  [OK] stack identical
  [OK] outer key count unchanged

[3] Exit detection
  [OK] 198.51.100.11  KR Seoul  Asia/Seoul  [ipwho.is]

[4] Timezone mapping
  [OK] Asia/Seoul -> Korea Standard Time

[5] Language mapping
  [OK] KR -> ko

=== Self-test finished, failures: 0 ===
```

---

## Showing a China IP? Check these three lines first

If you are on global TUN but the app reports a mainland-China IP, **the TUN adapter
usually never came up** — the detection is not wrong. The status panel says so
directly:

```
TUN       Config says on, but no adapter was created — restart Clash   ← red
Exit IP   203.0.113.77  CN City-A  Asia/Shanghai                      ← red
          WARNING: mainland China, not proxied
```

and the log spells it out:

```
[!] TUN is enabled in the config, but no TUN adapter exists in the system
    — the Clash core never loaded the new config.
[!] Fix: restart Clash, or toggle TUN off and on in the Clash UI.
[!] TUN is off and the system proxy is off — all traffic is going direct,
    so the exit IP is your real address.
[!] The exit IP is in mainland China (City-A) — the proxy is not in effect.
```

### Why it happens

Clash stores its settings in `shared_preferences.json`, but **the core reads them
only at startup**. If a script (or another tool) rewrites the config while Clash is
already running, the UI may show TUN as enabled while the core still runs the old
state — and no adapter is ever created.

That "config says on, reality says off" state is the most misleading one, which is
why the app calls it out separately.

### How to fix it

In order:

1. **Toggle TUN off and on in the Clash UI** (fastest, no restart)
2. **Quit Clash completely and reopen it** so the core re-reads the config
3. If Clash runs elevated and this app does not, the app reports
   "some processes could not be terminated (access denied)" — restart Clash by hand

Afterwards click Refresh: the `TUN` row should turn green (`on (Clash Plus)`) and the
exit IP should follow your node's country.

### The three numbers used for the check

| Check | Healthy | Broken |
|---|---|---|
| TUN in config | on | on |
| TUN adapter | exists | **missing** ← the problem |
| System proxy | either | off |

All three disagreeing at once means you really are going direct.

---

## FAQ

### "Can't detect exit IP", and the script keeps looping

The script tries 7 IP sources and 6 geolocation sources — all free public APIs that
rate-limit (HTTP 429) under heavy use.

Before v1.0.1, when every source failed the script printed one warning and carried
on: `Set-SystemTimezone` received `$null` and skipped silently, the language step
found no country and skipped too. The run looked like a no-op, so users retried
forever.

Now it **stops and asks**:

```
  [1]  Retry (the network may have just hiccuped)
  [2]  Skip timezone and language, only fix DNS/TUN
  [3]  Specify the country manually, e.g. Japan
  [4]  Exit
```

If you only want the DNS fix, use `-NoTimezone -NoLang` — that path needs no network
lookups at all.

### Can the exit IP be hidden?

Yes. The `隐藏` button masks it as `***.***.***.***` and keeps the country, city
and timezone. The setting persists, and the log plus self-test output are masked
to match.

---

### TUN is on but there's no internet

1. **Switch to the gvisor stack** (already the default)
2. Check your antivirus: Huorong / 360 / Kaspersky network protection intercepts TUN
3. Check for VPN-client LSP hijacking:
   ```powershell
   netsh winsock show catalog | Select-String 'Layered Chain'
   ```

### The timezone didn't change

It needs administrator rights. Right-click the exe (or `start.cmd`) -> Run as
administrator. The GUI also has a "relaunch as administrator" button.

### The browser language didn't change

The browser must be **completely closed** (including the tray) first. The script
closes it automatically and warns if that fails.

Chrome's UI locale can override it — use the "keep UI in Chinese" option to change
only the HTTP header.

### TUN doesn't auto-enable after a restart

Standard behaviour for most Clash clients. Click "TUN Mode" manually.

### `start.cmd` flashes and closes

If you edited the scripts:

- `.cmd` files must use **CRLF** line endings
- `.cmd` files must **not contain CJK characters** (they live in `menu_text.ps1`,
  printed by PowerShell)
- No UTF-8 BOM

Reason: `cmd.exe` reads batch files in the system code page (GBK on Chinese
Windows). UTF-8 Chinese text either garbles or fails to parse, and the window closes
immediately.

---

## Files

| File | Purpose |
|---|---|
| `ClashSwitch.exe` | **GUI** (download from Releases, or build it yourself) |
| `src/ClashSwitch.cs` | GUI source (C# WinForms, single file) |
| `build.ps1` | Build script using Windows' bundled `csc.exe` — installs nothing |
| `assets/icon.ico` | Icon (generated by `build.ps1` on first build) |
| `start.cmd` | CLI menu entry (pure ASCII) |
| `menu_text.ps1` | Menu text |
| `clash_switch.ps1` | CLI core script |
| `install.ps1` | One-line installer |
| `docs/screenshot.png` | UI screenshot |
| `downloads/README.md` | Client download guide (two options + copyright notice) |

---

## Building

Requires .NET Framework 4.x (bundled with Windows 10/11 — nothing to install).

```powershell
.\build.ps1          # writes dist\ClashSwitch.exe
.\build.ps1 -Run     # build and launch
```

The compiler is `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`.

---

## Backup & Rollback

Every change is backed up first:

```
%APPDATA%\<clash dir>\shared_preferences.json.bak-<timestamp>
%LOCALAPPDATA%\...\Preferences.bak
```

Rollback: copy the `.bak` file back and restart the app.

---

## License

[MIT](LICENSE)

## Disclaimer

This tool modifies your system timezone, network adapter settings and browser
configuration. It backs up before every change, but **use at your own risk**.
It does not provide, sell or recommend any proxy service.