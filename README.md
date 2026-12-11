# Ehh

A small Windows screenshot tool that lets you capture individual UI elements in Electron apps (Discord, for example) using Windows UI Automation.

![Ehh screenshot](random/credits.png)

**Credits:** Name and logo by `nikoklatova92` on Discord xd

## Usage

- Press `Ctrl + Shift + 2` to open the screenshot tool (you can change the shortcut in the main window).
- Hover over elements to highlight them.
- Use the scroll wheel to move up and down the element tree.
- Left-click to take a screenshot.
- Right-click or press `Esc` to cancel.
- Closing the window sends it to the system tray instead of fully closing the app.

## Building

You'll need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) on Windows.

Run it directly:

```powershell
dotnet run
```

To build a standalone executable and installer, you'll also need [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
.\build-release.ps1
```
