# CompassCal

A lightweight, self-hosted web server that scrapes your work schedule from Dollar Tree Compass Mobile (`compassmobile.dollartree.com`) using Playwright and serves it as an RFC 5545-compliant `.ics` calendar feed.

[![GitHub releases](https://img.shields.io/github/downloads/Jenna1337/CompassCal/total.svg?style=flat)](https://github.com/Jenna1337/CompassCal/releases)
[![Version](https://img.shields.io/github/v/release/Jenna1337/CompassCal.svg?style=flat)](https://github.com/Jenna1337/CompassCal/releases/latest)

## Features

- **Live `.ics` Calendar Feed:** Subscribe to `/calendar.ics` in Apple Calendar, Google Calendar, Outlook, or any other calendar client.
- **Lazy On-Demand Caching:** Caches scraped shifts locally as JSON (`calDump.json`) for 1 hour so calendar polling doesn't repeatedly log into Compass Mobile.
- **Resilient Error Handling:** Falls back to serving your last cached schedule if Compass Mobile is down for maintenance, with a 15-minute retry cooldown and status reporting on the web interface.
- **Self-Contained Setup:** Automatically downloads headless Chromium and its required system dependencies on first run.
- **Cross-Platform:** Runs on Windows, Linux, and macOS.

## Getting Started

### Pre-Built Releases

Download the latest release for your platform from the [Releases](https://github.com/Jenna1337/CompassCal/releases/latest) page, extract it, and run the `CompassCal` executable.

### Running from Source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) (or newer):

```bash
git clone https://github.com/Jenna1337/CompassCal.git
cd CompassCal
dotnet run
```

### First-Run Setup

1. Playwright will automatically download headless Chromium (and install required OS packages via `--with-deps`).
   - *Note for Linux users:* If system libraries are missing on a fresh machine, Playwright may prompt for `sudo` once during initial setup.
2. You will be prompted to enter your Compass Mobile **username** and **password**, which are saved locally to `CompassCal.ini`.
3. Once initialized, the console will print the local IP addresses and port the server is listening on.

## Usage & Endpoints

- **`/`** — Status page showing the last update timestamp, any recent scrape errors, and a direct link to the calendar feed.
- **`/calendar.ics`** — Subscribe to this URL in your calendar app to automatically sync shifts, task assignments, store phone numbers, and store locations.

### Command-Line Options

| Switch | Default | Description |
| :--- | :--- | :--- |
| `--settings-file <path>` | `CompassCal.ini` | Path to the INI configuration file storing credentials and server settings. |
| `--cal-cachefile <path>` | `calDump.json` | Path to the JSON file used to cache scraped shift data. |

*(Enclose paths containing spaces in double quotes `""`.)*

## Privacy & Security

- Your credentials (`CompassCal.ini`) and scraped schedule (`calDump.json`) are stored strictly locally on your machine and never sent anywhere other than `compassmobile.dollartree.com`.
- Because `CompassCal.ini` stores your password in plain text and `/calendar.ics` is unauthenticated by default, avoid exposing the server port directly to the public internet—use a local network, VPN (such as Tailscale), or an authenticated reverse proxy if accessing it remotely.
