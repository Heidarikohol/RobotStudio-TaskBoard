using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using ABB.Robotics.Math;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Stations;
using ABB.Robotics.RobotStudio.Stations.Forms;
using RobotStudio.API.Internal;

namespace TaskBoard
{
    /// <summary>
    /// The live part of the task table:
    /// <list type="bullet">
    /// <item>Task 1 (MoveL): 4 corner pads on the blue block.</item>
    /// <item>Task 2 (MoveJ): push buttons on towers 1, 2, 3 (in this order), and a wall between towers 2 and 3.</item>
    /// <item>While teaching (no program running) a pad or button turns yellow when the tool tip is on it,
    /// so the user knows when to press the add-position button on the robot arm (plus a short buzz in the
    /// right VR controller).</item>
    /// <item>While a program runs (e.g. Play in the Wizard) pads and buttons turn green when touched, the
    /// wall turns red if the robot hits it, and a line shows the path of the tool tip. Everything is reset
    /// when the next run starts.</item>
    /// <item>A status board behind the table shows the progress.</item>
    /// </list>
    /// Everything drawn here is temporary graphics: nothing is saved in the station except the component.
    /// </summary>
    internal sealed class BoardRuntime : IDisposable
    {
        // ---- Geometry in the component frame (metres). Origin = robot base centre on the table top,
        // +X from the robot towards the user, Z up. Keep in step with TaskBoard.xml.
        internal const double TableFrontX = 0.80;
        private const double BlockX0 = 0.325, BlockX1 = 0.575, BlockY0 = -0.20, BlockY1 = 0.20, BlockTop = 0.08;
        private const double PadInset = 0.025, PadRadius = 0.016, PadHeight = 0.003;
        private const double CapRadius = 0.028, CapHeight = 0.015, CapTravel = 0.010;
        // Tower x, y, height (tower 1 on the user's right, tower 3 on the user's left).
        private static readonly double[,] Towers = { { 0.1553, 0.5796, 0.15 }, { 0.6766, -0.2463, 0.20 }, { -0.0479, -0.5479, 0.30 } };
        private const double WallX0 = 0.15, WallX1 = 0.80, WallY0 = -0.41, WallY1 = -0.39, WallHeight = 0.38;
        private const double ReachInner = 0.25, ReachOuter = 0.80;

        private static readonly Color PathWallColor = Color.FromArgb(255, 40, 40);
        private const double WallOpacity = 90 / 255.0;

        // Defaults of the texts (the same values as in TaskBoard.xml).
        private const string DefTextOnBlock = "TASK 1 \u00b7 MoveL";
        private const string DefTextOnTable = "TASK 2 \u00b7 MoveJ:  1 \u2192 2 \u2192 3";
        private const string DefTextBoardTask1 = "TASK 1  MoveL";
        private const string DefTextBoardTask2 = "TASK 2  MoveJ";
        private const string DefTextBoardHint = "Teach the positions, then press Play in the Wizard";

        internal static readonly List<BoardRuntime> All = new List<BoardRuntime>();
        private static System.Windows.Forms.Timer _timer;

        public SmartComponent Component { get; private set; }

        // ---- Settings
        public bool AutoPlaceInVr { get; private set; }
        public double StandDistance { get; private set; }
        private bool _showWall, _showReach, _showPath;
        private bool _showTable, _showTask1, _showTask2, _showNumbers, _showBoard;
        private string _textOnBlock, _textOnTable, _textBoard1, _textBoard2, _textHint;
        private Color _cTable, _cBlock, _cTowers, _cWall, _cPads, _cButtons, _cNear, _cTouch, _cDone, _cWrong, _cPath, _cReach;
        private string _lookKey;
        private readonly HashSet<string> _badColors = new HashSet<string>();
        private double _tolerance;
        private bool _snapRequested;

        /// <summary>The wall belongs to task 2: it is only there when both are shown.</summary>
        private bool WallOn { get { return _showWall && _showTask2; } }

        // ---- Drawn things
        private bool _disposed;
        private Station _station;
        private bool _built;
        private readonly List<TemporaryGraphic> _gfx = new List<TemporaryGraphic>();
        private readonly List<Target> _targets = new List<Target>();
        private TemporaryGraphic _reach, _wallGlow, _trace, _board;
        private Texture _boardTexture;
        private string _boardText;
        private Part _wallPart;
        private bool _repaint;

        // ---- Run state
        private bool _running;
        private bool _everRan;
        private DateTime _runStart;
        private double _lastRunSeconds = -1;
        private int _nextButton = 1;
        private bool _wallHit, _wallTouching;
        private Vector3 _lastTracePoint;
        private bool _traceTouchingWall;
        private int _tick;
        private readonly List<Mechanism> _mechanisms = new List<Mechanism>();
        private DateTime _mechanismsAt = DateTime.MinValue;
        private bool _collisionCheckFailed;
        private bool _unknownStateReported, _noToolReported;
        private string _lastStatus;

