# Fidibo UWP

Native **Windows 10 Mobile / UWP** client for [Fidibo](https://fidibo.com) — email/password login, personal library, and audiobook playback.

Built against the same public API surface as the Fidibo web app (`https://api.fidibo.com`). No WebView, no JavaScript injection.

## Features

- **Auth** — device registration, login prepare, password login, session restore, logout
- **Library** — cover grid of owned titles (3 columns on mobile), load more / refresh
- **Audiobook playback** — native `MediaPlayer`
  - Play / pause / stop
  - Resume from saved position (Stop, app suspend, app restart)
  - Chapter list (فهرست بخش‌ها) and switch chapter
- **RTL Persian UI** styled close to Fidibo’s cream / purple look

## Platform

| Setting | Value |
|--------|--------|
| Target | `10.0.15063.0` |
| Min | `10.0.14393.0` |
| Tooling | Visual Studio **2017** recommended (esp. ARM packaging) |

Do not raise the min/target SDK versions if you need Windows 10 Mobile compatibility.

## Build

Open the solution in Visual Studio 2017 (or later with UWP workload), then:

1. Select platform: **ARM** (device), **x86** / **x64** (emulator / desktop)
2. Configuration: **Debug** or **Release**
3. Deploy to a Windows 10 Mobile device/emulator or local machine

Command line (example):

```bat
msbuild Fidibo_UWP\Fidibo_UWP.csproj /t:Build /p:Configuration=Debug /p:Platform=ARM
```

Use the VS2017 MSBuild path when packaging for ARM if newer VS hits packaging errors.

## Project layout

```
Fidibo_UWP/
├── Views/
│   ├── Auth/           Login start, email, password
│   └── Library/        Library grid + now-playing + chapter modal
├── Services/
│   ├── Api/            HTTP client, endpoints, JSON helpers
│   ├── Auth/           AuthService (session + tokens)
│   ├── Session/        LocalSettings persistence
│   └── Player/         MediaPlayer + progress store
├── Models/
│   ├── Auth/, Device/, Flex/, Library/, Playback/, Session/, Common/
└── Resources/          Shared XAML styles
```

## Architecture

```
UI (XAML)
  → AuthService / FidiboPlayer
      → IFidiboApiClient  (Authorization + Device-Uuid)
          → https://api.fidibo.com
      → Windows.Media.Playback.MediaPlayer
```

- **Auth** owns tokens and device UUID; the player never hardcodes credentials.
- **Player** prepares playback via API, then plays CDN/`stream_link` URLs natively.
- Progress is stored in **LocalSettings** (per content + episode).

## Main API flows

### Login

1. `GET flex/init`
2. `POST identity/device` → `device_uuid`
3. `POST identity/login/prepare` `{ username }`
4. `POST identity/api/v1/auth/login/password` `{ username, password }`
5. Store access / refresh tokens; send `Authorization: Bearer …` and `Device-Uuid` on later calls

### Library

- `GET flex/user/library?sort=newest&offset=0&limit=12`

### Audiobook play

1. `GET userprofile/api/client/v1/users/contents/{contentUuid}/receive`
2. `GET …/contents/{contentUuid}/playlist` → chapters (`episode_uuid`, `title`, `duration_as_seconds`, …)
3. `GET …/contents/{contentUuid}/episode/{episodeUuid}/stream` → `stream_link`
4. `MediaPlayer` plays `stream_link`

Opening the chapter modal uses the in-memory playlist (no extra request). Choosing another chapter only calls the **stream** endpoint again and starts that chapter from the beginning. Play/Pause on the same chapter resumes the current position.

## Usage notes

- Only **audiobook** / **micro_audiobook** items start playback from the library grid.
- Local progress is preferred over server progress when restarting a title.
- Debug logs for the player are prefixed with `[FidiboPlayer]` / `[PlaybackProgressStore]` in the Output window.

## Security

- Do not commit personal tokens, cookies, or stream URLs.
- Tokens live in app **LocalSettings** via `SessionStore`.
- Use a real Fidibo account to sign in; nothing is embedded in the repo.

## Requirements

- Visual Studio 2017+ with **Universal Windows Platform** development
- Windows 10 SDK matching the target/min versions above
- Network (`internetClient` capability)
