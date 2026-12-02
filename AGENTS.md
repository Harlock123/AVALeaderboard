# AGENTS.md

Notes for anyone, human or AI agent, changing this code. `README.md` covers playing the game, its controls and what
the tests check; this file covers how the code is put together and the rules that keep it working.

## What this is

A golf game in C# on .NET 10 and Avalonia 12, in the style of the 1986 Leaderboard:
- a view from behind the golfer;
- a three-press swing meter (power, then the snap);
- four generated courses of eighteen holes, with wind, water, trees and sloping greens;
- one to four players, a leaderboard after each hole, and three levels.

One self-contained executable per platform (Windows, macOS and Linux, x64 and ARM). Everything is drawn in code
(`Views/`), and the sounds are synthesised by `tools/make_sounds.py`.

## Commands

```bash
dotnet build AVALeaderboard.slnx           # the SDK version is in global.json (10.0.400 or later)
dotnet test AVALeaderboard.slnx            # every test runs headless: no window opens
dotnet run --project src/AVALeaderboard    # play it; --no-audio for silence
GOLF_SHOTS=$PWD/Images dotnet test tests/AVALeaderboard.Tests --filter ScreenshotTests   # refresh the README's pictures
GOLF_BALANCE=1 GOLF_SPREAD=1 dotnet test tests/AVALeaderboard.Tests --filter BalanceProbe --logger "console;verbosity=detailed"
python3 tools/make_sounds.py               # rebuild src/AVALeaderboard/Sounds (standard-library Python only)
```

`Directory.Build.props` sets `TreatWarningsAsErrors`, nullable reference types and implicit usings for every project:
a warning fails the build, so keep it at zero (the xUnit analyzers count too).

## Layout

- `src/AVALeaderboard/Engine/`: the game, with no Avalonia drawing in it. Units are yards and seconds; +Y runs from
  the tee toward the green, and bearings are 0 up the course, clockwise.
  - `GameEngine.cs`:
    - The states: title, hole introduction, address, swing, flight, result, leaderboard, round over, records.
    - The title's choices (`MenuMove`, `MenuChange`, `SetChoices`).
    - Turns (`NextTurn`: furthest from the hole; the honour on the tee).
    - The swing meter (`Press`, `RunMeter`, `SetPower`, `Strike`).
    - Outcomes (`FinishShot`: holing out, water, out of bounds, picking up), and scoring (`ToPar`, `Leaders`).
  - `Course.cs`:
    - `CourseStyle` (the four styles), `Course` (eighteen holes, cached by `Course.Get`).
    - `Hole`: the centre line with its bends, then fairway, rough, green and fringe, bunkers, ponds, trees, the
      pin, the green's slope and the wind. The ground is a one-yard grid, so `Hole.At` is a lookup.
  - `Ball.cs`: `Club` (carries, launch angles, what each lie does), `Shot`, `Flight`, and `Physics.Fly`. That is the
    whole shot in fixed steps: the launch, gravity, wind, the snap's curl, trees, the bounce, the roll (slowing per
    surface, falling with the green's slope) and the cup.
  - `AttractPilot.cs` is the computer golfer. It plans each shot by running `Physics.Fly` (a target, a club, aim and
    power refined until the simulated ball finishes there), then presses the meter as the marker reaches its marks.
  - `RecordTable.cs` (the ten best rounds, lowest first), `InitialsEntry.cs`, `SoundManager.cs`, `InputHandler.cs`
    and `ControllerManager.cs` (SDL2).
- `src/AVALeaderboard/Models/Geometry.cs`: `Vec` (on the ground), `Vec3` (in the air), `Field` (step, gravity),
  `Angles`.
- `src/AVALeaderboard/Views/`:
  - `GameCanvas` fits the fixed 1024×768 screen to the window, runs the 60 Hz timer and turns input into moves.
  - `GameCanvas.View3D.cs` draws the view from behind the golfer. `RenderGround` casts each pixel of a 512×280 picture
    down to the course, and runs only when `GameEngine.ViewVersion` changes. Trees, the flag, the balls and the
    golfer are projected and drawn over it every frame.
  - `GameCanvas.Draw.cs` draws the panel, the meter, the wind and the hole maps (each drawn once and cached).
  - `GameCanvas.Screens.cs` draws the title, the hole introduction, the leaderboard, the card, the records and initials.
- `tests/AVALeaderboard.Tests/`: xUnit v3 with `Avalonia.Headless.XUnit`: gameplay and screenshot tests, and
  `BalanceProbe` (does nothing unless `GOLF_BALANCE=1`).

## Rules that keep it working

- **One physics.** The engine, the computer golfer and the tests all use `Physics.Fly`. The engine computes a shot's
  whole path when the ball is struck and then plays it back. Don't add a second simulation for the view.
- **Fixed steps.** `GameEngine.Update` runs fixed 1/60 s steps and `Physics.Fly` uses the same step, so a seed always
  plays the same round. Courses come from fixed seeds in `Course.Styles`; random numbers come from the engine's
  seeded `_rng` or a hole's own, never `Random.Shared`.
- **Holes stay playable.** Ponds never cover the tee or the pin, trees stand only in the rough, and the centre line
  runs over playable ground all the way to the green. A test checks every hole of every course.
- **Carries are calibrated.** With no wind and power 1, each club carries its `Carry` within 3% (a test checks). If
  you change gravity, launch angles or the flight, keep that true.
- **The view redraws only when it moves.** Bump `ViewVersion` whenever the camera (`ViewFrom`, `ViewBearing`) changes,
  or the picture goes stale.
- **Balance with the probe.** After changing a club, the levels, or a course style, run the balance probe with
  `GOLF_SPREAD` 0 and 1. The gameplay test needs the computer golfer within three of par on every course at
  Professional.
- **SDL under one lock.** `ControllerManager` starts, polls and stops SDL only inside `lock (Sdl)`. The tests create
  many handlers in parallel, and unlocked SDL calls corrupt its heap.
- **Audio.** OpenAL Soft through Silk.NET. `Directory.Build.targets` swaps in the official Windows `soft_oal.dll` from
  `Audio/native/`, which needs no Visual C++ runtime. Every `Sfx` needs a `Sounds/<name>.wav` (a test checks).
- **Tests never touch the player's files.** Records live in the app-data folder (`AVALeaderboard`); tests load the
  table from a fresh folder under the system temp path, and use a silent `SoundManager`.
- **Line endings.** Keep each file's existing line endings (`Engine/ControllerManager.cs` is CRLF).

## Making a change

- Add or update tests with every gameplay change. `dotnet test` must pass, with no warnings.
- If the change shows on screen, refresh the screenshots with the command above, and look at them.
- Update `README.md` (features, controls, the rules and clubs, the test list) to match.
- New sounds go into `tools/make_sounds.py`, not as hand-edited WAV files.

## CI and releases

`.github/workflows/build.yml` builds and tests every push. It then publishes self-contained single-file builds for
win-x64/x86/arm64, linux-x64/arm64/arm and osx-x64/arm64. Every run keeps the builds as workflow artifacts. Only pushes
to `main` replace the assets of the `latest` pre-release, and a `v*` tag makes a proper release. After a release it
asks the portfolio site (Harlock123.github.io) to rebuild, if the `SITE_REFRESH_TOKEN` secret is set.