        private enum Look { Idle, Near, Touching, Done, WrongOrder }

        private sealed class Target
        {
            public bool IsButton;
            public int Number;
            public Vector3 Point;            // touch point: top centre of the pad / of the button cap
            public TemporaryGraphic Body, Label;
            public Matrix4 BodyHome, LabelHome;
            public bool Done, WrongOrder;
            public bool WasTouching;
            public Look Shown = (Look)(-1);
            public bool ShownPressed;
            public string Name { get { return (IsButton ? "button " : "corner ") + Number; } }
        }

        public BoardRuntime(SmartComponent component)
        {
            Component = component;
            All.Add(this);
            ReadSettings();
            EnsureTimer();
            VrPlacement.EnsureHooked();
        }

        public Matrix4 Global { get { return Component.Transform.GlobalMatrix; } }

        public static BoardRuntime FirstLiveIn(Station station)
        {
            foreach (BoardRuntime r in All)
            {
                if (!r._disposed && station != null && r.Component.ContainingProject == station) return r;
            }
            return null;
        }

        private static void EnsureTimer()
        {
            if (_timer != null) return;
            // The timer must live on RobotStudio's UI thread (it has the message loop).
            var forms = System.Windows.Forms.Application.OpenForms;
            System.Windows.Forms.Form main = forms.Count > 0 ? forms[0] : null;
            if (main != null && main.InvokeRequired)
            {
                main.BeginInvoke((Action)EnsureTimer);
                return;
            }
            _timer = new System.Windows.Forms.Timer { Interval = 50 };
            _timer.Tick += delegate
            {
                foreach (BoardRuntime r in All.ToArray())
                {
                    try { r.Tick(); }
                    catch (Exception ex) { r.ReportOnce("Update failed: " + ex.Message); }
                }
            };
            _timer.Start();
        }

        // ------------------------------------------------------------------ settings

        public void ReadSettings()
        {
            AutoPlaceInVr = Get("AutoPlaceInVr", true);
            StandDistance = Math.Max(0, Get("StandDistance", 0.3));
            _tolerance = Math.Max(0.003, Get("TouchTolerance", 0.015));
            if (Get("SnapToRobot", false)) _snapRequested = true;

            _showPath = Get("ShowPathLine", true);
            if (_trace != null && !_trace.IsDeleted && _trace.Visible != _showPath)
            {
                _trace.Visible = _showPath;
                _repaint = true;
            }

            // Everything below changes what is drawn: when any of it changes, the table is drawn again
            // (the results of the current run are kept).
            _showWall = Get("ShowWall", true);
            _showReach = Get("ShowReachZone", true);
            _showTable = Get("ShowTable", true);
            _showTask1 = Get("ShowTask1", true);
            _showTask2 = Get("ShowTask2", true);
            _showNumbers = Get("ShowNumbers", true);
            _showBoard = Get("ShowScoreboard", true);

            _textOnBlock = CleanText(Get("TextOnBlock", DefTextOnBlock));
            _textOnTable = CleanText(Get("TextOnTable", DefTextOnTable));
            _textBoard1 = CleanText(Get("TextBoardTask1", DefTextBoardTask1));
            _textBoard2 = CleanText(Get("TextBoardTask2", DefTextBoardTask2));
            _textHint = CleanText(Get("TextBoardHint", DefTextBoardHint));

            _cTable = ReadColor("ColorTable", Color.FromArgb(214, 206, 190));
            _cBlock = ReadColor("ColorBlock", Color.FromArgb(60, 120, 190));
            _cTowers = ReadColor("ColorTowers", Color.FromArgb(150, 150, 158));
            _cWall = ReadColor("ColorWall", Color.FromArgb(150, 190, 235));
            _cPads = ReadColor("ColorPads", Color.FromArgb(240, 240, 240));
            _cButtons = ReadColor("ColorButtons", Color.FromArgb(205, 35, 35));
            _cTouch = ReadColor("ColorTouch", Color.FromArgb(255, 196, 0));
            _cNear = Blend(_cTouch, Color.White, 0.5);
            _cDone = ReadColor("ColorDone", Color.FromArgb(40, 190, 70));
            _cWrong = ReadColor("ColorWrongOrder", Color.FromArgb(255, 130, 0));
            _cPath = ReadColor("ColorPath", Color.FromArgb(0, 170, 255));
            _cReach = ReadColor("ColorReachZone", Color.FromArgb(198, 226, 194));

            string key = string.Join("|", new object[]
            {
                _showWall, _showReach, _showTable, _showTask1, _showTask2, _showNumbers, _showBoard,
                _textOnBlock, _textOnTable, _textBoard1, _textBoard2, _textHint,
                _cTable.ToArgb(), _cBlock.ToArgb(), _cTowers.ToArgb(), _cWall.ToArgb(), _cPads.ToArgb(), _cButtons.ToArgb(),
                _cTouch.ToArgb(), _cDone.ToArgb(), _cWrong.ToArgb(), _cPath.ToArgb(), _cReach.ToArgb()
            });
            if (key != _lookKey)
            {
                _lookKey = key;
                _built = false;
            }
        }

