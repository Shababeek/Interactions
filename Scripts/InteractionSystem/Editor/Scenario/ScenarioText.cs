using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Shababeek.ReactiveVars.Editors;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Reads and writes scenario files. One line says one thing, and everything after a step line belongs to that step.</summary>
    public static class ScenarioText
    {
        /// <summary>The whole format, written for whoever has to produce a file.</summary>
        public const string Help =
@"sequence <Name>                 steps one after another, or:
branching <Name>                steps that lead to others by condition; starts at the first step
source file | scene             which side is right. file: applying updates the scene. scene: the file is rewritten from the scene
autostart                       starts by itself
delay <seconds>   volume <0..1>   pitch <0.1..2>
watch                           branching: leave a step as soon as a conditional 'go' becomes true
entry <Step>                    branching: first step, when it is not the first in the file
container <path.asset>          where new variables and events go
bool|int|float|text|vector2|vector3|color <Name> [= <value>]
event <Name>

step <Name> [was <OldName>]     'was' renames a step and keeps what points to it
  audio <clip> [after <seconds>]
  early                         may be finished before it starts
  wait audio                    until the clip ends
  wait <seconds> seconds
  wait event <Name>
  wait <Variable> <op> <value>  op: = != > < >= <=
  wait <Action> <field>=<value> ...    any sequence action, for example: wait Lever lever=Valve targetValue=1
  on start <effect>             effects: set <Variable> = <value>
  on finish <effect>                     raise <Event>
                                         show <Object>   hide <Object>
                                         call <Object> <Component>.<Method> [<value>]
  go <Step>|end [if <Variable> <op> <value>] [raise <Event>] [as <label>]

Several waits: the first to happen finishes the step. Several go lines: the first that holds is taken.
Quote names with spaces. # starts a comment. Objects are names or hierarchy paths.";

        private static readonly string[] Operators = { "!=", ">=", "<=", "==", "=", ">", "<" };
        private static readonly Regex SourceLine = new(@"^[ \t]*source[ \t]+\w+[ \t]*(?=#|\r|\n|$)", RegexOptions.Multiline | RegexOptions.IgnoreCase);

        #region Reading

        /// <summary>Reads a scenario. Problems are listed with their line number; the result is then incomplete.</summary>
        public static Scenario Parse(string text, List<string> errors)
        {
            var scenario = new Scenario();
            ScenarioStep step = null;
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                try
                {
                    var words = new Words(lines[i]);
                    if (words.AtEnd) continue;
                    if (scenario.name == null) ReadTitle(scenario, words);
                    else if (words.Take("step"))
                    {
                        step = new ScenarioStep { line = i + 1, name = words.Next("a step name") };
                        if (words.Take("was")) step.was = words.Next("the old name");
                        scenario.steps.Add(step);
                    }
                    else if (step == null) ReadSetting(scenario, words, i + 1);
                    else ReadStepLine(step, words, i + 1);

                    words.ExpectEnd();
                }
                catch (FormatException problem)
                {
                    errors.Add($"Line {i + 1}: {problem.Message}");
                    if (scenario.name == null) return scenario;
                }
            }

            if (scenario.name == null) errors.Add("The file is empty. The first line is 'sequence <Name>' or 'branching <Name>'.");
            return scenario;
        }

        private static void ReadTitle(Scenario scenario, Words words)
        {
            if (words.Take("branching")) scenario.branching = true;
            else if (!words.Take("sequence")) throw new FormatException("The first line is 'sequence <Name>' or 'branching <Name>'.");
            scenario.name = words.Next("a name");
        }

        private static void ReadSetting(Scenario scenario, Words words, int line)
        {
            string key = words.Next("a setting");
            switch (key.ToLowerInvariant())
            {
                case "source":
                    string source = words.Next("file or scene");
                    if (!Enum.TryParse(source, true, out scenario.source)) throw new FormatException($"source is 'file' or 'scene', not '{source}'.");
                    return;
                case "autostart": scenario.autostart = true; return;
                case "watch": scenario.watch = true; return;
                case "delay": scenario.delay = words.Number("seconds"); return;
                case "volume": scenario.volume = words.Number("a volume"); return;
                case "pitch": scenario.pitch = words.Number("a pitch"); return;
                case "container": scenario.container = words.Next("a path"); return;
                case "entry": scenario.entry = words.Next("a step name"); return;
                case "event": scenario.events.Add(words.Next("an event name")); return;
            }

            if (ReactiveAssets.TypeOf(key) == null) throw new FormatException($"'{key}' is not a setting or a variable type. Steps start with 'step <Name>'.");
            var variable = new ScenarioVariable { type = key.ToLowerInvariant(), name = words.Next("a variable name"), line = line };
            if (words.Take("=")) variable.value = words.Next("a value");
            scenario.variables.Add(variable);
        }

        private static void ReadStepLine(ScenarioStep step, Words words, int line)
        {
            string key = words.Next("a step line");
            switch (key.ToLowerInvariant())
            {
                case "audio":
                    step.audio = words.Next("a clip");
                    if (words.Take("after")) step.audioDelay = words.Number("seconds");
                    return;
                case "early": step.early = true; return;
                case "wait": ReadWait(step, words, line); return;
                case "on": step.effects.Add(ReadEffect(words, line)); return;
                case "go": step.links.Add(ReadLink(words, line)); return;
                default: throw new FormatException($"'{key}' is not something a step can have. Use audio, early, wait, on or go.");
            }
        }

        private static void ReadWait(ScenarioStep step, Words words, int line)
        {
            string first = words.Next("what to wait for", out bool quoted);
            if (!quoted && first.Equals("audio", StringComparison.OrdinalIgnoreCase) && words.AtEnd)
            {
                step.waitAudio = true;
                return;
            }

            var wait = new ScenarioWait { line = line };
            step.waits.Add(wait);
            if (words.PeekOperator != null)
            {
                wait.action = "ConditionAction";
                wait.check = ReadCheck(first, words);
            }
            else if (words.Take("seconds") || words.Take("second"))
            {
                if (!TryNumber(first, out _)) throw new FormatException($"'{first}' is not a number of seconds.");
                wait.action = "TimerAction";
                wait.fields.Add(new KeyValuePair<string, string>("time", first));
            }
            else if (!quoted && first.Equals("event", StringComparison.OrdinalIgnoreCase))
            {
                wait.action = "GameEventAction";
                wait.fields.Add(new KeyValuePair<string, string>("gameEvent", words.Next("an event name")));
            }
            else
            {
                wait.action = first;
                while (!words.AtEnd)
                {
                    string field = words.Next("a field");
                    if (!words.Take("=")) throw new FormatException($"'{field}' needs a value, as in {field}=something.");
                    wait.fields.Add(new KeyValuePair<string, string>(field, words.Next("a value")));
                }
            }
        }

        private static ScenarioEffect ReadEffect(Words words, int line)
        {
            var effect = new ScenarioEffect { line = line };
            if (words.Take("finish")) effect.onFinish = true;
            else if (!words.Take("start")) throw new FormatException("Write 'on start' or 'on finish'.");

            string verb = words.Next("set, raise, show, hide or call");
            if (!Enum.TryParse(verb, true, out effect.verb) || TryNumber(verb, out _)) throw new FormatException($"'{verb}' is not set, raise, show, hide or call.");
            effect.target = words.Next("a name");
            if (effect.verb == ScenarioVerb.Set)
            {
                if (!words.Take("=")) throw new FormatException("Write 'set <Variable> = <value>'.");
                effect.value = words.Next("a value");
            }
            else if (effect.verb == ScenarioVerb.Call)
            {
                effect.method = words.Next("Component.Method");
                if (!words.AtEnd) effect.value = words.Next("a value");
            }

            return effect;
        }

        private static ScenarioLink ReadLink(Words words, int line)
        {
            string target = words.Next("a step name or end", out bool quoted);
            var link = new ScenarioLink { line = line, target = !quoted && target.Equals("end", StringComparison.OrdinalIgnoreCase) ? null : target };
            if (words.Take("if")) link.check = ReadCheck(words.Next("a variable name"), words);
            if (words.Take("raise")) link.raise = words.Next("an event name");
            if (words.Take("as")) link.label = words.Next("a label");
            return link;
        }

        private static ScenarioCheck ReadCheck(string variable, Words words)
        {
            string op = words.PeekOperator ?? throw new FormatException($"'{variable}' needs a comparison, as in {variable} > 0.5.");
            words.Take(op);
            return new ScenarioCheck { variable = variable, op = op == "==" ? "=" : op, value = words.Next("a value") };
        }

        internal static bool TryNumber(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

        /// <summary>The words of one line. Operators are words of their own, and quotes keep spaces together.</summary>
        private sealed class Words
        {
            private readonly List<(string text, bool quoted)> _words = new();
            private int _next;

            public Words(string line)
            {
                int i = 0;
                while (i < line.Length)
                {
                    if (char.IsWhiteSpace(line[i])) i++;
                    else if (line[i] == '#') return;
                    else if (line[i] == '"') i = ReadQuoted(line, i + 1);
                    else if (OperatorAt(line, i) is { } op)
                    {
                        _words.Add((op, false));
                        i += op.Length;
                    }
                    else
                    {
                        int start = i;
                        while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] != '"' && OperatorAt(line, i) == null) i++;
                        _words.Add((line.Substring(start, i - start), false));
                    }
                }
            }

            private int ReadQuoted(string line, int i)
            {
                var text = new StringBuilder();
                for (; i < line.Length; i++)
                {
                    if (line[i] == '\\' && i + 1 < line.Length && (line[i + 1] == '"' || line[i + 1] == '\\')) text.Append(line[++i]);
                    else if (line[i] == '"')
                    {
                        _words.Add((text.ToString(), true));
                        return i + 1;
                    }
                    else text.Append(line[i]);
                }

                throw new FormatException("A quote is never closed.");
            }

            private static string OperatorAt(string line, int index)
            {
                foreach (string op in Operators)
                    if (string.CompareOrdinal(line, index, op, 0, op.Length) == 0) return op;
                return null;
            }

            public bool AtEnd => _next >= _words.Count;

            public string PeekOperator => !AtEnd && !_words[_next].quoted && Operators.Contains(_words[_next].text) ? _words[_next].text : null;

            public bool Take(string word)
            {
                if (AtEnd || _words[_next].quoted || !_words[_next].text.Equals(word, StringComparison.OrdinalIgnoreCase)) return false;
                _next++;
                return true;
            }

            public string Next(string what) => Next(what, out _);

            public string Next(string what, out bool quoted)
            {
                if (AtEnd || PeekOperator != null) throw new FormatException($"Expected {what}.");
                quoted = _words[_next].quoted;
                return _words[_next++].text;
            }

            public float Number(string what)
            {
                string text = Next(what);
                return TryNumber(text, out float number) ? number : throw new FormatException($"Expected {what}, not '{text}'.");
            }

            public void ExpectEnd()
            {
                if (!AtEnd) throw new FormatException($"'{_words[_next].text}' is not expected here.");
            }
        }

        #endregion

        #region Writing

        /// <summary>Writes a scenario as text that <see cref="Parse"/> reads back the same.</summary>
        public static string Write(Scenario scenario, IEnumerable<string> notes = null)
        {
            var text = new StringBuilder();
            text.Append(scenario.branching ? "branching " : "sequence ").AppendLine(Quote(scenario.name));
            text.Append("source ").AppendLine(scenario.source.ToString().ToLowerInvariant());
            if (scenario.autostart) text.AppendLine("autostart");
            if (scenario.watch) text.AppendLine("watch");
            if (scenario.delay.HasValue) text.Append("delay ").AppendLine(Number(scenario.delay.Value));
            if (scenario.volume.HasValue) text.Append("volume ").AppendLine(Number(scenario.volume.Value));
            if (scenario.pitch.HasValue) text.Append("pitch ").AppendLine(Number(scenario.pitch.Value));
            if (scenario.entry != null) text.Append("entry ").AppendLine(Quote(scenario.entry));
            if (scenario.container != null) text.Append("container ").AppendLine(Quote(scenario.container));

            if (scenario.variables.Count + scenario.events.Count > 0) text.AppendLine();
            foreach (var variable in scenario.variables)
            {
                text.Append(variable.type).Append(' ').Append(Quote(variable.name));
                if (variable.value != null) text.Append(" = ").Append(Quote(variable.value));
                text.AppendLine();
            }

            foreach (string name in scenario.events) text.Append("event ").AppendLine(Quote(name));
            foreach (var step in scenario.steps) WriteStep(text, step);

            if (notes != null && notes.Any())
            {
                text.AppendLine().AppendLine("# In the scene, but not in this file:");
                foreach (string note in notes) text.Append("# ").AppendLine(note);
            }

            return text.ToString().Replace("\r\n", "\n");
        }

        /// <summary>Changes only the source line of a file and keeps everything else, comments included.</summary>
        public static string WithSource(string text, ScenarioSource source)
        {
            string line = "source " + source.ToString().ToLowerInvariant();
            if (SourceLine.IsMatch(text)) return SourceLine.Replace(text, line, 1);

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            int title = Array.FindIndex(lines, candidate => candidate.TrimStart().Length > 0 && !candidate.TrimStart().StartsWith("#"));
            if (title < 0) return text;
            lines[title] += "\n" + line;
            return string.Join("\n", lines);
        }

        private static void WriteStep(StringBuilder text, ScenarioStep step)
        {
            text.AppendLine().Append("step ").Append(Quote(step.name));
            if (step.was != null) text.Append(" was ").Append(Quote(step.was));
            text.AppendLine();
            if (step.audio != null)
            {
                text.Append("  audio ").Append(Quote(step.audio));
                if (step.audioDelay.HasValue) text.Append(" after ").Append(Number(step.audioDelay.Value));
                text.AppendLine();
            }

            if (step.early) text.AppendLine("  early");
            foreach (var effect in step.effects.Where(effect => !effect.onFinish)) text.Append("  on start ").AppendLine(Describe(effect));
            if (step.waitAudio) text.AppendLine("  wait audio");
            foreach (var wait in step.waits) text.Append("  wait ").AppendLine(Describe(wait));
            foreach (var effect in step.effects.Where(effect => effect.onFinish)) text.Append("  on finish ").AppendLine(Describe(effect));
            foreach (var link in step.links) text.Append("  go ").AppendLine(Describe(link));
        }

        private static string Describe(ScenarioLink link)
        {
            string text = link.target == null ? "end" : Quote(link.target);
            if (link.check != null) text += " if " + Describe(link.check);
            if (link.raise != null) text += " raise " + Quote(link.raise);
            if (link.label != null) text += " as " + Quote(link.label);
            return text;
        }

        internal static string Describe(ScenarioWait wait)
        {
            if (wait.check != null) return Describe(wait.check);
            if (wait.fields.Count == 1 && wait.action == "TimerAction" && wait.fields[0].Key == "time") return wait.fields[0].Value + " seconds";
            if (wait.fields.Count == 1 && wait.action == "GameEventAction") return "event " + Quote(wait.fields[0].Value);
            string action = wait.action.EndsWith("Action", StringComparison.Ordinal) && wait.action.Length > 6 ? wait.action.Substring(0, wait.action.Length - 6) : wait.action;
            return string.Join(" ", wait.fields.Select(field => $"{field.Key}={Quote(field.Value)}").Prepend(action));
        }

        internal static string Describe(ScenarioEffect effect)
        {
            string start = $"{effect.verb.ToString().ToLowerInvariant()} {Quote(effect.target)}";
            if (effect.verb == ScenarioVerb.Set) return $"{start} = {Quote(effect.value)}";
            if (effect.verb != ScenarioVerb.Call) return start;
            return effect.value == null ? $"{start} {effect.method}" : $"{start} {effect.method} {Quote(effect.value)}";
        }

        private static string Describe(ScenarioCheck check) => $"{Quote(check.variable)} {check.op} {Quote(check.value)}";

        internal static string Number(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);

        private static string Quote(string text)
        {
            bool plain = text.Length > 0 && text.All(letter => !char.IsWhiteSpace(letter) && "\"#=<>!\\".IndexOf(letter) < 0)
                         && !text.Equals("end", StringComparison.OrdinalIgnoreCase) && !text.Equals("event", StringComparison.OrdinalIgnoreCase)
                         && !text.Equals("audio", StringComparison.OrdinalIgnoreCase);
            return plain ? text : "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        #endregion
    }
}
