using System;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Stations;

namespace TaskBoard
{
    /// <summary>
    /// Code-behind for the TaskBoard Smart Component: the table with the MoveL and MoveJ tasks,
    /// and the VR placement (table in front of the user). One instance per component.
    /// </summary>
    public class CodeBehind : SmartComponentCodeBehind, IDisposable
    {
        private BoardRuntime _runtime;

        public override void OnInitialize(SmartComponent component)
        {
            base.OnInitialize(component);
            Safe(delegate { Ensure(component); });
        }

        public override void OnLoad(SmartComponent component)
        {
            base.OnLoad(component);
            Safe(delegate { Ensure(component); });
        }

        public override void OnLibraryReplaced(SmartComponent component)
        {
            base.OnLibraryReplaced(component);
            Safe(delegate
            {
                if (_runtime != null) _runtime.Dispose();
                _runtime = null;
                Ensure(component);
            });
        }

        public override void OnPropertyValueChanged(SmartComponent component, DynamicProperty changedProperty, object oldValue)
        {
            base.OnPropertyValueChanged(component, changedProperty, oldValue);
            if (changedProperty.Name == "Status" || changedProperty.Name == "PlacedAtRobot") return;
            Safe(delegate
            {
                Ensure(component);
                _runtime.ReadSettings();
            });
        }

        public void Dispose()
        {
            Safe(delegate
            {
                if (_runtime != null) _runtime.Dispose();
                _runtime = null;
            });
        }

        private void Ensure(SmartComponent component)
        {
            if (_runtime != null && _runtime.Component == component) return;
            if (_runtime != null) _runtime.Dispose();
            _runtime = new BoardRuntime(component);
        }

        private static void Safe(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Write(ex.GetType().Name + ": " + ex.Message, LogMessageSeverity.Error);
            }
        }
    }

    internal static class Log
    {
        internal static void Write(string text, LogMessageSeverity severity)
        {
            try { Logger.AddMessage(new LogMessage("Task table: " + text, severity)); }
            catch { }
        }
    }
}
