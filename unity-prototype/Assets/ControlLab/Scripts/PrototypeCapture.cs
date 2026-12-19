using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace ControlLab.UnityPrototype
{
    // Runs only on an explicit QA command line; normal learners see no test controls.
    public sealed class PrototypeCapture : MonoBehaviour
    {
        string requestPath, captureDirectory;

        internal static bool RecordingRequested()
        {
            var args = Environment.GetCommandLineArgs();
            int profile = Array.IndexOf(args, "--profile-directory");
            int state = Array.IndexOf(args, "--qa-state-path");
            return Array.IndexOf(args, "--record-force-lesson") >= 0
                && profile >= 0 && profile + 1 < args.Length && Path.IsPathRooted(args[profile + 1])
                && state >= 0 && state + 1 < args.Length && Path.IsPathRooted(args[state + 1]);
        }

        IEnumerator RecordForceLesson(LessonOneExperience lesson)
        {
            // Render the real demo button's exercise into a dedicated QA folder.
            // No mouse, keyboard or desktop screenshots are needed.
            string frames = Path.Combine(captureDirectory, "frames");
            Directory.CreateDirectory(frames);
            Time.captureFramerate = 30;
            var end = new WaitForEndOfFrame();
            for (int i = 0; i < 24; i++) yield return end;
            if (lesson.Chapter != 3 || lesson.FlowStage != "Lesson")
            {
                Debug.LogError("Open a separate lesson 3 profile to record the force demonstration.");
                Application.Quit(1);
                yield break;
            }
            for (int frame = 0; frame < 330; frame++)
            {
                if (frame == 18) lesson.ToggleForceDemo();
                yield return end;
                ScreenCapture.CaptureScreenshot(Path.Combine(frames, frame.ToString("D4") + ".png"));
                if (frame % 15 == 0)
                {
                    var m = lesson.SpeedModel;
                    Debug.Log(FormattableString.Invariant($"FORCE_FRAME {frame} {m.Time:R} {m.RequestedForce:R} {m.AppliedForce:R} {m.V:R} {m.X:R}"));
                }
            }
            for (int i = 0; i < 8; i++) yield return end;
            Application.Quit();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--qa-state-path" && Path.IsPathRooted(args[i + 1]))
                {
                    requestPath = args[i + 1] + ".capture-request";
                    captureDirectory = Path.GetDirectoryName(Path.GetFullPath(args[i + 1]));
                }
        }

        void Update()
        {
            if (requestPath == null || !File.Exists(requestPath)) return;
            try
            {
                var name = File.ReadAllText(requestPath).Trim();
                // QA can request a PNG beside its state file, never an arbitrary path.
                if (name.Length == 0 || Path.GetFileName(name) != name ||
                    !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return;
                File.Delete(requestPath);
                ScreenCapture.CaptureScreenshot(Path.Combine(captureDirectory, name));
            }
            catch (IOException) { /* A transient writer lock is retried next frame. */ }
        }

        IEnumerator Start()
        {
            if (RecordingRequested())
            {
                yield return RecordForceLesson(GetComponent<LessonOneExperience>());
                yield break;
            }
            var arguments = Environment.GetCommandLineArgs();
            string path = null;
            for (var i = 0; i + 1 < arguments.Length; i++)
                if (arguments[i] == "--capture-path") path = arguments[i + 1];
            if (string.IsNullOrEmpty(path)) yield break;
            yield return new WaitForSecondsRealtime(2f);
            yield return new WaitForEndOfFrame();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(.6f);
            Debug.Log("CONTROLLAB_CAPTURE_OK " + path);
            if (Array.IndexOf(arguments, "--capture-and-exit") >= 0) Application.Quit();
        }
    }
}
