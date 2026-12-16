using System;
using ABB.Robotics.RobotStudio.Controllers;
using RobotStudio.Services.RobApi;

namespace TaskBoard
{
    /// <summary>
    /// Tells whether a RAPID program is running on the station's virtual controller (for example
    /// after Play in the Wizard). Read only, through RobotStudio's own connection: no login, nothing
    /// is written to the controller.
    /// </summary>
    internal static class ControllerWatch
    {
        public enum RunState { Unknown, Stopped, Running }

        private static RobControllerConnection _conn;
        private static DateTime _connCheckedAt = DateTime.MinValue;
        private static DateTime _readAt = DateTime.MinValue;
        private static RunState _state = RunState.Unknown;

        public static RunState State
        {
            get
            {
                Read();
                return _state;
            }
        }

        private static void Read()
        {
            if ((DateTime.UtcNow - _readAt).TotalMilliseconds < 150) return;
            _readAt = DateTime.UtcNow;
            try
            {
                RobControllerConnection c = Connection();
                if (c == null)
                {
                    _state = RunState.Unknown;
                    return;
                }
                switch (c.GetRetained().Rapid.ControllerExecutionState)
                {
                    case RobControllerExecutionState.Running: _state = RunState.Running; break;
                    case RobControllerExecutionState.Stopped: _state = RunState.Stopped; break;
                    default: _state = RunState.Unknown; break;
                }
            }
            catch
            {
                _state = RunState.Unknown;
            }
        }

        private static RobControllerConnection Connection()
        {
            if (_conn != null && !_conn.IsDisposed && _conn.IsConnected && (DateTime.UtcNow - _connCheckedAt).TotalSeconds < 3)
                return _conn;
            _connCheckedAt = DateTime.UtcNow;
            _conn = null;
            foreach (ControllerObjectReference r in ControllerManager.ControllerReferences)
            {
                if (r == null || !r.IsStationController) continue;
                RobControllerConnection c = r.RobControllerConnection;
                if (c == null || c.IsDisposed || !c.IsConnected) continue;
                _conn = c;
                break;
            }
            return _conn;
        }
    }
}
