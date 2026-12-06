# Clash DNS Leak Fix + Auto Timezone/Language

Fix Clash DNS leaks and auto-align system timezone and browser language to your proxy exit location — in one click.

[![PowerShell](https://img.shields.io/badge/PowerShell-5.1%2B-blue)](https://docs.microsoft.com/powershell/)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-lightgrey)]()
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

> 🌐 [中文文档](README.zh-CN.md) · English

---

## The Problem

You use a proxy. Your traffic goes through it. But:

1. **DNS still leaks** — your ISP knows every domain you visit
2. **Timezone doesn't match** — everything thinks you're in Beijing
3. **Language doesn't match** — sites serve you Chinese while your IP says Japan

This tool fixes all three in one click.

## What It Does

```
[1/5] Detect proxy exit      IP -> country -> city -> timezone
[2/5] Write Clash config     Zero-domestic DNS + TUN + gvisor stack
[3/5] System settings        Adapter DNS / disable IPv6 / system timezone
[4/5] Browser language       Accept-Language / UI locale
[5/5] Restart Clash          And wait for TUN to come back
```

| Item | Proxy mode | Local mode |
|---|---|---|
| TUN | On, `stack: gvisor` | Off |
| DNS | `tls://1.1.1.1` `8.8.8.8` `1.0.0.1` `8.8.4.4` | `223.5.5.5` `119.29.29.29` |
| Adapter DNS | `1.1.1.1, 8.8.8.8` | `223.5.5.5, 119.29.29.29` |
| Adapter IPv6 | Disabled | Enabled |
| **System timezone** | **Follows proxy exit** | **Beijing UTC+8** |
| **Browser language** | **Follows exit country** | **Follows system** |

## Quick Start

1. Download the [latest release](../../releases/latest) or clone this repo
2. **Right-click `start.cmd` → Run as administrator**
3. Choose a number

```
  [1]  Global TUN mode
         Zero-domestic DNS (all IP-based DoT, no leak)
         TUN + gvisor (bypasses AV WFP interception)
         System timezone follows proxy exit
         Browser language follows exit country
  [2]  Local direct mode
  [3]  Refresh status only
  [4]  Global TUN (browser UI stays Chinese)
  [0]  Exit
```

**No dependencies.** Windows PowerShell 5.1 only. No Python, no Node.js.

## Region Support

### Timezone: 170 mappings

Covers major proxy locations across Asia, Europe, the Americas, Oceania and Africa.

```
Asia     Japan Korea China HK Macau Taiwan Mongolia Singapore Malaysia
         Thailand Vietnam Indonesia Philippines Brunei Cambodia Laos
         Myanmar India Pakistan Bangladesh Sri Lanka Nepal Bhutan
         Maldives Afghanistan Kazakhstan Uzbekistan Kyrgyzstan
         Tajikistan Turkmenistan UAE Saudi Qatar Kuwait Bahrain Oman
         Iraq Jordan Lebanon Syria Yemen Palestine Israel Turkey
         Iran Georgia Armenia Azerbaijan Russia (all zones)

Europe   UK Ireland France Germany Austria Switzerland Liechtenstein
         Netherlands Belgium Luxembourg Spain Portugal Italy Malta
         Greece Cyprus Sweden Norway Denmark Finland Iceland Poland
         Czech Slovakia Hungary Romania Bulgaria Croatia Slovenia
         Serbia Bosnia Montenegro N.Macedonia Albania Russia Ukraine
         Belarus Moldova Lithuania Latvia Estonia

Americas US (4 zones) Canada Mexico Guatemala Costa Rica Panama Cuba
         Dominican Rep. Puerto Rico Honduras El Salvador Nicaragua
         Belize Jamaica Trinidad Haiti Brazil Argentina Chile
         Colombia Peru Venezuela Ecuador Bolivia Paraguay Uruguay
         Guyana Suriname

Oceania  Australia (5 zones) New Zealand Fiji PNG Guam New Caledonia
         Samoa Tonga

Africa   South Africa Egypt Nigeria Kenya Ethiopia Ghana Tanzania
         Uganda Morocco Algeria Tunisia Libya Senegal Ivory Coast
         Cameroon Mauritius Madagascar
```

**Three fallback layers**: built-in table -> .NET IANA support (Win11 / .NET 6+) -> keep current and warn.

### Language: 143 mappings

```
JP -> ja    KR -> ko    CN -> zh-CN   HK -> zh-HK   TW -> zh-TW
SG -> en-SG MY -> ms    TH -> th      VN -> vi     ID -> id
DE -> de    FR -> fr    NL -> nl      ES -> es     IT -> it
GB -> en-GB US -> en-US CA -> en-CA   AU -> en-AU  BR -> pt-BR
RU -> ru    TR -> tr    AE -> ar      IL -> he     IN -> en-IN
... (143 total)
```

Change nodes, re-run `[1]`, everything follows.

## Why Each Setting (Every One Fixes a Measured Bug)

### 1. DNS must use **IP-based** encrypted protocols

```
x  https://dns.cloudflare.com/dns-query     <- domain-based, must resolve itself first
x  https://doh.pub/dns-query                <- domain-based + domestic server
v  tls://1.1.1.1                            <- IP-based, direct TLS
```

Domain-based DoH needs a **plaintext query** to resolve its own domain first — and that plaintext query gets hijacked by your ISP.

Measured: a plaintext UDP query to `1.1.1.1` from Jiangsu Mobile got answer-spoofed as `183.207.113.105`.

IP-based DoT connects directly — **nothing to hijack**.

### 2. TUN stack must be `gvisor`

```
system / mixed  ->  traffic goes through Windows TCP/IP -> AV WFP driver intercepts -> all dead
gvisor          ->  user-space stack, bypasses WFP                        -> works
```

Measured with Huorong Security: `mixed` showed the TUN adapter Up, routes correct, DNS as fake-ip, but **packet counters stayed at 0** and every connection timed out. Switching to `gvisor` fixed it instantly.

If you use another AV (360, Kaspersky, etc.) and TUN doesn't work, try this first.

### 3. Adapter DNS must be `1.1.1.1`, **not `127.0.0.1`**

```
x  127.0.0.1   -> loopback doesn't go through TUN, gets caught by ICS on port 53
                  ICS forwards to ISP DNS -> leak
v  1.1.1.1     -> traffic to its port 53 goes through TUN, hijacked by dns-hijack
```

### 4. Adapter IPv6 must be disabled

AAAA queries go over IPv6 and many rules only handle IPv4 — DNS bypasses the proxy.

### 5. Clash config lives in two places

```
%APPDATA%\<client>\
  shared_preferences.json    <- real source (when overrideDns=true)
  profiles\<id>.yaml         <- subscription (when overrideDns=false)
  config.yaml                <- GENERATED! Manual edits get overwritten
```

**Subscriptions auto-sync and overwrite profiles**, so the script writes both.

### 6. Clash launched with admin rights dies when the script exits

`Start-Process` children die with the parent. The script uses `explorer.exe` to detach.

### 7. Browser language lives in JSON; the registry is ignored

Measured: writing `HKCU\Software\Google\Chrome\intl.accept_languages` does **nothing**.

Real locations:
```
%LOCALAPPDATA%\Google\Chrome\User Data\Default\Preferences
  intl.accept_languages     <- HTTP Accept-Language source
  intl.selected_languages   <- must stay in sync

%LOCALAPPDATA%\Google\Chrome\User Data\Local State
  intl.app_locale           <- UI language, decides navigator.language
```

And `accept_languages` **must not contain hand-written q-values** (browsers compute them):
```
x  "ja,ja-JP;q=0.9,en;q=0.8"  -> header becomes ja,ja-JP;q=0.9;q=0.9,...
v  "ja,en-US,en"              -> header becomes ja,en-US;q=0.9,en;q=0.8
```

## Supported Clients

Auto-detected by process / install path / registry:

- Clash Plus (MyClash)
- Clash Verge Rev
- Clash for Windows
- Mihomo Party
- Any mihomo-kernel client using `shared_preferences.json`

Config directory auto-detection:

```
%APPDATA%\Clash Plus\Clash Plus
%APPDATA%\clash-verge
%APPDATA%\io.github.clash-verge-rev.clash-verge-rev
%APPDATA%\mihomo-party
%APPDATA%\Clash for Windows
~\.config\clash
```

Override with `-ClashExe <path>`.

## Command Line

```powershell
# Status
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Status

# Global TUN
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode proxy

# Local direct
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode local

# Options
-NoTimezone          Skip system timezone
-NoLang              Skip browser language
-LangHttpOnly        Only change the HTTP header, keep UI language
-Lang ja             Specify language manually
-NoRestart           Don't restart Clash
-ClashExe <path>     Specify Clash executable
```

## Verification

### DNS leak test

Open <https://ip.net.coffee/dns/> and click **Deep Test** (深度测试), not Quick Test.

Pass = "No DNS leak detected" and every entry shows Correct.

### Language check

Open <https://httpbin.org/headers> and look at `Accept-Language`.

Or in the browser console:

```javascript
navigator.language      // should equal your proxy country's language
navigator.languages
```

### Timezone check

```powershell
Get-TimeZone | Select Id, BaseUtcOffset
```

## FAQ

### Double-click window flashes and closes

If you edited the scripts:

- `.cmd` files must use **CRLF** line endings
- `.cmd` files must **not contain** CJK characters (put them in `menu_text.ps1`)
- No UTF-8 BOM

### TUN is on but there's no internet

1. **Switch to the gvisor stack** (already the default)
2. Check your antivirus: Huorong / 360 / Kaspersky "Network Protection" intercepts TUN
3. Check for VPN-client LSP hijacking: `netsh winsock show catalog | Select-String 'Layered Chain'`

### Timezone didn't change

Requires administrator. Right-click -> Run as administrator.

### Browser language didn't change

The browser must be **completely closed** (including the tray). The script closes it automatically but warns on failure.

Chrome's UI language may override it — use mode `[4]` (`-LangHttpOnly`) to only change the HTTP header and keep the Chinese UI.

### TUN doesn't auto-enable after a restart

That's standard behavior for most Clash clients. Click "TUN Mode" manually.

### "Can't detect exit IP" and the script keeps looping

The script queries up to 7 IP sources and 6 geolocation sources. All of them are
free public APIs, and they rate-limit (HTTP 429) when queried too often.

When every source fails, the script now **stops and asks you what to do** instead
of silently continuing:

```
  [1]  Retry (the network may have just hiccuped)
  [2]  Skip timezone and language, only fix DNS/TUN
         clash_switch.ps1 -Mode proxy -NoTimezone -NoLang
  [3]  Specify the country manually, e.g. Japan:
         clash_switch.ps1 -Mode proxy -ManualCountry JP
  [4]  Exit
```

`-ManualCountry` takes a two-letter ISO code (`JP`, `KR`, `US`, `DE`, `GB`, ...).
The timezone still needs a valid lookup, but the language mapping and country
display work immediately.

If you only want the DNS fix and don't care about timezone/language, use
`-NoTimezone -NoLang` — that path needs no network lookups at all.

## Files

| File | Purpose |
|---|---|
| `start.cmd` | Double-click entry. Pure ASCII, flow control only |
| `menu_text.ps1` | Menu text (PowerShell handles UTF-8) |
| `clash_switch.ps1` | Main script: DNS / TUN / timezone / language / restart |
| `README.md` | This file |
| `README.zh-CN.md` | Chinese documentation |

**Zero dependencies**: no Python, no Node.js. Windows PowerShell 5.1 only.

## Backup & Rollback

The script backs up before every change:

```
%APPDATA%\<clash dir>\shared_preferences.json.bak-<timestamp>
%LOCALAPPDATA%\...\Preferences.bak
```

Rollback: copy the `.bak` file back and restart the app.

## License

MIT — see [LICENSE](LICENSE).

## Disclaimer

This tool modifies your system timezone, network adapter settings and browser configuration. It backs up before every change, but **use at your own risk**. It does not provide, sell or recommend any proxy service.
