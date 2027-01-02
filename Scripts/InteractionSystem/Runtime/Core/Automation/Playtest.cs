#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Shababeek.Interactions.Core;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    /// <summary>
    /// Entry point for scripted playtesting in editor play mode. Queue a script with
    /// <see cref="Run"/>, poll <see cref="Status"/>, and look around with <see cref="Describe"/>
    /// and <see cref="Screenshot"/>. <see cref="Journal"/> tells what happened. Every method returns JSON or a plain path.
    /// </summary>
    public static partial class Playtest
    {
        private sealed class Step
        {
            public string Command;
            public string State = "pending";
            public bool Forced;
            public string Message = string.Empty;
            public float Seconds;
        }

        private sealed class ScriptRun
        {
            public int Id;
            public string State = "queued";
            public bool ContinueOnFail;
            public int SinceId;
            public float SinceTime;
            public readonly List<Step> Steps = new();
        }

        private static readonly List<ScriptRun> Runs = new();
        private static readonly Queue<ScriptRun> Pending = new();
        private static PlaytestDriver _driver;
        private static bool _pumping;
        private static bool _abortRequested;
        private static int _nextId = 1;

        /// <summary>Folder screenshots are written to. Defaults to Temp/Playtest in the project.</summary>
        public static string OutputFolder { get; set; }

        /// <summary>The driver in use, or null before <see cref="Start"/>.</summary>
        public static PlaytestDriver Driver => _driver;

        /// <summary>True while a script is running or queued.</summary>
        public static bool IsBusy => _pumping || Pending.Count > 0;

        /// <summary>Command reference for <see cref="Run"/>.</summary>
        public const string Help =
            "One command per line or separated by ';'. Hands: left, right (release/rest also take both).\n" +
            "Targets: object name, part of a name, or a hierarchy path; quote names with spaces. Points may be x,y,z.\n" +
            "  look <target>                      turn the head to face it\n" +
            "  move <hand> <target> [dx,dy,dz]    reach to a point\n" +
            "  rest <hand|both>                   return to the rest pose\n" +
            "  grab <hand> <interactable>         reach, hover, press the selection button\n" +
            "  release <hand|both>\n" +
            "  use <hand> [seconds]               activation button on the held item\n" +
            "  press <hand> <button>              poke a VRButton or VRToggleButton\n" +
            "  socket <hand> <socket>             carry the held item to a socket and let go\n" +
            "  set <hand> <control> <v> [v2] [step] [hold]   lever/slider/drawer 0..1, wheel -1..1, joystick x y, dial/slider 'step'\n" +
            "  button <hand> <trigger|grip|a|b> <down|up|tap> [seconds]\n" +
            "  stick <hand> <x> <y> [seconds]\n" +
            "  wait <seconds>\n" +
            "  screenshot [name]\n" +
            "  speed <m/s>    reach <metres, 0 = off>\n" +
            "  snap <hand> <target>               teleport the hand (forced)\n" +
            "  force grab <hand> <interactable> | force press <button> | force set <control> <v> [v2] [step] | force socket <item> <socket>\n" +
            StoryHelp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Runs.Clear();
            Pending.Clear();
            _driver = null;
            _pumping = false;
            _abortRequested = false;
            _nextId = 1;
        }

        #region Public API

        /// <summary>Takes over the active camera rig. Called automatically by <see cref="Run"/>.</summary>
        public static string Start()
        {
            return EnsureDriver(out var error)
                ? $"{{\"ok\":true,\"rig\":{PlaytestTargets.Quote(PlaytestTargets.PathOf(_driver.transform))}}}"
                : ErrorJson(error);
        }

        /// <summary>Cancels any script and hands the rig back to live input.</summary>
        public static string Stop()
        {
            Abort();
            if (_driver != null) _driver.End();
            return "{\"ok\":true}";
        }

        /// <summary>Queues a script. Returns the run id to poll with <see cref="Status"/>.</summary>
        public static string Run(string script, bool continueOnFail = false)
        {
            if (!EnsureDriver(out var error)) return ErrorJson(error);

            var run = new ScriptRun { Id = _nextId++, ContinueOnFail = continueOnFail };
            foreach (string line in (script ?? string.Empty).Split('\n', ';'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith("//")) continue;
                run.Steps.Add(new Step { Command = trimmed });
            }

            if (run.Steps.Count == 0) return ErrorJson("the script has no commands");

            Runs.Add(run);
            if (Runs.Count > 50) Runs.RemoveAt(0);
            Pending.Enqueue(run);
            Pump();
            return $"{{\"ok\":true,\"runId\":{run.Id},\"steps\":{run.Steps.Count}}}";
        }

        /// <summary>JSON log of a run: its state and each step's result. Defaults to the latest run.</summary>
        public static string Status(int runId = -1)
        {
            if (Runs.Count == 0) return ErrorJson("no runs yet");
            ScriptRun run = runId < 0 ? Runs[Runs.Count - 1] : Runs.Find(r => r.Id == runId);
            if (run == null) return ErrorJson($"no run with id {runId}");

            var json = new StringBuilder(1024);
            json.Append("{\"ok\":true,\"runId\":").Append(run.Id);
            json.Append(",\"state\":").Append(PlaytestTargets.Quote(run.State));
            json.Append(",\"steps\":[");
            for (int i = 0; i < run.Steps.Count; i++)
            {
                var step = run.Steps[i];
                if (i > 0) json.Append(',');
                json.Append("{\"i\":").Append(i);
                json.Append(",\"cmd\":").Append(PlaytestTargets.Quote(step.Command));
                json.Append(",\"state\":").Append(PlaytestTargets.Quote(step.State));
                if (step.Forced) json.Append(",\"forced\":true");
                json.Append(",\"seconds\":").Append(PlaytestTargets.Number(step.Seconds));
                json.Append(",\"message\":").Append(PlaytestTargets.Quote(step.Message));
                json.Append('}');
            }

            json.Append("]}");
            return json.ToString();
        }

        /// <summary>Stops the running script and clears the queue. Held items stay held.</summary>
        public static string Abort()
        {
            _abortRequested = _pumping;
            foreach (var run in Pending) run.State = "aborted";
            Pending.Clear();
            return "{\"ok\":true}";
        }

        /// <summary>JSON of the hands and the interactables, buttons and sockets within a radius of the head.</summary>
        public static string Describe(float radius = 1.5f)
        {
            if (!Application.isPlaying) return ErrorJson("enter play mode first");
            EnsureDriver(out _);
            return PlaytestTargets.Describe(_driver, radius);
        }

        /// <summary>Saves the game view to a PNG at the end of this frame and returns its path.</summary>
        public static string Screenshot(string name = null)
        {
            string folder = string.IsNullOrEmpty(OutputFolder)
                ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", "Playtest")
                : OutputFolder;
            Directory.CreateDirectory(folder);
            string file = string.IsNullOrWhiteSpace(name) ? $"shot_{DateTime.Now:HHmmss_fff}" : name;
            foreach (char invalid in Path.GetInvalidFileNameChars()) file = file.Replace(invalid, '_');
            string path = Path.Combine(folder, file + ".png");
            ScreenCapture.CaptureScreenshot(path);
            return path;
        }

        #endregion

        #region Runner

        private static bool EnsureDriver(out string error)
        {
            error = null;
            if (!Application.isPlaying)
            {
                error = "enter play mode first";
                return false;
            }

            BeginMonitors();

            if (_driver != null && _driver.IsDriving) return true;

            if (_driver == null)
            {
                CameraRig chosen = null;
                foreach (var rig in UnityEngine.Object.FindObjectsByType<CameraRig>(FindObjectsSortMode.None))
                {
                    if (!rig.isActiveAndEnabled || rig.Config == null) continue;
                    if (chosen == null || (rig.XRCamera != null && rig.XRCamera.isActiveAndEnabled)) chosen = rig;
                }

                if (chosen == null)
                {
                    error = "no active CameraRig with a Config in the loaded scenes";
                    return false;
                }

                _driver = PlaytestDriver.Attach(chosen);
            }

            return _driver.Begin(out error);
        }

        private static async void Pump()
        {
            if (_pumping) return;
            _pumping = true;
            try
            {
                while (Pending.Count > 0)
                {
                    var run = Pending.Dequeue();
                    await Execute(run);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                _pumping = false;
                _abortRequested = false;
            }
        }

        private static async Awaitable Execute(ScriptRun run)
        {
            run.State = "running";
            run.SinceId = Diagnostics.ActivityMonitor.LastId;
            run.SinceTime = Time.unscaledTime;
            bool failed = false;

            foreach (var step in run.Steps)
            {
                if (_abortRequested || !Application.isPlaying)
                {
                    step.State = "aborted";
                    run.State = "aborted";
                    continue;
                }

                if (failed && !run.ContinueOnFail)
                {
                    step.State = "skipped";
                    continue;
                }

                step.State = "running";
                float started = Time.realtimeSinceStartup;
                PlaytestResult result;
                try
                {
                    if (!EnsureDriver(out var error)) result = PlaytestResult.Fail(error);
                    else result = await ExecuteCommand(Tokenize(step.Command), run);
                }
                catch (OperationCanceledException)
                {
                    result = PlaytestResult.Fail("cancelled: the driver was stopped");
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    result = PlaytestResult.Fail($"{exception.GetType().Name}: {exception.Message}");
                }

                step.Seconds = Time.realtimeSinceStartup - started;
                step.State = result.Ok ? "ok" : "failed";
                step.Forced = result.Forced;
                step.Message = result.Message ?? string.Empty;
                if (!result.Ok) failed = true;

                string line = $"[Playtest] run {run.Id}: {step.Command} -> {result}";
                if (result.Ok) Debug.Log(line);
                else Debug.LogWarning(line);
            }

            if (run.State == "running") run.State = failed ? "failed" : "passed";
        }

        private static async Awaitable<PlaytestResult> ExecuteCommand(List<string> args, ScriptRun run)
        {
            if (args.Count == 0) return PlaytestResult.Fail("empty command");
            var driver = _driver;
            Vector3 head = driver.HeadPosition;
            string command = args[0].ToLowerInvariant();
            string error;

            switch (command)
            {
                case "wait":
                {
                    float seconds = FloatArg(args, 1, 0.5f);
                    await Awaitable.WaitForSecondsAsync(seconds);
                    return PlaytestResult.Pass($"waited {seconds:0.##} s");
                }
                case "look":
                {
                    if (!TryPoint(args, 1, head, out var point, out error)) return PlaytestResult.Fail(error);
                    return await driver.LookAt(point);
                }
                case "move":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    if (!TryPoint(args, 2, head, out var point, out error)) return PlaytestResult.Fail(error);
                    if (args.Count > 3 && PlaytestTargets.TryParseVector(args[3], out var offset)) point += offset;
                    return await driver.MoveHand(hand, point);
                }
                case "snap":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    if (!TryPoint(args, 2, head, out var point, out error)) return PlaytestResult.Fail(error);
                    if (args.Count > 3 && PlaytestTargets.TryParseVector(args[3], out var offset)) point += offset;
                    return driver.SnapHand(hand, point);
                }
                case "rest":
                {
                    if (IsBoth(args, 1))
                    {
                        var left = await driver.RestHand(HandIdentifier.Left);
                        var right = await driver.RestHand(HandIdentifier.Right);
                        return left.Ok ? right : left;
                    }

                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    return await driver.RestHand(hand);
                }
                case "grab":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    var target = PlaytestTargets.Find<InteractableBase>(Arg(args, 2), head, out error);
                    if (target == null) return PlaytestResult.Fail(error);
                    return await driver.Grab(hand, target);
                }
                case "release":
                {
                    if (IsBoth(args, 1))
                    {
                        var left = await driver.Release(HandIdentifier.Left);
                        var right = await driver.Release(HandIdentifier.Right);
                        return left.Ok ? right : left;
                    }

                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    return await driver.Release(hand);
                }
                case "use":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    return await driver.Use(hand, FloatArg(args, 2, 0.2f));
                }
                case "press":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    var button = FindButton(Arg(args, 2), head, false, out error);
                    if (button == null) return PlaytestResult.Fail(error);
                    return await driver.Press(hand, button);
                }
                case "socket":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    var socket = PlaytestTargets.Find<AbstractSocket>(Arg(args, 2), head, out error);
                    if (socket == null) return PlaytestResult.Fail(error);
                    return await driver.PlaceInSocket(hand, socket);
                }
                case "set":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    var control = PlaytestTargets.Find<InteractableBase>(Arg(args, 2), head, out error);
                    if (control == null) return PlaytestResult.Fail(error);
                    ParseValues(args, 3, out var values, out bool steps, out bool hold);
                    return await driver.SetValue(hand, control, values, steps, hold);
                }
                case "button":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    if (!Enum.TryParse(Arg(args, 2), true, out ScriptedButton button))
                        return PlaytestResult.Fail("button must be trigger, grip, a or b");
                    string action = (Arg(args, 3) ?? "tap").ToLowerInvariant();
                    if (action == "down") return driver.SetButton(hand, button, true);
                    if (action == "up") return driver.SetButton(hand, button, false);
                    float seconds = FloatArg(args, 4, 0.15f);
                    driver.SetButton(hand, button, true);
                    await Awaitable.WaitForSecondsAsync(seconds);
                    driver.SetButton(hand, button, false);
                    return PlaytestResult.Pass($"{hand} {button} tapped for {seconds:0.##} s");
                }
                case "stick":
                {
                    if (!TryHand(args, 1, out var hand, out error)) return PlaytestResult.Fail(error);
                    var value = new Vector2(FloatArg(args, 2, 0f), FloatArg(args, 3, 0f));
                    var result = driver.SetThumbstick(hand, value);
                    if (args.Count <= 4 || !result.Ok) return result;
                    await Awaitable.WaitForSecondsAsync(FloatArg(args, 4, 0.5f));
                    return driver.SetThumbstick(hand, Vector2.zero);
                }
                case "screenshot":
                {
                    string path = Screenshot(Arg(args, 1));
                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();
                    return PlaytestResult.Pass(path);
                }
                case "speed":
                    driver.HandSpeed = FloatArg(args, 1, 0.8f);
                    return PlaytestResult.Pass($"hand speed {driver.HandSpeed:0.##} m/s");
                case "reach":
                    driver.MaxReach = FloatArg(args, 1, 0.95f);
                    return PlaytestResult.Pass(driver.MaxReach > 0f ? $"reach limit {driver.MaxReach:0.##} m" : "reach check off");
                case "force":
                    return await ExecuteForced(args, head);
                default:
                    return await ExecuteStory(args, run);
            }
        }

        private static async Awaitable<PlaytestResult> ExecuteForced(List<string> args, Vector3 head)
        {
            var driver = _driver;
            string error;
            switch ((Arg(args, 1) ?? string.Empty).ToLowerInvariant())
            {
                case "grab":
                {
                    if (!TryHand(args, 2, out var hand, out error)) return PlaytestResult.Fail(error);
                    var target = PlaytestTargets.Find<InteractableBase>(Arg(args, 3), head, out error);
                    if (target == null) return PlaytestResult.Fail(error);
                    return await driver.ForceGrab(hand, target);
                }
                case "press":
                {
                    var button = FindButton(Arg(args, 2), head, true, out error);
                    return button == null ? PlaytestResult.Fail(error) : driver.ForcePress(button);
                }
                case "set":
                {
                    var control = PlaytestTargets.Find<InteractableBase>(Arg(args, 2), head, out error);
                    if (control == null) return PlaytestResult.Fail(error);
                    ParseValues(args, 3, out var values, out bool steps, out _);
                    return driver.ForceSet(control, values, steps);
                }
                case "socket":
                {
                    var item = PlaytestTargets.Find<Socketable>(Arg(args, 2), head, out error);
                    if (item == null) return PlaytestResult.Fail(error);
                    var socket = PlaytestTargets.Find<AbstractSocket>(Arg(args, 3), head, out error);
                    if (socket == null) return PlaytestResult.Fail(error);
                    return await driver.ForceSocket(item, socket);
                }
                default:
                    return PlaytestResult.Fail("force needs grab, press, set or socket");
            }
        }

        #endregion

        #region Parsing

        private static List<string> Tokenize(string line)
        {
            var tokens = new List<string>();
            var current = new StringBuilder();
            bool quoted = false;
            bool any = false;

            foreach (char c in line)
            {
                if (c == '"')
                {
                    quoted = !quoted;
                    any = true;
                }
                else if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (any) tokens.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
                else
                {
                    current.Append(c);
                    any = true;
                }
            }

            if (any) tokens.Add(current.ToString());
            return tokens;
        }

        private static string Arg(List<string> args, int index) => index < args.Count ? args[index] : null;

        private static float FloatArg(List<string> args, int index, float fallback)
        {
            return index < args.Count && PlaytestTargets.TryParseFloat(args[index], out float value) ? value : fallback;
        }

        private static bool IsBoth(List<string> args, int index)
        {
            string token = Arg(args, index);
            return token == null || token.Equals("both", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryHand(List<string> args, int index, out HandIdentifier hand, out string error)
        {
            error = null;
            hand = HandIdentifier.None;
            switch ((Arg(args, index) ?? string.Empty).ToLowerInvariant())
            {
                case "left":
                case "l":
                    hand = HandIdentifier.Left;
                    return true;
                case "right":
                case "r":
                    hand = HandIdentifier.Right;
                    return true;
                default:
                    error = $"expected a hand (left or right) but got '{Arg(args, index)}'";
                    return false;
            }
        }

        private static bool TryPoint(List<string> args, int index, Vector3 near, out Vector3 point, out string error)
        {
            error = null;
            string token = Arg(args, index);
            if (PlaytestTargets.TryParseVector(token, out point)) return true;
            var target = PlaytestTargets.Find<Transform>(token, near, out error);
            if (target == null) return false;
            point = target.TryGetComponent(out Collider collider) ? collider.bounds.center : target.position;
            return true;
        }

        internal static MonoBehaviour FindButton(string token, Vector3 near, bool includeSwitches, out string error)
        {
            MonoBehaviour button = PlaytestTargets.Find<VRButton>(token, near, out error);
            if (button == null) button = PlaytestTargets.Find<VRToggleButton>(token, near, out _);
            if (button == null && includeSwitches) button = PlaytestTargets.Find<Switch>(token, near, out _);
            if (button != null) error = null;
            return button;
        }

        private static void ParseValues(List<string> args, int start, out float[] values, out bool steps, out bool hold)
        {
            var parsed = new List<float>();
            steps = false;
            hold = false;
            for (int i = start; i < args.Count; i++)
            {
                string token = args[i].ToLowerInvariant();
                if (token == "step" || token == "steps") steps = true;
                else if (token == "hold") hold = true;
                else if (PlaytestTargets.TryParseFloat(token, out float value)) parsed.Add(value);
            }

            values = parsed.ToArray();
        }

        private static string ErrorJson(string message)
        {
            return $"{{\"ok\":false,\"error\":{PlaytestTargets.Quote(message)}}}";
        }

        #endregion
    }
}
#endif
