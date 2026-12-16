using System;
using System.Collections.Generic;

namespace MTGFabric.UI
{
    /// <summary>
    /// A section and its explanatory note are visible only when a matching setting uses them.
    /// Keep identifiers generic so this logic can be tested without constructing Unity objects.
    /// </summary>
    public sealed class SettingsSearch<T> where T : class
    {
        readonly List<(T control, T heading, T note, string text)> rows = new();
        readonly List<T> captions = new();
        readonly HashSet<T> visibleCaptions = new();
        T heading, note;
        string category, context;

        public void Clear()
        {
            rows.Clear();
            captions.Clear();
            visibleCaptions.Clear();
            heading = note = null;
            category = context = "";
        }

        public void Section(T label, string title)
        {
            captions.Add(label);
            heading = label;
            category = title;
            note = null;
            context = "";
        }

        public void Note(T label, string description)
        {
            captions.Add(label);
            note = label;
            context = description;
        }

        public void Add(T control, string description) =>
            rows.Add((control, heading, note, category + " " + context + " " + description));

        /// <summary>Match every word, in any order. Never recreate controls while the user types.</summary>
        public bool Apply(string query, Action<T, bool> setVisible)
        {
            string[] words = (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            visibleCaptions.Clear();
            bool any = false;
            foreach (var row in rows)
            {
                bool match = true;
                foreach (string word in words)
                    if (row.text.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) { match = false; break; }
                setVisible(row.control, match);
                if (!match) continue;
                any = true;
                visibleCaptions.Add(row.heading);
                if (row.note != null) visibleCaptions.Add(row.note);
            }
            foreach (var label in captions) setVisible(label, visibleCaptions.Contains(label));
            return any;
        }
    }
}
