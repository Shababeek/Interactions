#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Shababeek.Diagnostics;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    public static partial class Playtest
    {
        private const string StoryHelp =
            "  expect <condition>                 fails the script when it is not true right now\n" +
            "  until <condition> [within <s>]     waits for it, 5 s by default\n" +
            "  var <name> [value]                 read a variable, or write it (forced)\n" +
            "  event <name>                       raise an event (forced)\n" +
            "  step complete [sequence]           finish the current step (forced)\n" +
            "  step goto <sequence> <step|index>  replay earlier steps and land on one (forced)\n" +
            "  sequence <start|reset> <name>      (forced)\n" +
            "Conditions:\n" + PlaytestCondition.Help;

        /// <summary>
        /// JSON of what happened: variable changes, events, steps, grabs, presses and socketing. Pass the
        /// returned lastId next time to get only what is new. Hover entries are left out unless asked for.
        /// </summary>
        public static string Journal(int sinceId = 0, int max = 60, bool includeHover = false)
        {
            if (!Application.isPlaying) return ErrorJson("enter play mode first");
            BeginMonitors();

            var entries = ActivityMonitor.Since(sinceId);
            if (!includeHover) entries.RemoveAll(entry => entry.What.StartsWith("hover", StringComparison.Ordinal));
            int first = Mathf.Max(0, entries.Count - max);

            var json = new StringBuilder(2048);
            json.Append("{\"ok\":true,\"lastId\":").Append(ActivityMonitor.LastId);
            json.Append(",\"skipped\":").Append(first);
            json.Append(",\"entries\":[");
            for (int i = first; i < entries.Count; i++)
            {
                if (i > first) json.Append(',');
                AppendEntry(json, entries[i]);
            }

            return json.Append("]}").ToString();
        }

        /// <summary>JSON of loaded variables and their values. Filter by part of a name or file.</summary>
        public static string Variables(string filter = null) => PlaytestAssets.DescribeVariables(filter);

        /// <summary>JSON of the running sequences and the step each one waits on.</summary>
        public static string Sequences() => PlaytestAssets.DescribeSequences();

        private static void BeginMonitors()
        {
            ActivityMonitor.StartRecording();
            AudioMonitor.Begin();
        }

        private static void AppendEntry(StringBuilder json, ActivityMonitor.Entry entry)
        {
            json.Append("{\"t\":").Append(PlaytestTargets.Number(entry.Time));
            json.Append(",\"kind\":").Append(PlaytestTargets.Quote(entry.Kind.ToString()));
            json.Append(",\"name\":").Append(PlaytestTargets.Quote(entry.Name));
            json.Append(",\"what\":").Append(PlaytestTargets.Quote(entry.What));
            if (entry.Value != null) json.Append(",\"value\":").Append(PlaytestTargets.Quote(entry.Value));
            if (entry.Count > 1)
            {
                json.Append(",\"times\":").Append(entry.Count);
                json.Append(",\"from\":").Append(PlaytestTargets.Quote(entry.FirstValue));
            }

            json.Append('}');
        }

        private static async Awaitable<PlaytestResult> ExecuteStory(List<string> args, ScriptRun run)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "expect":
                {
                    var condition = PlaytestCondition.Parse(args.GetRange(1, args.Count - 1), run.SinceId, run.SinceTime);
                    bool ok = condition.Check(_driver.HeadPosition, out string actual);
                    return ok ? PlaytestResult.Pass(actual) : PlaytestResult.Fail(actual);
                }
                case "until":
                    return await Until(args, run);
                case "var":
                {
                    var variable = PlaytestAssets.Find<ScriptableVariable>(Arg(args, 1), out string error);
                    if (variable == null) return PlaytestResult.Fail(error);
                    if (args.Count < 3) return PlaytestResult.Pass($"{variable.name} is {variable}");
                    return PlaytestAssets.TryWrite(variable, args[2], out error)
                        ? PlaytestResult.ForcedPass($"{variable.name} set to {variable}")
                        : PlaytestResult.Fail(error);
                }
                case "event":
                {
                    var gameEvent = PlaytestAssets.Find<GameEvent>(Arg(args, 1), out string error);
                    if (gameEvent == null) return PlaytestResult.Fail(error);
                    gameEvent.Raise();
                    return PlaytestResult.ForcedPass($"{gameEvent.name} raised");
                }
                case "step":
                    return ControlStep(args);
                case "sequence":
                    return ControlSequence(args);
                default:
                    return PlaytestResult.Fail($"unknown command '{args[0]}'. See Playtest.Help");
            }
        }

        private static async Awaitable<PlaytestResult> Until(List<string> args, ScriptRun run)
        {
            float timeout = 5f;
            int count = args.Count - 1;
            if (args.Count > 3 && args[args.Count - 2].Equals("within", StringComparison.OrdinalIgnoreCase)
                               && PlaytestTargets.TryParseFloat(args[args.Count - 1], out timeout)) count -= 2;

            var condition = PlaytestCondition.Parse(args.GetRange(1, count), run.SinceId, run.SinceTime);
            float started = Time.time;
            while (true)
            {
                if (condition.Check(_driver.HeadPosition, out string actual))
                    return PlaytestResult.Pass($"{actual}, after {Time.time - started:0.0} s");
                if (_abortRequested) return PlaytestResult.Fail("aborted");
                if (Time.time - started >= timeout) return PlaytestResult.Fail($"still not true after {timeout:0.#} s: {actual}");
                await Awaitable.NextFrameAsync(_driver.destroyCancellationToken);
            }
        }

        private static PlaytestResult ControlStep(List<string> args)
        {
            string action = (Arg(args, 1) ?? string.Empty).ToLowerInvariant();
            if (action == "complete")
            {
                var running = PlaytestAssets.RunningSequences();
                string wanted = Arg(args, 2);
                if (wanted != null) running.RemoveAll(s => s.Node.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0);
                if (running.Count == 0) return PlaytestResult.Fail("no such sequence is running");
                if (running.Count > 1)
                    return PlaytestResult.Fail("several sequences are running, name one: " + string.Join(", ", running.ConvertAll(s => s.Node.name)));
                running[0].Current.CompleteStep();
                return PlaytestResult.ForcedPass($"completed {running[0].Current.name}");
            }

            if (action != "goto") return PlaytestResult.Fail("step needs complete or goto");

            var node = PlaytestAssets.Find<SequenceNode>(Arg(args, 2), out string error);
            if (node == null) return PlaytestResult.Fail(error);
            var steps = node is Sequence sequence ? sequence.Steps : node is BranchingSequence branching ? branching.AllSteps : null;
            if (steps == null) return PlaytestResult.Fail($"{node.name} is not a sequence");

            string target = Arg(args, 3) ?? string.Empty;
            if (!int.TryParse(target, out int index))
                index = steps.FindIndex(s => s != null && s.name.EndsWith(target, StringComparison.OrdinalIgnoreCase));
            if (target.Length == 0 || index < 0 || index >= steps.Count)
                return PlaytestResult.Fail($"{node.name} has no step '{target}'; it has {steps.Count}, counted from 0");

            if (node is Sequence linear) linear.RestoreToStep(index);
            else ((BranchingSequence)node).RestoreToStep(index);
            return PlaytestResult.ForcedPass($"{node.name} is now at {steps[index].name}");
        }

        private static PlaytestResult ControlSequence(List<string> args)
        {
            var node = PlaytestAssets.Find<SequenceNode>(Arg(args, 2), out string error);
            if (node == null) return PlaytestResult.Fail(error);
            if (node is Sequencing.Step) return PlaytestResult.Fail($"{node.name} is a step, not a sequence");
            switch ((Arg(args, 1) ?? string.Empty).ToLowerInvariant())
            {
                case "start":
                    node.Begin();
                    return PlaytestResult.ForcedPass($"{node.name} started");
                case "reset":
                    if (node is Sequence linear) linear.Reset();
                    else if (node is BranchingSequence branching) branching.Reset();
                    return PlaytestResult.ForcedPass($"{node.name} reset");
                default:
                    return PlaytestResult.Fail("sequence needs start or reset");
            }
        }
    }
}
#endif
