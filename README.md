# AVALeaderboard

[![Build](https://github.com/Harlock123/AVALeaderboard/actions/workflows/build.yml/badge.svg)](https://github.com/Harlock123/AVALeaderboard/actions/workflows/build.yml)

A golf game in the style of the 1986 home computer classic Leaderboard, built with .NET 10 and Avalonia UI. You see
each shot from behind the golfer, with the fairway running away to the horizon. Aim, pick a club, and swing with the
three-press meter: one to start the backswing, one to set the power, and one as the marker comes back past the
**snap line**. Early hooks the ball left, late slices it right. Then watch it fly, in the wind, over water and through
the trees. One to four players take turns, with the **leaderboard** after every hole.

## Features

- **Four courses of eighteen holes** (par 72), each laid out in its own style:
  - **Meadowbrook**: wide fairways, a few ponds, a gentle breeze.
  - **Cedar Hollow**: narrow fairways through the woods.
  - **Bluewater Bay**: water on nearly every hole.
  - **Gale Point**: open links with bunkers and a strong wind.

  Every hole has its own shape (straight, dogleg or double dogleg), fairway, rough, greenside and fairway bunkers,
  ponds, trees, a pin position, a wind, and a slope on the green.
- **The view from behind the golfer**: the ground is drawn pixel by pixel in perspective, with mown stripes, sand,
  water, trees and distance haze. The golfer swings with the meter.
- **The three-press swing**: power, then the **snap**. Hit the snap line and the ball flies straight; early, it hooks;
  late (or not at all), it slices. A shot hooks or slices more the further you miss the line.
- **Thirteen clubs and a putter**, from a 240-yard driver to an 85-yard sand wedge. The rough cuts your distance,
  sand smothers everything but the sand wedge, and low shots run on while high ones check up.
- **Wind** pushes the ball in flight. **Trees** stop it dead. **Water** costs a stroke and a drop where it went in.
  **Out of bounds** costs stroke and distance.
- **Putting** on greens that slope, so the ball breaks: read the slope on the map and the roll.
- **Three levels**:
  - **Novice**: no wind, no snap, a slow meter.
  - **Amateur**: some wind and a forgiving snap.
  - **Professional**: full wind, a tight snap, and a quick meter.
- **One to four players**, taking turns with the furthest from the hole playing first, and the best score on the last
  hole teeing off first. The **leaderboard** after every hole, and **the card** at the end, with birdies circled and
  bogeys boxed.
- **9 or 18 holes**. The **ten best rounds** are kept, with arcade-style initials.
- A **map of the hole** in the corner, showing your aim and every player's ball (hold **Tab** for a big one). A
  computer golfer plays a **demonstration** when the title is left alone.
- **Mouse, keyboard or gamepad**. **Any window size**: the screen scales to fit, letterboxed. **Ctrl+S** saves a
  screenshot.
- **Synthesised sound**: the crack of a driver, the click of an iron, a splash, sand, timber, the rattle of the cup,
  applause, and two short original tunes.
- **One self-contained executable** per platform: Windows, macOS and Linux on Intel/AMD and ARM.

## Screenshots

| Title screen | A hole's introduction | On the tee |
|:------------:|:---------------------:|:----------:|
| ![Title screen](Images/AVALeaderboard-title.png) | ![Hole 1 at Bluewater Bay](Images/AVALeaderboard-intro.png) | ![The tee at Cedar Hollow](Images/AVALeaderboard-tee.png) |
| Course, holes, level and players. | The hole from above, its par, length and wind. | Trees on both sides, the flag at 408. |

| The backswing | In the air | The approach |
|:-------------:|:----------:|:------------:|
| ![The backswing](Images/AVALeaderboard-swing.png) | ![A drive in the air](Images/AVALeaderboard-flight.png) | ![An approach through the woods](Images/AVALeaderboard-approach.png) |
| Power filling, the snap still to come. | A full drive into a 12 mph wind at Gale Point. | 189 yards to the pin, a 3 iron in hand. |

| A putt | A birdie | The leaderboard |
|:------:|:--------:|:---------------:|
| ![Lining up a putt](Images/AVALeaderboard-putt.png) | ![A birdie](Images/AVALeaderboard-birdie.png) | ![The leaderboard](Images/AVALeaderboard-leaderboard.png) |
| Eighteen feet, on a sloping green. | In the cup. | Four players after three holes. |

| The card | A best round | The best rounds |
|:--------:|:------------:|:---------------:|
| ![The card](Images/AVALeaderboard-card.png) | ![Entering initials](Images/AVALeaderboard-initials.png) | ![The best rounds](Images/AVALeaderboard-records.png) |
| Eighteen holes, birdies circled, bogeys boxed. | Three initials for one of the ten best rounds. | The new entry flashes. |

The screenshots are made by the tests, which play the game in a real (headless) window; see [Tests](#tests).

## Download and run

Ready-to-run builds for Windows, macOS and Linux, on both Intel/AMD and ARM, are on the
[Releases page](https://github.com/Harlock123/AVALeaderboard/releases/tag/latest). **Latest build** is rebuilt on
every push to `main`. Each download is one self-contained executable: no .NET install is needed.

| Platform | Archive |
|---|---|
| Windows | `AVALeaderboard-win-x64.zip`, `AVALeaderboard-win-x86.zip`, `AVALeaderboard-win-arm64.zip` |
| macOS | `AVALeaderboard-osx-arm64.tar.gz` (Apple silicon), `AVALeaderboard-osx-x64.tar.gz` (Intel) |
| Linux | `AVALeaderboard-linux-x64.tar.gz`, `AVALeaderboard-linux-arm64.tar.gz`, `AVALeaderboard-linux-arm.tar.gz` |

```bash
tar -xzf AVALeaderboard-linux-x64.tar.gz     # or linux-arm64, linux-arm, osx-arm64, osx-x64
./AVALeaderboard
```

On Windows, unzip and run `AVALeaderboard.exe`. On macOS, if Gatekeeper refuses to open it, run
`xattr -d com.apple.quarantine AVALeaderboard` once. Run with `--no-audio` for silence.

**Sound** comes through OpenAL Soft, which is built in for every platform: nothing to install. In a virtual machine
the game detects it and uses a larger audio buffer, so the sound doesn't break up.

**Gamepads** use SDL2, which is bundled for Windows, macOS and Intel/AMD Linux. ARM Linux builds need it installed;
without it the keyboard and mouse still work:

```bash
sudo apt install libsdl2-dev            # Debian / Ubuntu / Raspberry Pi OS
sudo pacman -S --needed sdl2-compat     # Arch / Omarchy
```

## Controls

| Key or mouse | Action |
|--------------|--------|
| **Left** / **Right** (or **A** / **D**), held | Aim (hold **Shift** to turn faster) |
| **Up** / **Down** (or **W** / **S**), mouse wheel, or the ▲▼ buttons | Change club |
| **Space**, **Enter** or **click** | Swing: start, set the power, set the snap |
| **Tab** (held) | The big map of the hole |
| **P** / **Esc** | Pause (Esc while paused goes back to the title) |
| **M** | Mute |
| **Ctrl+S** / **Cmd+S** | Save a screenshot to the Pictures folder |

On the title: **Up** / **Down** choose a line, **Left** / **Right** change it, **Enter** tees off (or click a line).

**Gamepad**: the left stick or D-pad turns the aim (left/right) and changes club (up/down); **A** or the right
trigger swings; **Start** pauses.

**Entering initials**: type letters, or dial with **Up**/**Down** and accept with **Space**; **Enter** finishes.

## The rules

| Club | Carry | | Club | Carry |
|------|------:|-|------|------:|
| Driver | 240 | | 6 iron | 155 |
| 3 wood | 220 | | 7 iron | 145 |
| 5 wood | 205 | | 8 iron | 135 |
| 2 iron | 195 | | 9 iron | 125 |
| 3 iron | 185 | | Pitching wedge | 110 |
| 4 iron | 175 | | Sand wedge | 85 |
| 5 iron | 165 | | Putter | up to 96 feet |

Carries are in yards at full power from a good lie, with no wind.
- **Lies**: from the rough, a club carries 85% (the driver 72%); from sand, 50%, but the sand wedge 90%. The driver
  carries 90% off the fairway.
- **Penalties**:
  - **Water**: one stroke, and a drop on dry ground back where the ball went in.
  - **Out of bounds** (beyond the rough): one stroke, and play again from the same spot.
  - **Ten strokes** on a hole and you pick up.
- **Turns**: whoever is furthest from the hole plays next. On the tee, the best score on the last hole goes first.
- **Scores** are against par for the holes played, and the leaderboard shows each player's total.

## Tests

```bash
dotnet test AVALeaderboard.slnx
```

The engine has no UI and runs in fixed 60 Hz steps, so it plays the same at any frame rate, and a seed always plays
the same round. The tests check:
- The courses: every hole has its tee, a green with the pin, its par's length and par 72 in all, with trees only in
  the rough. The styles differ: woods, water, wind.
- The flight: each club carries its distance on a still day; low shots run and high ones check up; wind; hooks and
  slices; water, out of bounds and trees.
- Putts dropping at the right pace, lipping out when struck too hard, and breaking on a slope.
- The swing meter: three presses for the snap, two for a novice, and a full, sliced swing if left alone.
- Aiming and clubs, and the suggested club.
- Penalties, the turn order and the honour, scoring against par, picking up after ten.
- A nine-hole round to the card and the records.
- The demonstration, the title's choices, pausing, the records table, initials and the sound files.

A computer golfer plays all four courses and must finish within three of par.

The screenshot tests draw the real screen in a headless window, and check that clicks work the title and the swing.
To refresh the README's pictures:

```bash
GOLF_SHOTS=$PWD/Images dotnet test tests/AVALeaderboard.Tests --filter ScreenshotTests
```

`GOLF_BALANCE=1 dotnet test tests/AVALeaderboard.Tests --filter BalanceProbe --logger "console;verbosity=detailed"`
plays each course with the computer golfer and prints the cards. Set `GOLF_LEVEL` (0 to 2) and `GOLF_SPREAD` (how
much its power and snap wander, as a person's do: try 1 or 2).

## Building

```bash
dotnet build AVALeaderboard.slnx
dotnet run --project src/AVALeaderboard
```

Needs the .NET 10 SDK. The sounds are made by `tools/make_sounds.py` (standard-library Python):
`python3 tools/make_sounds.py` rewrites `src/AVALeaderboard/Sounds`.

## Project structure

```
AVALeaderboard/
├── AVALeaderboard.slnx
├── src/AVALeaderboard/
│   ├── Engine/
│   │   ├── GameEngine.cs          # The title's choices, rounds, holes, turns, the swing meter, penalties, scoring
│   │   ├── Course.cs              # Course styles, and each hole: its shape, ground, bunkers, ponds, trees, pin, wind
│   │   ├── Ball.cs                # Clubs, and the physics: flight, wind, hook and slice, trees, bounce, roll, the cup
│   │   ├── AttractPilot.cs        # The computer golfer (demonstration and tests)
│   │   ├── RecordTable.cs, InitialsEntry.cs
│   │   ├── InputHandler.cs, ControllerManager.cs  # SDL2 gamepads
│   │   └── SoundManager.cs        # Effects and tunes through OpenAL
│   ├── Audio/                     # The OpenAL engine (from the author's AVABand)
│   ├── Models/Geometry.cs         # Yards on the ground and in the air
│   ├── Views/                     # The 3D view, the panel, maps, title, leaderboard, card and records
│   └── Sounds/                    # The synthesised effects and tunes
├── tests/AVALeaderboard.Tests/    # Gameplay and screenshot tests, and the balance probe
├── tools/make_sounds.py
└── Images/                        # Screenshots
```

## About and licence

AVALeaderboard © 2026 Lonnie Watson, under the [MIT License](LICENSE). It is a fan-made game in the style of a home
computer classic. Its courses, drawings, sounds and tunes are its own. It is not affiliated with or endorsed by the
owners of the original.

Bundled components keep their own licences: the VT323 font (SIL Open Font License 1.1, by Peter Hull;
`src/AVALeaderboard/Assets/Fonts/VT323-OFL.txt`), OpenAL Soft (LGPL-2.0-or-later; loaded as a separate library;
`src/AVALeaderboard/Audio/native/COPYING-openal-soft.txt`), and the MIT-licensed Avalonia, Silk.NET, NVorbis, NLayer
and SDL2-CS (with SDL2 under the zlib licence).
