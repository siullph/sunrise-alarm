# Sunrise Alarm for Windows

The Windows version of Sunrise Alarm, built for arm64 PCs such as the Surface. The screen is
the light: it starts black and brightens slowly to a color you choose by your wake-up time.
No sound.

## Using it

1. Run `SunriseAlarm.exe`. It needs no installation and nothing else installed.
2. Add an alarm: wake-up time, fade (5 to 60 minutes), repeat days and color.
3. At night, press **Start bedside mode**, leave the lid open and the charger plugged in.
   The screen goes black at the lowest brightness until the sunrise starts.
4. In the morning, move the mouse, touch the screen or press a key. The light fades out and a
   slider appears: right to dismiss, left to snooze for 10 minutes (without the light).

The light stays at full brightness for 30 minutes after the wake-up time, then turns off.

## Good to know

- **A sleeping PC can't run a sunrise.** Windows pauses desktop apps in Modern Standby and gives
  them no dependable way to turn the display on, so bedside mode keeps the PC and its display
  on instead. Closing the lid, pressing the power button or locking the PC (Win+L) stops it.
- On an OLED screen, black is fully dark. An LCD keeps a faint glow.
- White is built in. Save up to 10 named colors from a color wheel or a temperature slider;
  exact RGB and Delete are under the "..." menu. Click a chosen color again to edit it.
- While the light is on, Night Light and the grayscale color filter are switched off. Windows
  has no official way to do that, so a Windows update could break it. Grayscale comes back
  afterwards. Night Light stays off after a real alarm, since it's morning, and its schedule
  turns it on again in the evening. Your brightness is put back too.
- On an external monitor that Windows can't dim, only the color fades.
- Alarms from the Windows Clock app can't be linked: Windows doesn't share them.
- Settings are in `%LOCALAPPDATA%\SunriseAlarm`. "Start with Windows" is a switch in the app.
- The phone-only features (flashlight, volume buttons, Extra dim tile, peak brightness) aren't here.

## Build

Needs the .NET 10 SDK. It also builds on Linux and macOS.

```sh
dotnet test windows/SunriseAlarm.Tests
dotnet publish windows/SunriseAlarm -c Release -r win-arm64 -o out   # win-x64 for Intel and AMD
```

`SunriseAlarm.exe --selftest <folder>` walks the app through a sunrise and saves pictures; CI
runs it on Windows arm64. Pull request builds go to a `windows-pr-<number>` branch and builds of
`main` to the `windows` branch.
