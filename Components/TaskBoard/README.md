# TaskBoard (task table) - new Smart Component

A simple table under the GoFa with two teaching tasks, plus "put the table in front of me" in VR.
Library: `Components\TaskBoard.rslib`. Source: this folder.

## What is on the table
Origin = centre of the robot base on the table top; +X points from the robot to the user.
The user stands at the front edge (X = 800 mm). Table: 1600 x 1000 mm, top at the robot base height (665 mm).

| Thing | Where (mm, table frame) | Purpose |
|---|---|---|
| Blue block 250 x 400 x 80 | X 325-575, Y -200..200 | **Task 1 (MoveL)**: 4 corner pads, numbered 1-4 starting near-left (as seen by the user) |
| Tower 1 (150 high) | X 155, Y 580 (user's right) | **Task 2 (MoveJ)**: red button "1" on top |
| Tower 2 (200 high) | X 677, Y -246 (front left) | button "2" |
| Tower 3 (300 high) | X -48, Y -548 (left, beside the robot) | button "3" |
| See-through wall, 380 high | X 150-800, Y -410..-390 | Between tower 2 and 3: a direct joint move from 2 to 3 swings through it. `ShowWall` hides it |
| Green half ring | 250-800 mm from the robot | Area the robot reaches comfortably (`ShowReachZone`) |
| Status board | behind the table, right of the robot | Corners x/4, buttons x/3, wall, run time |

## How it behaves
- **Teaching (no program running):** a pad or button turns pale yellow when the tool tip is close and
  **yellow** when it is on it (plus a short buzz in the right controller in VR). That is the moment to
  press the add-position button on the robot arm. Buttons sink when touched. Touching the wall turns it orange.
- **Running (e.g. Play in the Wizard):** everything resets at the start of the run. Pads turn **green**
  when touched; buttons turn green when pressed in order 1, 2, 3 (orange = out of order); the wall turns
  **red** if the robot hits it; a blue line draws the tool tip's path (red where it touches the wall).
  Results are written to the Output window and the `Status` property.
- "Running" is read from the station's virtual controller (read only, no login, nothing written).
- The tool tip is the station's **active tool** (Home tab > Tool, e.g. MyTool).
- The wall check uses RobotStudio's collision check on all robots and tools in the station, plus a simple
  check of points along the tool.

## VR placement
- When VR starts (`AutoPlaceInVr`), the view is moved so you stand `StandDistance` (300 mm) in front of
  the table's front edge, in the middle, facing the robot. The virtual floor is put on the real floor.
- **Hold the right thumbstick pressed (clicked in) for 1 second** to do it again, e.g. after you moved
  or turned. You feel a buzz when it happens.
- Only the view moves (RobotStudio's VR root transform, like teleport and the two-grip drag). The robot,
  table and program do not move.
- Why this button: the left controller belongs to the Flexpendant scene and walking. On the right, the
  trigger, grip, A, B and thumbstick directions are already used by RobotStudio, the Flexpendant scene or
  EDU Tools (A = EDU reset, B = EDU info). Pressing the right thumbstick in is used by none of them.
- SteamVR: RobotStudio does not pass the thumbstick press, so there it only places you when VR starts.

## Properties (select TaskBoard in the Layout browser > Properties)
Changes show at once; nothing needs to be rebuilt.

- **Show / remove:** `ShowTable`, `ShowTask1` (block, pads, sign), `ShowTask2` (towers, buttons, label, wall),
  `ShowWall`, `ShowNumbers`, `ShowScoreboard`, `ShowReachZone`, `ShowPathLine`.
- **Texts:** `TextOnBlock`, `TextOnTable`, `TextBoardTask1`, `TextBoardTask2`, `TextBoardHint`.
  Empty = that sign or line is removed. `->` is drawn as an arrow. Long texts are made smaller to fit.
- **Colours:** `ColorTable`, `ColorBlock`, `ColorTowers`, `ColorWall`, `ColorPads`, `ColorButtons`, `ColorTouch`,
  `ColorDone`, `ColorWrongOrder`, `ColorPath`, `ColorReachZone`. Type a colour name (Red, LightBlue, Orange ... any
  letter case), `#FF8800`, or three numbers 0-255 (`255,128,0`). A wrong value is reported in the Output window and
  the normal colour is used. The table legs stay grey; the wall stays see-through.
- **Behaviour:** `AutoPlaceInVr`, `StandDistance`, `TouchTolerance` (15 mm), `SnapToRobot` (set True to put the table
  under the robot again), `PlacedAtRobot`, `Status`.

## Change sizes or positions
Edit `TaskBoard.xml` (parts) **and** the constants at the top of `BoardRuntime.cs` (pads, buttons, wall),
raise the version in `Properties\AssemblyInfo.cs`, back up the old `TaskBoard.rslib` into
`previous_version_x.y.z`, then:
`MSBuild TaskBoard.csproj /p:Configuration=Release` and restart RobotStudio.

## Version 1.1.0 (16 Dec 2026)
Texts, colours and show/hide of every part are now properties in RobotStudio (see Properties). Changing them
redraws the table and keeps the results of the current run. Backup of 1.0.0: `previous_version_1.0.0`.

## Version 1.0.0 (16 Dec 2026)
First version: table, Task 1 block and pads, Task 2 towers, buttons and wall, path line, status board,
VR placement (start + right thumbstick). Built and placement math checked offline; not yet seen in RobotStudio.
