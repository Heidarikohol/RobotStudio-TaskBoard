using System;
using System.Diagnostics;
using ABB.Robotics.Math;
using ABB.Robotics.RobotStudio;
using RobotStudio.API.Internal;

namespace TaskBoard
{
    /// <summary>
    /// Puts the task table in front of the VR user: when VR starts, and whenever the right thumbstick is
    /// held pressed (clicked in) for one second.
    /// <para>Only the user's view is moved (RobotStudio's VR "root transform", the same thing the teleporter
    /// and the two-grip drag change). The robot, the table and every other station object stay exactly
    /// where they are, so robot positions and the program are not affected.</para>
    /// <para>Buttons: the left controller belongs to the Flexpendant scene and walking, the right trigger,
    /// grip, A, B and thumbstick directions are used by RobotStudio, the Flexpendant scene and EDU Tools.
    /// Pressing the right thumbstick in is used by none of them.</para>
    /// </summary>
    internal static class VrPlacement
    {
        private static bool _hooked;
        private static PlacementHandler _handler;

        public static void EnsureHooked()
        {
            if (!_hooked)
            {
                _hooked = true;
                VrEnvironment.SessionStarted += OnSessionStarted;
                VrEnvironment.SessionEnded += OnSessionEnded;
            }
            if (VrEnvironment.Session != null && _handler == null) Attach(VrEnvironment.Session);
        }

        private static void OnSessionStarted(object sender, EventArgs e)
        {
            try
            {
                if (VrEnvironment.Session != null) Attach(VrEnvironment.Session);
            }
            catch (Exception ex)
            {
                Log.Write("Could not attach to the VR session: " + ex.Message, LogMessageSeverity.Error);
            }
        }

        private static void OnSessionEnded(object sender, EventArgs e)
        {
            _handler = null;
        }

        private static void Attach(VrSession session)
        {
            if (_handler != null)
            {
                try { if (_handler.Session != null) _handler.Session.UpdateHandlers.Remove(_handler); } catch { }
            }
            _handler = new PlacementHandler();
            session.UpdateHandlers.Add(_handler);
            if (session.GetType().Name.IndexOf("OpenVr", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Log.Write("VR runs on SteamVR: RobotStudio does not pass the thumbstick press there, so the table is only put in " +
                          "front of you when VR starts. Use the Meta (Oculus) runtime to re-place it with the right thumbstick.",
                          LogMessageSeverity.Warning);
            }
            else
            {
                Log.Write("In VR: hold the right thumbstick pressed for 1 second to put the table in front of you.",
                          LogMessageSeverity.Information);
            }
        }

        /// <summary>
        /// Moves the user's view so that the user stands <see cref="BoardRuntime.StandDistance"/> in front of the
        /// table's front edge, in the middle, looking at the robot. Only the horizontal position and the heading
        /// change; the virtual floor is put on the real floor.
        /// </summary>
        public static void PlaceUserAtTable(VrSession session, BoardRuntime board, string why)
        {
            Matrix4 head = session.Headset.Transform;
            Vector3 p = head.Translation;

            // Where the user looks, flattened onto the floor. Looking straight down, the top of the head points forward.
            Vector3 look = -head.GetAxisVector(Axis.Z);
            look.z = 0;
            if (look.Length() < 0.2)
            {
                look = head.GetAxisVector(Axis.Y);
                look.z = 0;
            }

            Matrix4 table = board.Global;
            Vector3 stand = table.MultiplyPoint(new Vector3(BoardRuntime.TableFrontX + board.StandDistance, 0, 0));
            Vector3 face = table.MultiplyVector(new Vector3(-1, 0, 0));
            face.z = 0;

            double turn = 0;
            if (look.Length() > 1e-6 && face.Length() > 1e-6)
                turn = Math.Atan2(face.y, face.x) - Math.Atan2(look.y, look.x);

            // New view = move the user's head to the origin, turn, move it to the standing point.
            Matrix4 rz = Matrix4.Identity;
            rz.Rotate(Vector3.ZVector, turn);
            Matrix4 change = new Matrix4(new Vector3(stand.x, stand.y, 0)) * rz * new Matrix4(new Vector3(-p.x, -p.y, 0));
            Matrix4 root = change * session.Navigator.RootTransform;
            root.t.z = 0; // virtual floor = real floor
            session.Navigator.RequestRootTransformUpdate(root);

            try { session.RightController.HapticFeedback(2); } catch { }
            Log.Write("VR view placed in front of the table (" + why + ").", LogMessageSeverity.Information);
        }
    }

    /// <summary>Per-frame VR input for the placement. Runs first and always, and never takes input away from others.</summary>
    internal sealed class PlacementHandler : VrUpdateHandler
    {
        private const double HoldSeconds = 1.0;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _holdStart = -1;
        private bool _firedThisPress;
        private bool _autoDone;
        private int _frames;

        public PlacementHandler()
        {
            Priority = 0;
            AlwaysUpdate = true;
        }

        public override void Update(VrUpdateArgs args)
        {
            VrSession session = Session;
            if (session == null) return;
            BoardRuntime board = BoardRuntime.FirstLiveIn(session.Station);
            if (board == null) return;
            _frames++;
            double now = _clock.Elapsed.TotalSeconds;

            // When VR starts: wait until the headset is tracked (about a second), then place the user once.
            if (!_autoDone && board.AutoPlaceInVr && _frames >= 45 && now >= 1.0 && HeadsetTracked(session))
            {
                _autoDone = true;
                VrPlacement.PlaceUserAtTable(session, board, "VR started");
            }

            // Right thumbstick held pressed for a second: place again (once per press).
            VrControllerUpdateArgs right = args.Right;
            bool pressed = right != null && right.IsPressed(VrHandControllerButton.Joystick);
            if (!pressed)
            {
                _holdStart = -1;
                _firedThisPress = false;
                return;
            }
            if (_holdStart < 0) _holdStart = now;
            if (!_firedThisPress && now - _holdStart >= HoldSeconds)
            {
                _firedThisPress = true;
                _autoDone = true;
                VrPlacement.PlaceUserAtTable(session, board, "right thumbstick held");
            }
        }

        /// <summary>The headset reports a real position (its height above the tracking floor is clearly not zero).</summary>
        private static bool HeadsetTracked(VrSession session)
        {
            Vector3 head = session.Headset.Transform.Translation;
            Vector3 root = session.Navigator.RootTransform.Translation;
            return (head - root).Length() > 0.3;
        }
    }
}