        /// <summary>Text as typed in the property, with "->" drawn as an arrow.</summary>
        private static string CleanText(string text)
        {
            return (text ?? "").Replace("->", "\u2192").Trim();
        }

        private Color ReadColor(string name, Color fallback)
        {
            string text = Get(name, (string)null);
            if (text == null || text.Trim().Length == 0) return fallback;
            Color c;
            if (TryParseColor(text, out c)) return c;
            if (_badColors.Add(name + "=" + text))
                Log.Write(string.Format("{0}: \"{1}\" is not a colour, so the normal colour is used. Type a name such as Red or " +
                                        "LightBlue, or three numbers from 0 to 255 such as 255,128,0.", name, text), LogMessageSeverity.Warning);
            return fallback;
        }

        /// <summary>A colour name (Red, LightBlue, ... any letter case), #RRGGBB, or three numbers 0-255 (R,G,B).</summary>
        internal static bool TryParseColor(string text, out Color color)
        {
            color = Color.Empty;
            string s = text.Trim();
            string[] parts = s.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3)
            {
                int r, g, b;
                if (int.TryParse(parts[0], out r) && int.TryParse(parts[1], out g) && int.TryParse(parts[2], out b) &&
                    r >= 0 && r <= 255 && g >= 0 && g <= 255 && b >= 0 && b <= 255)
                {
                    color = Color.FromArgb(r, g, b);
                    return true;
                }
            }
            if (s.StartsWith("#"))
            {
                try
                {
                    Color html = ColorTranslator.FromHtml(s);
                    color = Color.FromArgb(html.R, html.G, html.B);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
            Color named = Color.FromName(s.Replace(" ", ""));
            if (named.IsKnownColor && !named.IsSystemColor && named.A == 255)
            {
                color = Color.FromArgb(named.R, named.G, named.B);
                return true;
            }
            return false;
        }

        private static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        /// <summary>Black or white, whichever reads better on <paramref name="background"/>.</summary>
        private static Color Contrast(Color background)
        {
            return 0.299 * background.R + 0.587 * background.G + 0.114 * background.B > 150 ? Color.FromArgb(25, 25, 25) : Color.White;
        }

        private T Get<T>(string name, T fallback)
        {
            try
            {
                DynamicProperty p = Component.Properties[name];
                if (p != null && p.Value is T) return (T)p.Value;
            }
            catch { }
            return fallback;
        }

        private void Set(string name, object value)
        {
            try
            {
                DynamicProperty p = Component.Properties[name];
                if (p != null && !Equals(p.Value, value)) p.Value = value;
            }
            catch { }
        }

        /// <summary>Shows or hides the solid parts of the table and gives them the colours from the properties.
        /// Only changes what differs, so opening the station does not add changes when nothing was set.</summary>
        private void ApplyParts()
        {
            foreach (GraphicComponent gc in Component.GraphicComponents)
            {
                Part p = gc as Part;
                if (p == null) continue;
                try
                {
                    switch (p.Name)
                    {
                        case "Table":
                            SetPartVisible(p, _showTable);
                            Body top = LargestBody(p); // the legs keep their grey
                            if (top != null) { if (RgbDiffers(top.Color, _cTable)) top.Color = _cTable; }
                            else if (RgbDiffers(p.Color, _cTable)) p.Color = _cTable;
                            break;
                        case "CornerBlock":
                            SetPartVisible(p, _showTask1);
                            if (RgbDiffers(p.Color, _cBlock)) p.Color = _cBlock;
                            break;
                        case "Tower1":
                        case "Tower2":
                        case "Tower3":
                            SetPartVisible(p, _showTask2);
                            if (RgbDiffers(p.Color, _cTowers)) p.Color = _cTowers;
                            break;
                        case "Wall":
                            SetPartVisible(p, WallOn);
                            if (RgbDiffers(p.Color, _cWall))
                            {
                                p.Color = _cWall;
                                p.Opacity = WallOpacity; // keep it see-through
                            }
                            break;
                    }
                }
                catch (Exception ex)
                {
                    ReportOnce("Cannot change \"" + p.Name + "\": " + ex.Message);
                }
            }
            if (_wallGlow != null && !_wallGlow.IsDeleted && !WallOn) _wallGlow.Visible = false;
            _repaint = true;
        }

        private static void SetPartVisible(Part p, bool visible)
        {
            if (p.Visible != visible) p.Visible = visible;
        }

        private static bool RgbDiffers(Color a, Color b)
        {
            return a.R != b.R || a.G != b.G || a.B != b.B;
        }

        private static Body LargestBody(Part p)
        {
            Body best = null;
            double most = -1;
            try
            {
                foreach (Body b in p.Bodies)
                {
                    double v = b.Volume;
                    if (v > most)
                    {
                        most = v;
                        best = b;
                    }
                }
            }
            catch
            {
                return null;
            }
            return best;
        }

        // ------------------------------------------------------------------ per-tick update

        private void Tick()
        {
            if (_disposed) return;
            Station station = Component.ContainingProject as Station;
            if (station == null)
            {
                DestroyGraphics();
                return;
            }
            if (_station != station)
            {
                if (_station != null) _station.Closed -= Station_Closed;
                _station = station;
                _station.Closed += Station_Closed;
                _built = false;
            }

            // First time in a station (or SnapToRobot): put the table under the robot.
            if (_snapRequested || !Get("PlacedAtRobot", false))
            {
                bool placed = PlaceAtRobot(station);
                if (_snapRequested)
                {
                    _snapRequested = false;
                    Set("SnapToRobot", false);
                }
                if (placed) Set("PlacedAtRobot", true);
            }

            // Everything drawn is attached to the component, so it follows when the table is moved.
            if (!_built || _wallGlow == null || _wallGlow.IsDeleted) Build(station);
            Matrix4 global = Global;
            _tick++;

            // Is a program running on the virtual controller?
            ControllerWatch.RunState state = ControllerWatch.State;
            bool running = state == ControllerWatch.RunState.Running;
            if (state == ControllerWatch.RunState.Unknown && !_unknownStateReported && _tick > 100)
            {
                _unknownStateReported = true;
                Log.Write("Cannot read whether a program is running on the virtual controller. Pads and buttons only show " +
                          "yellow (tool tip on them); green results need a running program.", LogMessageSeverity.Warning);
            }
            if (running && !_running) StartRun();
            if (!running && _running) EndRun();
            _running = running;

            Matrix4 tool;
            bool haveTool = TryGetTool(station, out tool);
            if (haveTool)
            {
                Vector3 local = global.InverseRigid().MultiplyPoint(tool.Translation);
                UpdateTargets(local);
            }
            else if (!_noToolReported && _tick > 100)
            {
                _noToolReported = true;
                Log.Write("No active tool in the station (Home tab > Tool), so the pads and buttons cannot see the tool tip.",
                          LogMessageSeverity.Warning);
            }
            if (_tick % 3 == 0) UpdateWall(station, tool, haveTool);
            if (haveTool && running && _showPath) UpdateTrace(station, tool.Translation);

            UpdateBoard();
            if (_repaint)
            {
                _repaint = false;
                Repaint();
            }
        }

        private static bool TryGetTool(Station station, out Matrix4 tool)
        {
            tool = Matrix4.Identity;
            try
            {
                RsTask task = station.ActiveTask;
                if (task == null || task.ActiveTool == null) return false;
                tool = task.ActiveTool.Frame.GlobalMatrix;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private double Elapsed()
        {
            return (DateTime.UtcNow - _runStart).TotalSeconds;
        }

        // ------------------------------------------------------------------ runs

        private void StartRun()
        {
            _everRan = true;
            _runStart = DateTime.UtcNow;
            _nextButton = 1;
            _wallHit = false;
            foreach (Target t in _targets)
            {
                t.Done = false;
                t.WrongOrder = false;
            }
            if (_trace != null && !_trace.IsDeleted)
            {
                try { _trace.Delete(); } catch { }
            }
            _gfx.Remove(_trace);
            _trace = null;
            Log.Write("Program started: pads, buttons and the path line are reset.", LogMessageSeverity.Information);
        }

        private void EndRun()
        {
            _lastRunSeconds = Elapsed();
            Log.Write(string.Format("Program stopped after {0:0.0} s. {1}", _lastRunSeconds, Summary()), LogMessageSeverity.Information);
        }

        private int Count(bool buttons)
        {
            int n = 0;
            foreach (Target t in _targets)
            {
                if (t.IsButton == buttons && t.Done) n++;
            }
            return n;
        }

        private bool AnyWrongOrder()
        {
            foreach (Target t in _targets)
            {
                if (t.WrongOrder) return true;
            }
            return false;
        }

        private string Summary()
        {
            var parts = new List<string>();
            if (_showTask1) parts.Add(string.Format("Task 1 (MoveL): {0}/4 corners.", Count(false)));
            if (_showTask2)
                parts.Add(string.Format("Task 2 (MoveJ): {0}/3 buttons in order{1}{2}.", Count(true),
                                        AnyWrongOrder() ? ", some pressed out of order" : "",
                                        WallOn ? (_wallHit ? ", the wall was hit" : ", wall not touched") : ""));
            return string.Join(" ", parts);
        }

        // ------------------------------------------------------------------ pads and buttons

        private void UpdateTargets(Vector3 tip)
        {
            foreach (Target t in _targets)
            {
                double dx = tip.x - t.Point.x, dy = tip.y - t.Point.y, dz = tip.z - t.Point.z;
                double h = Math.Sqrt(dx * dx + dy * dy);
                double touchRadius = t.IsButton ? CapRadius + 0.007 : Math.Max(_tolerance, PadRadius) + 0.004;
                double nearRadius = t.IsButton ? 0.06 : 0.045;
                double lowest = t.IsButton ? -0.04 : -0.03; // the tip may sink a little into the pad / button
                bool touching = h <= touchRadius && dz <= _tolerance && dz >= lowest;
                bool near = !touching && h <= nearRadius && dz <= 0.06 && dz >= lowest;

                if (_running && touching && !t.Done && !t.WrongOrder)
                {
                    if (!t.IsButton)
                    {
                        t.Done = true;
                        Log.Write(string.Format("Task 1 (MoveL): corner {0} touched at {1:0.0} s.", t.Number, Elapsed()), LogMessageSeverity.Information);
                        if (Count(false) == 4)
                            Log.Write(string.Format("Task 1 (MoveL) complete: all 4 corners in {0:0.0} s.", Elapsed()), LogMessageSeverity.Information);
                    }
                    else if (t.Number == _nextButton)
                    {
                        t.Done = true;
                        _nextButton++;
                        Log.Write(string.Format("Task 2 (MoveJ): button {0} pressed at {1:0.0} s.", t.Number, Elapsed()), LogMessageSeverity.Information);
                        if (Count(true) == 3)
                            Log.Write(string.Format("Task 2 (MoveJ) complete: buttons 1, 2, 3 in order in {0:0.0} s{1}.", Elapsed(),
                                                    WallOn ? (_wallHit ? ", but the wall was hit" : " without touching the wall") : ""),
                                      LogMessageSeverity.Information);
                    }
                    else
                    {
                        t.WrongOrder = true;
                        Log.Write(string.Format("Task 2 (MoveJ): button {0} pressed out of order (expected button {1}).", t.Number, _nextButton),
                                  LogMessageSeverity.Warning);
                    }
                }

                // While teaching: a short buzz when the tool tip arrives on a pad or button.
                bool teachTouch = !_running && touching;
                if (teachTouch && !t.WasTouching) Haptic(1);
                t.WasTouching = teachTouch;

                Look look = t.WrongOrder ? Look.WrongOrder : t.Done ? Look.Done : touching ? Look.Touching : near ? Look.Near : Look.Idle;
                bool pressed = t.IsButton && (touching || t.Done || t.WrongOrder);
                Show(t, look, pressed);
            }
        }

        private void Show(Target t, Look look, bool pressed)
        {
            if (t.Body == null || t.Body.IsDeleted) return;
            if (look != t.Shown)
            {
                Color c;
                switch (look)
                {
                    case Look.Near: c = _cNear; break;
                    case Look.Touching: c = _cTouch; break;
                    case Look.Done: c = _cDone; break;
                    case Look.WrongOrder: c = _cWrong; break;
                    default: c = t.IsButton ? _cButtons : _cPads; break;
                }
                t.Body.Color = c;
                t.Shown = look;
                _repaint = true;
            }
            if (pressed != t.ShownPressed)
            {
                Matrix4 b = t.BodyHome, l = t.LabelHome;
                if (pressed)
                {
                    b.t.z -= CapTravel;
                    l.t.z -= CapTravel;
                }
                t.Body.Matrix = b;
                if (t.Label != null && !t.Label.IsDeleted) t.Label.Matrix = l;
                t.ShownPressed = pressed;
                _repaint = true;
            }
        }

        private static void Haptic(int strength)
        {
            try
            {
                VrSession s = VrEnvironment.Session;
                if (s != null && s.RightController != null) s.RightController.HapticFeedback(strength);
            }
            catch { }
        }

        // ------------------------------------------------------------------ wall and path line

        private void UpdateWall(Station station, Matrix4 tool, bool haveTool)
        {
            if (!WallOn || _wallPart == null)
            {
                _wallTouching = false;
                return;
            }
            bool touching = false;
            if (!_collisionCheckFailed)
            {
                try
                {
                    RefreshMechanisms(station);
                    foreach (Mechanism m in _mechanisms)
                    {
                        if (CollisionDetector.CheckCollision(m, _wallPart, 0.0) != CollisionType.None)
                        {
                            touching = true;
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _collisionCheckFailed = true;
                    Log.Write("The wall check now only looks at the tool: " + ex.Message, LogMessageSeverity.Warning);
                }
            }
            if (!touching && haveTool) touching = ToolInWall(tool);

            if (touching && _running && !_wallHit)
            {
                _wallHit = true;
                Log.Write(string.Format("Task 2 (MoveJ): the robot hit the wall at {0:0.0} s. Add a position above the wall between " +
                                        "button 2 and button 3.", Elapsed()), LogMessageSeverity.Warning);
            }
            if (touching && !_running && !_wallTouching) Haptic(2);
            _wallTouching = touching;
            _traceTouchingWall = touching;

            if (_wallGlow != null && !_wallGlow.IsDeleted)
            {
                bool show = _wallHit || touching;
                Color c = _wallHit ? Color.FromArgb(150, 230, 30, 30) : Color.FromArgb(140, 255, 140, 0);
                if (_wallGlow.Visible != show)
                {
                    _wallGlow.Visible = show;
                    _repaint = true;
                }
                if (show && _wallGlow.Color != c)
                {
                    _wallGlow.Color = c;
                    _repaint = true;
                }
            }
        }

        private void RefreshMechanisms(Station station)
        {
            if ((DateTime.UtcNow - _mechanismsAt).TotalSeconds < 2) return;
            _mechanismsAt = DateTime.UtcNow;
            _mechanisms.Clear();
            foreach (GraphicComponent gc in station.GraphicComponents)
            {
                var m = gc as Mechanism;
                if (m != null && m.Visible) _mechanisms.Add(m);
            }
        }

        /// <summary>Simple back-up check: points along the tool (tip to about 24 cm behind it) inside the wall.</summary>
        private bool ToolInWall(Matrix4 tool)
        {
            Matrix4 toLocal = Global.InverseRigid();
            Vector3 back = -tool.GetAxisVector(Axis.Z);
            const double m = 0.005;
            for (int k = 0; k <= 6; k++)
            {
                Vector3 p = toLocal.MultiplyPoint(tool.Translation + back * (0.04 * k));
                if (p.x >= WallX0 - m && p.x <= WallX1 + m && p.y >= WallY0 - m && p.y <= WallY1 + m && p.z >= -m && p.z <= WallHeight + m)
                    return true;
            }
            return false;
        }

        private void UpdateTrace(Station station, Vector3 p)
        {
            if (_trace == null || _trace.IsDeleted)
            {
                _trace = station.TemporaryGraphics.DrawTrace(p, 3.0, 100000.0);
                _trace.Visible = _showPath;
                _gfx.Add(_trace);
                _lastTracePoint = p;
                _repaint = true;
                return;
            }
            if (p.Distance(_lastTracePoint) < 0.002) return;
            _trace.ContinueTrace(p, _traceTouchingWall ? PathWallColor : _cPath, false);
            _lastTracePoint = p;
            _repaint = true;
        }

        // ------------------------------------------------------------------ status board

        private void UpdateBoard()
        {
            int corners = Count(false), buttons = Count(true);
            string state;
            if (_running) state = string.Format("Program running: {0:0} s", Elapsed());
            else if (!_everRan) state = _textHint;
            else state = string.Format("Last run: {0:0.0} s.  Press Play to try again", _lastRunSeconds);
            string wall = !WallOn ? "" : _wallHit ? "WALL HIT: add a position above it" : (_everRan ? "wall not touched" : "do not touch the wall");
            string text = corners + "|" + buttons + "|" + AnyWrongOrder() + "|" + wall + "|" + state;

            var parts = new List<string>();
            if (_showTask1) parts.Add(string.Format("Task 1 (MoveL): {0}/4 corners", corners));
            if (_showTask2) parts.Add(string.Format("Task 2 (MoveJ): {0}/3 buttons{1}", buttons, wall.Length > 0 ? ", " + wall : ""));
            if (state.Length > 0) parts.Add(state);
            string status = string.Join(". ", parts);
            if (status != _lastStatus)
            {
                _lastStatus = status;
                Set("Status", status);
            }

            if (text == _boardText || _boardTexture == null) return;
            _boardText = text;
            Bitmap bmp = new Bitmap(1024, 300, PixelFormat.Format32bppArgb);
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var big = new Font("Segoe UI", 50, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var white = new SolidBrush(Color.White))
                using (var green = new SolidBrush(Color.FromArgb(90, 230, 110)))
                using (var red = new SolidBrush(Color.FromArgb(255, 90, 80)))
                using (var orange = new SolidBrush(Color.FromArgb(255, 170, 60)))
                using (var grey = new SolidBrush(Color.FromArgb(200, 205, 215)))
                {
                    g.Clear(Color.FromArgb(28, 32, 40));
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    if (_showTask1)
                    {
                        Gfx.DrawFitted(g, _textBoard1, 50, FontStyle.Bold, white, 24, 14, 520);
                        g.DrawString(corners == 4 ? "4 / 4  DONE" : corners + " / 4 corners", big, corners == 4 ? green : white, 560, 14);
                    }
                    if (_showTask2)
                    {
                        Gfx.DrawFitted(g, _textBoard2, 50, FontStyle.Bold, white, 24, 84, 520);
                        string b = buttons == 3 ? "3 / 3  DONE" : buttons + " / 3 buttons";
                        g.DrawString(b, big, AnyWrongOrder() ? orange : buttons == 3 ? green : white, 560, 84);
                    }
                    Gfx.DrawFitted(g, wall, 34, FontStyle.Regular, _wallHit ? red : grey, 28, 160, 970);
                    Gfx.DrawFitted(g, state, 34, FontStyle.Regular, grey, 28, 222, 970);
                }
                _boardTexture.SetImage(bmp);
            }
            // The texture may still read the previous picture: keep the last two alive (as the Flexpendant scene does).
            if (_boardPrevious != null) _boardPrevious.Dispose();
            _boardPrevious = _boardCurrent;
            _boardCurrent = bmp;
            _repaint = true;
        }

        private Bitmap _boardCurrent, _boardPrevious;

        // ------------------------------------------------------------------ placing and drawing

        private bool PlaceAtRobot(Station station)
        {
            Mechanism robot = null;
            foreach (GraphicComponent gc in station.GraphicComponents)
            {
                var m = gc as Mechanism;
                if (m != null && m.MechanismType == MechanismType.Robot)
                {
                    robot = m;
                    break;
                }
            }
            if (robot == null) return false;
            Matrix4 rm = robot.Transform.GlobalMatrix;
            Vector3 x = rm.GetAxisVector(Axis.X);
            x.z = 0;
            double yaw = x.Length() > 1e-6 ? Math.Atan2(x.y, x.x) : 0;
            Matrix4 place = Matrix4.Identity;
            place.Rotate(Vector3.ZVector, yaw);
            place.Translation = rm.Translation;
            Component.Transform.GlobalMatrix = place;
            Log.Write(string.Format("Placed under the robot \"{0}\": table top at its base (X {1:0}, Y {2:0}, Z {3:0} mm).",
                                    robot.Name, rm.Translation.x * 1000, rm.Translation.y * 1000, rm.Translation.z * 1000),
                      LogMessageSeverity.Information);
            _built = false;
            return true;
        }

        private TemporaryGraphic Keep(TemporaryGraphic g, Matrix4 local)
        {
            g.Attach(Component);
            g.Matrix = local;
            _gfx.Add(g);
            return g;
        }

        private TemporaryGraphic Picture(Station station, MeshPart mesh, Matrix4 local)
        {
            return Keep(station.TemporaryGraphics.DrawMesh(Matrix4.Identity, mesh), local);
        }

        private Texture TextTexture(string text, int w, int h, Color bg, Color fg, float em, bool border)
        {
            using (Bitmap bmp = Gfx.TextPicture(text, w, h, bg, fg, em, border))
            {
                var tex = new Texture(new Bitmap(bmp));
                return tex;
            }
        }

        private void Build(Station station)
        {
            // Drawing again (e.g. after a colour or text change) keeps the results of the current run.
            var kept = new Dictionary<int, bool[]>();
            foreach (Target t in _targets) kept[(t.IsButton ? 10 : 0) + t.Number] = new[] { t.Done, t.WrongOrder };

            DestroyGraphics();
            TemporaryGraphicCollection tg = station.TemporaryGraphics;

            _wallPart = null;
            foreach (GraphicComponent gc in Component.GraphicComponents)
            {
                if (gc is Part && gc.Name == "Wall") _wallPart = (Part)gc;
            }

            // Comfortable reach of the robot, painted on the table top.
            if (_showReach)
                _reach = Picture(station, Gfx.RingSector(ReachInner, ReachOuter, -100 * Math.PI / 180, 100 * Math.PI / 180, 60, 0, _cReach),
                                 new Matrix4(new Vector3(0, 0, 0.0008)));

            // Task 1: corner pads, numbered round the block starting at the near left corner (as seen by the user).
            _targets.Clear();
            if (_showTask1)
            {
                double xn = BlockX1 - PadInset, xf = BlockX0 + PadInset, yl = BlockY0 + PadInset, yr = BlockY1 - PadInset;
                AddPad(station, 1, xn, yl);
                AddPad(station, 2, xn, yr);
                AddPad(station, 3, xf, yr);
                AddPad(station, 4, xf, yl);
                if (_textOnBlock.Length > 0)
                {
                    Texture t1 = TextTexture(_textOnBlock, 720, 120, Color.FromArgb(245, 245, 245), Color.FromArgb(25, 60, 110), 64, false);
                    Picture(station, Gfx.StandingSign(0.36, 0.06, Gfx.PictureMaterial(t1)), new Matrix4(new Vector3(BlockX1 + 0.001, 0, BlockTop / 2)));
                }
            }

            // Task 2: buttons on the towers.
            if (_showTask2)
            {
                for (int i = 0; i < 3; i++) AddButton(station, i + 1, Towers[i, 0], Towers[i, 1], Towers[i, 2]);
                if (_textOnTable.Length > 0)
                {
                    Texture t2 = TextTexture(_textOnTable, 1000, 160, Color.FromArgb(245, 245, 245), Color.FromArgb(150, 20, 20), 70, true);
                    Picture(station, Gfx.FlatLabel(0.50, 0.08, Gfx.PictureMaterial(t2)), new Matrix4(new Vector3(TableFrontX - 0.065, 0.42, 0.0012)));
                }
            }

            foreach (Target t in _targets)
            {
                bool[] k;
                if (!kept.TryGetValue((t.IsButton ? 10 : 0) + t.Number, out k)) continue;
                t.Done = k[0];
                t.WrongOrder = k[1];
            }

            // Red glow over the wall when the robot touches it (hidden otherwise).
            _wallGlow = Keep(tg.DrawBox(Matrix4.Identity, new Vector3(WallX1 - WallX0 + 0.004, WallY1 - WallY0 + 0.004, WallHeight + 0.004),
                                        Color.FromArgb(150, 230, 30, 30)),
                             new Matrix4(new Vector3(WallX0 - 0.002, WallY0 - 0.002, -0.001)));
            _wallGlow.Visible = false;

            // Status board on a post behind the table, to the user's right of the robot.
            _boardText = null;
            if (_showBoard)
            {
                _boardTexture = new Texture(new Bitmap(1024, 300, PixelFormat.Format32bppArgb));
                _board = Picture(station, Gfx.StandingSign(0.48, 0.14, Gfx.PictureMaterial(_boardTexture)),
                                 new Matrix4(new Vector3(-0.17, 0.50, 0.42)));
                Keep(tg.DrawCylinder(Matrix4.Identity, 0.008, 0.35, Color.FromArgb(70, 70, 76)), new Matrix4(new Vector3(-0.175, 0.50, 0)));
            }

            _built = true;
            ApplyParts();
            UpdateBoard();
            _repaint = true;
        }

        private void AddPad(Station station, int number, double x, double y)
        {
            var t = new Target { IsButton = false, Number = number, Point = new Vector3(x, y, BlockTop + PadHeight) };
            t.BodyHome = new Matrix4(new Vector3(x, y, BlockTop));
            t.Body = Keep(station.TemporaryGraphics.DrawCylinder(Matrix4.Identity, PadRadius, PadHeight, _cPads), t.BodyHome);
            // Number next to the pad, towards the middle of the block.
            double lx = x + Math.Sign((BlockX0 + BlockX1) / 2 - x) * 0.036, ly = y + Math.Sign((BlockY0 + BlockY1) / 2 - y) * 0.036;
            t.LabelHome = new Matrix4(new Vector3(lx, ly, BlockTop + 0.0006));
            if (_showNumbers)
            {
                Texture tex = TextTexture(number.ToString(), 128, 128, _cBlock, Contrast(_cBlock), 104, false);
                t.Label = Picture(station, Gfx.FlatLabel(0.03, 0.03, Gfx.PictureMaterial(tex)), t.LabelHome);
            }
            _targets.Add(t);
        }

        private void AddButton(Station station, int number, double x, double y, double height)
        {
            var t = new Target { IsButton = true, Number = number, Point = new Vector3(x, y, height + CapHeight) };
            t.BodyHome = new Matrix4(new Vector3(x, y, height));
            t.Body = Keep(station.TemporaryGraphics.DrawCylinder(Matrix4.Identity, CapRadius, CapHeight, _cButtons), t.BodyHome);
            // Number printed on top of the button.
            t.LabelHome = new Matrix4(new Vector3(x, y, height + CapHeight + 0.0006));
            if (_showNumbers)
            {
                Texture tex = TextTexture(number.ToString(), 128, 128, Color.White, Color.Black, 110, false);
                t.Label = Picture(station, Gfx.FlatLabel(0.032, 0.032, Gfx.PictureMaterial(tex)), t.LabelHome);
            }
            _targets.Add(t);
        }

        private void DestroyGraphics()
        {
            foreach (TemporaryGraphic g in _gfx)
            {
                if (g != null && !g.IsDeleted)
                {
                    try { g.Delete(); } catch { }
                }
            }
            _gfx.Clear();
            _targets.Clear();
            _reach = _wallGlow = _trace = _board = null;
            _boardTexture = null;
            _built = false;
        }

        private static void Repaint()
        {
            if (VrEnvironment.Session != null) return; // the VR view is redrawn every frame anyway
            try
            {
                GraphicControl gc = GraphicControl.ActiveGraphicControl;
                if (gc == null) return;
                IApiGfxView view = gc.GetView();
                if (view != null) view.Redraw(true);
                else gc.Invalidate();
            }
            catch { }
        }

        private string _reported;
        private void ReportOnce(string text)
        {
            if (text == _reported) return;
            _reported = text;
            Log.Write(text, LogMessageSeverity.Error);
        }

        private void Station_Closed(object sender, EventArgs e)
        {
            Dispose();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            All.Remove(this);
            if (_station != null) _station.Closed -= Station_Closed;
            DestroyGraphics();
        }
    }
}
