# RobotStudio TaskBoard: MoveL and MoveJ teaching tasks for the GoFa

A simple robot table with two teaching tasks for complete beginners, made for ABB RobotStudio 2025 and
used in VR/MR. The learner teaches the robot by hand (free drive and the add-position button on the
robot arm), builds the program in the FlexPendant **Wizard** app, presses Play, and sees at once whether
the robot did the task.

![The task table under the GoFa robot](Components/TaskBoard_photo.png)

## What is on the table

| Object | Task | What the learner does |
|---|---|---|
| Blue block with 4 numbered white pads on its corners | **Task 1: MoveL** | Teach the 4 corners with linear moves, so the tool goes round the block in straight lines |
| 3 grey towers (150, 200 and 300 mm high), each with a numbered red button | **Task 2: MoveJ** | Teach the buttons 1, 2, 3 with joint moves and press them in this order |
| See-through wall between tower 2 and tower 3 | Task 2 (harder version) | A direct joint move from 2 to 3 swings through it, so the learner has to add a position above it |
| Pale green half ring | Help | The area the robot reaches comfortably |
| Scoreboard behind the table | Help | Corners 0-4, buttons 0-3, wall hit or not, run time |

The table is 1600 x 1000 mm and its top is at the height of the robot's base. The robot stands in the
middle of the back edge, and the learner stands at the front edge.

## What the colours mean

| Colour | When |
|---|---|
| Pale yellow | While teaching: the tool tip is close to a pad or button |
| **Yellow** (plus a short buzz in the right VR controller) | While teaching: the tool tip is on it. Press the add-position button now |
| **Green** | While the program runs: the robot reached it (buttons only in the order 1, 2, 3) |
| **Orange** | A button was pressed out of order |
| Wall turns **red** | The robot hit the wall during the run |
| Blue line | The path of the tool tip during the run (red where it touched the wall) |

Everything is reset when the next run starts. The results are also written to RobotStudio's Output window.

## In VR: the robot in front of you

- **When VR starts** (EDU Tools > Activate VR), the view is moved so that you stand 30 cm in front of the
  table, facing the robot.
- **Hold the right thumbstick pressed in for 1 second** to do it again, for example after you walked or turned.
- Only your view moves. The robot, the table and the taught positions stay where they are.
- This button was chosen because it is free: the left controller belongs to the Flexpendant scene, and
  RobotStudio, EDU Tools and the Flexpendant scene use the other right-hand buttons.

## How and where to change things

### 1. In RobotStudio, without code (texts, colours, show / remove)

In the **Layout** browser, right-click **TaskBoard** and choose **Properties**. Change a value and the
table updates at once. Nothing has to be rebuilt.

| What | Properties | How |
|---|---|---|
| Remove or bring back parts | `ShowTable`, `ShowTask1` (block, pads, sign), `ShowTask2` (towers, buttons, label, wall), `ShowWall`, `ShowNumbers`, `ShowScoreboard`, `ShowReachZone`, `ShowPathLine` | False = removed, True = back |
| Texts | `TextOnBlock` (sign on the block), `TextOnTable` (label on the table), `TextBoardTask1`, `TextBoardTask2` (scoreboard names), `TextBoardHint` (scoreboard bottom line) | Type the new text. Empty = that sign is removed. `->` becomes an arrow. Long texts are made smaller to fit |
| Colours of objects | `ColorTable`, `ColorBlock`, `ColorTowers`, `ColorWall` | A colour name (`Red`, `LightBlue`, `Orange` ...) or three numbers 0-255 (`255,128,0`) |
| Colours of pads, buttons and lines | `ColorPads`, `ColorButtons`, `ColorTouch` (yellow), `ColorDone` (green), `ColorWrongOrder` (orange), `ColorPath`, `ColorReachZone` | Same as above |
| How close counts as touching | `TouchTolerance` | Default 15 mm |
| VR placement | `AutoPlaceInVr`, `StandDistance` | On/off when VR starts; distance in front of the table (300 mm) |
| Put the table under the robot again | `SnapToRobot` | Set to True |

A colour RobotStudio does not understand is reported in the Output window, and the normal colour is used.
The table legs stay grey and the wall stays see-through.

### 2. Moving the whole table

Right-click **TaskBoard** > **Position** > **Set Position** (or set `SnapToRobot` to True). Everything on
the table moves with it.

### 3. Sizes and positions (source files)

Sizes and positions of the objects are not properties yet. They are set in two files in
`Components/TaskBoard/`:

- **`TaskBoard.xml`**: the solid objects, in **millimetres**.
- **`BoardRuntime.cs`**: everything the code draws and checks, in **metres**.

All positions use the table's own frame:
- The origin is the centre of the robot base, on the table top.
- **X** points from the robot to the learner.
- **Y** points to the learner's right, as they face the robot.
- **Z** points up.

