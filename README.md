# <img src="icon.png" width="38" alt=""> WWA-monitor

Find active [World Wide Award](https://hamaward.cloud/wwa/award) stations you can still work today. See **where to tune, which mode to use and who you can hear**. WWA-monitor combines HamAward activity with your local decodes and logbooks.

**[Download for Windows or Linux](https://github.com/Ar0xA/WWA-monitor/releases/latest)** · [Quick start](#quick-start) · [Compare with HamAward](#compare-with-hamaward) · [WS and WSJT-X highlighting](#ws-and-wsjt-x-highlighting) · [Troubleshooting](#troubleshooting)

![WWA-monitor RC4 shows II5WWA heard locally on 20 m FT2](screenshot.png)

**Where should I tune?** Start with **20 m FT2** in this example. The green dot means the receiver recently heard **II5WWA**. Hover to see the last message and its age. Click **Heard only** to hide stations reported only online.

**[What’s new in RC4](https://github.com/Ar0xA/WWA-monitor/releases/tag/v1.0.0-rc.4)** · Open scoring rules from Options, shrink the list to size 9 and hover over log warnings to see which contacts need attention. RC4 also improves alerts and keeps worked stations from briefly reappearing during log rewrites.

Made by [PD3AN](https://www.qrz.com/db/PD3AN) · [Report a problem](https://github.com/Ar0xA/WWA-monitor/issues)

## Quick start

1. **Download and extract** the [latest release](https://github.com/Ar0xA/WWA-monitor/releases). Choose **x64** for most Intel or AMD computers, or **ARM64** for Windows on Arm or 64-bit ARM Linux. Run `WWA-monitor.exe` on Windows or `./WWA-monitor` on Linux. The .NET runtime is included.
2. **Check your logs** in **Options → Log files**. Confirm the detected WS or WSJT-X files. Use **Add files** to include other loggers. Select logs for the same hunter callsign.
3. **Choose your shortcuts** in **Options → Bands & modes**. Pick the bands and modes you use, then click **Save**. Toggle them on the main screen as you operate.
4. **Choose a station.** Start with **By band** to see where to tune. Switch to **By call** to find every active band and mode for a callsign. Click a call to copy it.

| File | What it tells WWA-monitor |
| --- | --- |
| `.adi` or `.adif` | Which contacts you've logged. Multiple logs are combined and duplicates count once. |
| `ALL.TXT` | Which activators your receiver decoded in the last three minutes. Optional for the main list. |

## Sound alerts

In **Options → Bands & modes**, enable **Sound for newly heard unworked activators** and click **Save**. Use **Test sound** to check playback.

![RC4 band and mode settings with the optional sound alert and Test sound button](options.png)

Alerts are off by default. They require a working ADIF log and local decodes. They follow your selected bands and modes and stay silent for tentative signals. You won't get a burst of alerts at startup. A repeat alert requires five minutes of silence for the same call, band and mode. Signals arriving within ten seconds share one alert.

Windows uses a system sound. Linux uses canberra-gtk-play or a freedesktop message sound through paplay or pw-play.

A missing decoder file no longer silences a working receiver. An unavailable ADIF log still pauses alerts because worked status may be incomplete. A contact with missing details can suppress an alert only for the selected hunter and a matching call, UTC day, band and mode, using the fields available.

## Your points

Open **Options → Bands & modes → Scoring rules** to check the points per contact, even if you dismissed the startup notice. SSB has its own row.

![January 2027 scoring rules showing CW at 10 points, SSB at 5, RTTY and PSK at 5, and FT8, FT4 and FT2 at 2](rules.png)

You can browse activity without a log. To enable scoring and worked status, click **Calculate score**, select one or more ADIF files in **Log files**, then click **Save**.

| What you see | What it means |
| --- | --- |
| **Worked status unknown** | No usable ADIF is available. An empty file needs at least one complete contact with a callsign and date. UDP highlighting waits for log data. |
| **0 points** | A log loaded successfully, but no contacts qualify for the selected callsign, band, mode and period. |
| **Partial** | A log is unavailable, a rewrite is in progress or a contact lacks a usable band or mode. Hover over the warning for details. |

**If a log gets shorter**, RC4 keeps the last reading while it waits for the file to stay unchanged for 12 seconds. This gives the logger time to finish rewriting it. A missing or unfinished log can retain its previous contacts for up to 30 seconds within the same UTC day.

**If a contact is incomplete**, hover over the warning to see the callsign, UTC date and missing fields. Correct the band or frequency and the mode or submode in your logger, then save or re-export the file.

The score row shows your callsign, **Today** (UTC) and **Total** (January 2027). Choose **Mixed**, **SSB**, **CW** or **DIGI** and a band to filter both numbers. Choose **Mixed** and **All bands** to return to the overall score. Hover over the numbers for QSO counts. These local estimates do not determine official credit or eligibility for a ranking.

The monitor reads your ADIF station callsign, falling back to the operator field if the station callsign is missing or blank. If it finds several event callsigns, choose one in the score row. This selection also applies to worked status and UDP highlighting. Contacts without either tag are included for a single identity and excluded when several are detected. Check the callsigns beside the files in **Options → Log files**.

The score filters are independent of the live station list. A contact remains in your score after the activator goes off air. Missing logs can give partial totals.

### Compare with HamAward

**Compare** takes a snapshot of your enabled logs. It never uploads contacts or changes your worked status. Choose the method that fits your setup.

| Method | What you need | What it compares |
| --- | --- | --- |
| Manual review | The public HamAward QSO Search page | Callsigns by band and mode across the event |
| Open ADIF… | A January 2027 WWA hunter export from HamAward Premium | Individual contacts by callsign, band, mode and UTC date |

#### Manual review

![RC4 review table with callsigns down the left and a column for each band](comparison.png)

1. Select the callsign, category and band in the score row. Click **Compare**.
2. Click **Open HamAward**, search for your callsign in **QSO Search** and choose the same category and band.
3. Review the tables side by side. The monitor starts with your local contacts. Click a band cell to check or uncheck modes until it matches the website. **My calls** narrows the list to calls in your log or review. Turn it off to add a missing station.
4. Click **Differences** to see what you changed, grouped by band and mode. **Review table** returns to the editable view. Closing the window discards the review.

The screenshots show **192 total points** in the main window and **160 points** in manual review. The main score includes repeat contacts on different UTC days. The manual table counts each call, band and mode combination once across the event.

**Zero differences at the start means the review still matches your local log.** The app does not fetch your online score.

#### Automatic comparison from an export

For an automatic comparison by UTC date, use **Open ADIF…** with your January 2027 WWA hunter export from [HamAward Premium](https://hamaward.cloud/about). The monitor estimates points from the file and lists contacts found only in your logs or only in the export. Uploads can be delayed. Reopen Compare to refresh the local snapshot. Neither method changes your log files or worked status.

## Reading the display

| Indicator or control | Meaning |
| --- | --- |
| Green stripe and **●** | Your receiver heard the marked call on this band and mode within the last three minutes. Hover for the message, age, frequency, signal and UTC time. |
| **CQ** | The latest local message from the activator was a CQ. |
| **Amber ?** | Tentative local decode. Check the call before replying. The UDP highlighting option is separate. |
| Plain callsign | HamAward reports activity, but there's no recent local decode for this combination. |
| **Heard only** | Show only recent local decodes. |
| **Show worked** and **✓** | Bring back active combinations already logged today. A tick marks each one. |

The main window remembers its size and position when you close it. At startup, **OK** closes the January 2027 rules notice for this session. **Don’t show again** dismisses it for this edition.

Use **A− / A+** to change list text size from 9 to 24. Click the number to reset it to 14. **Pin** keeps the window on top. Switch between light and dark themes in **Options → Bands & modes**.

## WS and WSJT-X highlighting

**Black text on bright yellow** in Band Activity means the activator is still unworked today on the decoder's current band and mode.

![WS Band Activity showing SN2WWA highlighted in yellow on the third CQ line](ws-highlight.png)

In this WS example, **SN2WWA** is the activator calling CQ. Only its callsign is highlighted.

### Set up highlighting

1. In WWA-monitor, open **Options → WS / WSJT-X Highlighting** and enable **Highlight unworked activators in WS and WSJT-X**.
2. Choose the connection that matches your setup.

| Setup | Where the decoder sends UDP | WWA-monitor listening port |
| --- | --- | --- |
| Direct | WS or WSJT-X sends to `127.0.0.1:2237` | **Direct · 2237** |
| GridTracker2 | Keep the decoder connected to GridTracker. Enable **Forward UDP Messages** in GridTracker to `127.0.0.1:2238`. | **GridTracker · 2238** |
| Custom | Use `127.0.0.1` and your chosen destination port. | Enter that port manually. |

3. Enable **Accept UDP requests** in WS or WSJT-X. Save your changes in WWA-monitor.
4. Look under **Connection** for the decoder, band and mode. After a match, it shows the last highlight request sent.

**Include low-confidence decodes (?)** is off by default. Enable it to highlight tentative live decodes too. Check the callsign before replying. Recorded audio stays excluded, and the same worked-today, band, mode and sender checks still apply.

### Does it work outside CQ?

**Yes.** WWA-monitor checks who sent the message. These examples assume SN2WWA is still unworked on this band and mode.

| Decode | Highlight SN2WWA? |
| --- | --- |
| `CQ SN2WWA JO93` | Yes. SN2WWA is calling CQ. |
| `PA0ABC SN2WWA -10` | Yes. SN2WWA is sending a report. |
| `SN2WWA PA0ABC -10` | No. PA0ABC is calling SN2WWA. |
| `CQ WWA PA0ABC JO22` | No. PA0ABC is looking for an activator. |

Turn off **CQ only** to see exchanges as well. The monitor checks each decoder separately using all enabled ADIF logs. Main-window filters do not limit UDP highlighting.

Highlights apply to the latest decode period. Earlier lines keep their colors after you log a contact. The monitor sends only callsign colors. It never changes bands, starts a transmission or edits your logs.

## What counts as worked today?

The [January 2027 WWA rules, sections 4–7](https://hamaward.cloud/wwa/rules) give credit once per **activator, band, mode and UTC day**. After you log 20 m FT8, you can still work the same call on 20 m FT4 or 40 m FT8. All combinations reset at **00:00 UTC**.

| Modes | Points per eligible contact |
| --- | ---: |
| FT8, FT4, FT2 | 2 |
| RTTY, PSK, SSB | 5 |
| CW | 10 |

The event bands are **80, 40, 20, 15 and 10 m**. The **Digital** preset includes FT8, FT4, FT2, RTTY and PSK. Choose **All** to include CW and SSB.

Leave **Hide the entire station after the first contact today** off to see every remaining opportunity. The monitor estimates worked status from your logs. HamAward determines official credit.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| A station appears in WWA-monitor but not in Band Activity | Your decoder may hide messages that still appear in `ALL.TXT`. Check **CQ only**, geographic filters and call lists. Highlighting cannot reveal a hidden line. |
| A station disappears after working it on another band | Disable **Hide stations worked today** and **Hide stations worked before on band** in the decoder. Check the whole-station option in WWA-monitor too. |
| No yellow callsigns | Check the UDP port, **Accept UDP requests** and at least one current ADIF log. In WS, disable **Highlight orange** if it overrides yellow. The connection status confirms a request was sent, not that the decoder displayed it. |
| A logged contact still appears | Check the UTC date, band, mode and selected files. Turn off **Show worked** and allow a few seconds for the logger to save. |
| **Heard only** is empty | Select the active decoder's `ALL.TXT` and check for recent received messages from activators. |

**Check settings** reads saved WS and WSJT-X profiles without changing them. Use **Choose file** for a custom `.ini` or `.conf`, then **Recheck** after saving decoder settings. Unsaved changes may differ. For custom WSJT-X history rules, check **Today (UTC)**, **Receive band** and **Receive mode**.

## Updates and offline use

| Source | Refresh schedule |
| --- | --- |
| Local logs and decodes | About every four seconds. The monitor reads the latest 512 KiB of each enabled `ALL.TXT`. |
| HamAward OnAir | About once a minute. Online results expire after three minutes without a successful refresh. Local decoding continues. |
| [Activator list](https://hamaward.cloud/wwa/teams) | At startup and hourly by default. **Options → Activators** also offers midnight UTC or startup only. |
| GitHub releases | At startup, including betas. **Update now** opens the release in your browser. **Skip this version** dismisses only that release. |

The activator list includes team calls such as **SX27W** that don't end in WWA. Individual operators are excluded. Hover over the footer count for the last check. If validation or download fails, the monitor keeps the last good list. On startup it tries the saved list, its previous backup and finally the bundled list.

To update the app, close it and extract the new archive. Installation is manual. Your settings are stored separately.

<details>
<summary>File locations and privacy</summary>

- Windows searches Local AppData. Linux searches `XDG_DATA_HOME` and `~/.local/share`. Named profiles start disabled.
- Settings and the cached activator list are in `WWA-monitor` under the system application data directory. Removing a file from Options only removes its reference.
- WWA-monitor reads `QSO_DATE`, `CALL`, `BAND` or `FREQ`, `MODE` or `SUBMODE`, and `STATION_CALLSIGN` or `OPERATOR` from ADIF. It never uploads your logs.
- Linux needs X11 or XWayland, fontconfig and the usual .NET system libraries. Windows builds are unsigned.

</details>

<details>
<summary>Build and test from source</summary>

Use a .NET 8 or later SDK from the repository folder.

```sh
dotnet run
dotnet run -- --self-test
dotnet run -- --self-test --online --stress
dotnet publish -c Release -r linux-x64 --self-contained true
```

Other runtime identifiers are `linux-arm64`, `win-arm64` and `win-x64`. The app uses C#, Avalonia and Inter. The light palette follows [DXAdvisor](https://github.com/Ar0xA/DXAdvisor).

</details>

