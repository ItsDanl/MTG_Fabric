using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.App
{
    /// <summary>
    /// Developer check of a built game (never on for players), muted: presses the menu buttons named in MTGFABRIC_WALK
    /// ("Nav Decks;Nav Play;..."), lets the autopilot play the match they start for MTGFABRIC_WALK_SECONDS, then quits.
    /// Pictures and walk.txt go to MTGFABRIC_WALK_FOLDER.
    /// </summary>
    public sealed class Walk : MonoBehaviour
    {
        static readonly string Steps = Environment.GetEnvironmentVariable("MTGFABRIC_WALK");
        public static bool Enabled => !string.IsNullOrEmpty(Steps);
        string folder;
        int shot;

        void Awake() { AudioListener.volume = 0; folder = Environment.GetEnvironmentVariable("MTGFABRIC_WALK_FOLDER"); }
        void Update() => AudioListener.volume = 0;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(6);
            yield return Picture("start");
            foreach (string step in Steps.Split(';'))
            {
                Button button = null;
                for (float end = Time.realtimeSinceStartup + 20; button == null && Time.realtimeSinceStartup < end;)
                {
                    button = FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.IsInteractable() && (b.name == step || b.name == "Button " + step));
                    yield return null;
                }
                Note(button == null ? "MISSING " + step : "pressed " + step);
                if (button == null) { Application.Quit(); yield break; }
                button.onClick.Invoke();
                yield return new WaitForSecondsRealtime(3);
                yield return Picture(step);
            }
            int.TryParse(Environment.GetEnvironmentVariable("MTGFABRIC_WALK_SECONDS"), out int seconds);
            for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end;)
            {
                yield return new WaitForSecondsRealtime(15);
                yield return Picture("match");
            }
            Note("done");
            Application.Quit();
        }

        IEnumerator Picture(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, (shot++).ToString("00") + " " + name + ".png"));
            yield return new WaitForSecondsRealtime(0.5f);
        }

        void Note(string line) => File.AppendAllText(Path.Combine(folder, "walk.txt"), line + "\n");
    }
}
