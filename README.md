# <img src="icon.png" width="38" alt=""> WWA-monitor

**Find the next WWA station to work.** See which band and mode to try, with stations your radio has heard at the top. Built for the [January 2027 World Wide Award](https://hamaward.cloud/wwa/award) with C# and Avalonia.

[Download for Windows and Linux](https://github.com/Ar0xA/WWA-monitor/releases) · [Report a problem](https://github.com/Ar0xA/WWA-monitor/issues)

![WWA-monitor showing locally heard FT8 and FT2 stations on 40 metres above other active bands](screenshot.png)

The green dots in this example show GB2WWA on both FT8 and FT2, plus IR1WWA on FT8. Choose **Heard only** to focus on signals decoded at your station.

## Updates

At startup the app checks public GitHub releases, including betas. **Update now** opens the release in your browser. Download the matching archive and extract it after closing the old version. **Skip this version** dismisses just that release. A newer release will appear again. The app never installs updates automatically.

## Getting started

Run WWA-monitor.exe on Windows. On Linux, extract the archive and run ./WWA-monitor from a desktop session with X11 or XWayland, fontconfig and the usual .NET system libraries. The releases include .NET 8. Choose ARM64 or x64 to match your processor.

1. Open **Options → Log files**. Confirm the selected WS and WSJT-X files. Use **Add files** to select any number of .adi or .adif files, including exports from other loggers. Repeat for other folders. Use logs for the same hunter callsign. The app combines all checked files. Named profiles are off by default.
2. In **Options → Bands & modes**, choose your quick buttons. **Digital** includes FT8, FT4, FT2, RTTY and PSK. **All** adds CW and SSB. The available bands are 80, 40, 20, 15 and 10 m. Uncheck **Light theme** for dark mode. Save your choices.
3. Toggle the main buttons to narrow the list. Use **By band** to see who is on each band and mode, or **By call** to find every active combination for a station. Click a callsign or combination to copy the callsign, or focus it and press Enter or Ctrl+C. **A− / A+** adjust list text from 11 to 24. Click the number to reset to 14. **Pin** keeps the window on top.
4. Bands and modes with unworked local signals come first. A green stripe marks those bands. Callsigns line up in columns and each mode starts on its own row. The local count shows visible band and mode combinations. A **green dot** means a recent local RX decode from the activator in an enabled ALL.TXT file. Hover for dial frequency, signal and UTC time. An unmarked call means the station is listed by HamAward without a recent local decode. Reception at your location is not guaranteed.

## WS and WSJT-X callsign highlights

In **Options → WS / WSJT-X Highlighting**, enable highlighting and select a loopback UDP port. With GridTracker2, keep WS or WSJT-X sending to GridTracker and use its Forward UDP Messages destination (normally 127.0.0.1 port 2238). For a direct connection, match the output port (default 2237) and make sure no other app occupies it. Enable UDP requests in the receiving app.

Black on bright yellow in the Band Activity pane means a recent decode from an activator unworked today on that exact band and mode. The monitor uses the status of each decoder and enabled ADIF logs independently of the display filters. Leave Hide worked today and the orange Wanted highlight off in WS to avoid conflicts. A filtered decode cannot be made visible by this feature.

The monitor sends only Highlight Callsign messages for the latest period. Earlier lines keep their colors after a contact. No band changes, replies, transmit commands or log edits are sent. The connection status reports sent requests. Neither app acknowledges the rendered color.

## Checking WS and WSJT-X

Click **Check settings** to read saved profiles. **Choose file** adds .ini or .conf files for this check only. **Recheck** reads the latest saved values. The checker never saves radio settings. Running apps may have unsaved changes. Each file is checked for its current profile only.

For a daily reset, disable hiding previously worked stations on the band and including yesterday. Hiding stations worked today resets at midnight UTC but hides the whole callsign. For all scoring opportunities, leave that filter off and let WWA-monitor handle the band and mode. Check custom WWA highlight history separately in the WSJT-X filter editor. Choose Today (UTC), Receive band and Receive mode. Review any CQ-only, geographic or list filters too.

This is a diagnostic for known filter formats. It cannot certify live reception, evaluate every custom condition or confirm a QSO with the award service.

## Scoring and updates

The [2027 rules, sections 4–7](https://hamaward.cloud/wwa/rules) give credit once per UTC day for each activator, band and mode. For example, after a 20 m FT8 QSO, 20 m FT4 and 40 m FT8 remain available. FT8, FT4 and FT2 earn 2 points each, SSB, RTTY and PSK earn 5, and CW earns 10. The optional whole-station filter hides extra opportunities and is off by default.

The count represents active combinations matching your filters. Worked status is estimated from your local ADIF records using QSO_DATE, CALL, BAND or FREQ and MODE or SUBMODE. It resets at 00:00 UTC. Duplicate contacts count once. **Show worked** brings back active matches with a check mark. This is not an official score or confirmation service.

HamAward's public OnAir page is checked about once per minute. A feed outage is marked in the footer and online results expire after three minutes. The website may change. Local detection checks the most recent 512 KiB of each enabled ALL.TXT file, with a three-minute window. Incoming contacts and changes to log files are checked about every four seconds. The app never writes to the logs, uploads them or controls the radio.

On Windows the app searches the Local AppData folder. On Linux it searches XDG_DATA_HOME and ~/.local/share for WS, WSJT-X and named profiles. Preferences are stored in WWA-monitor/settings.json under the system application data directory. Remove in the file list only removes a reference.

## Activator list

At startup and every hour, the app checks the public [HamAward Teams page](https://hamaward.cloud/wwa/teams) for January 2027. Under **Options → Activators** you can view the list and choose hourly, midnight UTC or startup-only checks. Only team callsigns count. Operator callsigns are excluded. Hover over the activator count in the footer to see when the list was checked.

The app validates the event, team count, callsigns and overlap with the original list before replacing its local copy. When the roster changes, the previous list is retained. If the check fails, the app waits until the next scheduled check and continues using its last good list. On startup it tries activators-2027-01.json, its .previous backup, then the original list built into the app. No login or separate download is required.

## Development

Use a .NET 8 or later SDK. From the repository folder run

```sh
dotnet run
dotnet run -- --self-test
dotnet run -- --self-test --online --stress
dotnet publish -c Release -r linux-x64 --self-contained true
```

Other runtime identifiers are linux-arm64, win-arm64 and win-x64. The light palette follows [DXAdvisor](https://github.com/Ar0xA/DXAdvisor). The application uses Avalonia and Inter. The self-test exercises duplicate and multi-logger ADIF input, UTC rollover, sender identification, scoring scope, filter subsets and feed parsing.