| Object | `TaskBoard.xml` (mm) | `BoardRuntime.cs` (m), constants at the top of the file |
|---|---|---|
| Table top and legs | Part `Table`: `SolidBox t=... size="1000,1600,40"` and 4 legs | `TableFrontX` (front edge, used for the VR standing point) |
| Task 1 block | Part `CornerBlock`: `t="325,-200,0" size="250,400,80"` | `BlockX0`, `BlockX1`, `BlockY0`, `BlockY1`, `BlockTop` |
| Corner pads | (drawn by the code) | `PadInset` (distance from the block edge), `PadRadius`, `PadHeight` |
| Towers 1, 2, 3 | Parts `Tower1`-`Tower3`: `SolidCylinder t="x,y,0" radius="40" height=...` | `Towers` (x, y, height of each tower) |
| Buttons | (drawn by the code) | `CapRadius`, `CapHeight`, `CapTravel` (how far a button sinks) |
| Wall | Part `Wall`: `SolidBox t="150,-410,0" size="650,20,380"` | `WallX0`, `WallX1`, `WallY0`, `WallY1`, `WallHeight` |
| Reach zone | (drawn by the code) | `ReachInner`, `ReachOuter` |
| Signs and scoreboard | (drawn by the code) | In `Build()`: `StandingSign(...)`, `FlatLabel(...)` and the scoreboard position `(-0.17, 0.50, 0.42)` |

**Important:** the block, the towers and the wall are in **both** files. If you move or resize one in
`TaskBoard.xml`, change the same numbers in `BoardRuntime.cs` (in metres: 676.6 mm becomes 0.6766).
Otherwise the pads and buttons float where the old object was, and the wall check looks in the wrong place.

After editing, rebuild:
1. Save the station and close RobotStudio.
2. Copy `Components/TaskBoard.rslib` into a folder `Components/TaskBoard/previous_version_x.y.z` as a backup.
3. Raise the version in `Components/TaskBoard/Properties/AssemblyInfo.cs`, for example `1.1.0.0` becomes
   `1.2.0.0`. RobotStudio only loads new code when this number changes.
4. Run `MSBuild Components/TaskBoard/TaskBoard.csproj /p:Configuration=Release`. It ends with
   `Created ...\TaskBoard.rslib`.
5. Open the station again and trust the code when asked.

Do not rename the component (`TaskBoard`), its parts or its properties: the station and the code find
them by name.

### 4. Bigger changes

Some changes go deeper into the code:
- adding or removing a pad, tower or task,
- changing the order rule,
- turning sizes into properties.

These are in `BoardRuntime.cs`: `UpdateTargets()` handles the touch rules, `UpdateWall()` the wall check
and `Build()` the drawing. `Components/TaskBoard/README.md` has the technical notes and the version history.

## How it works (short)

- It is a RobotStudio **Smart Component** with C# code (.NET Framework 4.8, RobotStudio 2025 SDK). The
  ABB LibraryCompiler packs it into one library file, `TaskBoard.rslib`, which the station links to.
- A timer runs 20 times a second inside RobotStudio. Each time it:
  - reads the tip of the active tool (Home tab > Tool, e.g. MyTool) and compares it with the pads and buttons;
  - reads whether a program is running on the station's virtual controller. This is read only: no login,
    and nothing is written to the controller.
- The wall check uses RobotStudio's collision check between the robot or tool and the wall, plus a simple
  check of points along the tool.
- Pads, buttons, numbers, signs, the path line and the scoreboard are temporary graphics attached to the
  table. They are drawn again whenever the station opens, so nothing extra is saved in the station.
- VR placement changes only RobotStudio's VR view (the same thing teleporting does).

## What is in this repository

| Path | Contents |
|---|---|
| `Components/TaskBoard.rslib` | The ready-to-use library (import it in RobotStudio) |
| `Components/TaskBoard/` | Source code (`*.cs`), library definition (`TaskBoard.xml`), property texts (`TaskBoard.en.xml`), project file, icon, technical README |
| `Components/TaskBoard_photo.png` | Photo of the table in RobotStudio |

The RobotStudio station, the virtual controller and the robot program are **not** included.

## Using it

1. In RobotStudio 2025: **Home > Import Library > Browse for Library** > `Components/TaskBoard.rslib`.
2. RobotStudio asks whether to trust the library's code. It is not signed, so choose to trust it.
3. The table places itself under the first robot in the station, with its top at the robot base.
4. Make sure the active tool (Home tab > Tool) is the tool whose tip should touch the pads.
5. Save the station.

## Good to know

- **Not tested in a headset yet.** It has been checked on the desktop only.
- **Meta (Oculus) runtime needed for re-placing in VR.** On SteamVR, RobotStudio does not pass the
  thumbstick press, so the table is only placed when VR starts.
- **The lights do not exist on the real robot.** On the real GoFa there is no table with lights. The tasks
  work the same way, but the feedback is only in the virtual station.
- **Tool.** The virtual robot uses a tool (MyTool, tip about 230 mm from the flange). The real robot has
  no tool, so positions taught in the station do not match the real robot exactly.
- **Arm buttons on the real GoFa** need a safety configuration made with the SafeMove app (the FlexPendant
  shows a message about the Arm-Side Interface buttons).
- The table size (1600 x 1000 mm, top at 665 mm) is a placeholder until the real table is set up.
