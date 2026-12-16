using System;
using System.Collections.Generic;

namespace MTGFabric.UI
{
    /// <summary>
    /// A Settings control is identified by its row and action, never by the order of the results.
    /// For example, Cancel and Reset now can replace the Reset button in the very same row.
    /// </summary>
    public readonly struct SettingsFocus
    {
        readonly string row, action;
        public bool Captured => !string.IsNullOrEmpty(row) && !string.IsNullOrEmpty(action);

        SettingsFocus(string row, string action)
        {
            this.row = row;
            this.action = action;
        }

        // Only a descendant of this list can own focus. Search, top navigation and other pages
        // survive a redraw themselves and must not be displaced by a similarly named control.
        public static SettingsFocus Capture<T>(T list, T control, Func<T, T> parent, Func<T, string> name)
            where T : class
        {
            if (list == null) return default;
            var row = control;
            while (row != null)
            {
                var ancestor = parent(row);
                if (ancestor == list) return new SettingsFocus(name(row), name(control));
                row = ancestor;
            }
            return default;
        }

        /// <summary>Identify only available controls. A missing or ambiguous match is never a new action.</summary>
        public T Resolve<T>(IEnumerable<T> controls, Func<T, SettingsFocus> identify, T fallback) where T : class
        {
            if (!Captured) return null;
            T match = null;
            foreach (var control in controls)
            {
                var key = identify(control);
                if (key.row != row || key.action != action) continue;
                if (match != null) return fallback;
                match = control;
            }
            return match ?? fallback;
        }
    }
}
