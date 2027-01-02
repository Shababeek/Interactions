using System.Collections.Generic;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Which side is right when a scenario file and the scene differ.</summary>
    public enum ScenarioSource
    {
        /// <summary>The file is edited, and applying it updates the sequence and the scene.</summary>
        File,
        /// <summary>The scene is edited by hand, and the file is rewritten from it.</summary>
        Scene
    }

    /// <summary>A sequence and everything it waits for and does, as read from a scenario file.</summary>
    public class Scenario
    {
        /// <summary>Name of the sequence asset and of the object in the scene.</summary>
        public string name;
        /// <summary>Whether steps lead to other steps by condition, and not simply one after another.</summary>
        public bool branching;
        /// <summary>Which side is right when the file and the scene differ.</summary>
        public ScenarioSource source = ScenarioSource.File;
        /// <summary>Starts by itself when its object is enabled.</summary>
        public bool autostart;
        /// <summary>Leaves a step as soon as one of its conditional links becomes true. Branching only.</summary>
        public bool watch;
        /// <summary>Seconds before it starts.</summary>
        public float? delay;
        /// <summary>Voice volume, 0 to 1.</summary>
        public float? volume;
        /// <summary>Voice pitch, 0.1 to 2.</summary>
        public float? pitch;
        /// <summary>Path of the Variable Container for new variables and events. Next to the file by default.</summary>
        public string container;
        /// <summary>Name of the first step, when it is not the first in the file. Branching only.</summary>
        public string entry;
        /// <summary>Variables it declares.</summary>
        public readonly List<ScenarioVariable> variables = new();
        /// <summary>Events it declares.</summary>
        public readonly List<string> events = new();
        /// <summary>The steps in order.</summary>
        public readonly List<ScenarioStep> steps = new();
    }

    /// <summary>A variable a scenario declares.</summary>
    public class ScenarioVariable
    {
        /// <summary>Short type name, such as float or bool.</summary>
        public string type;
        /// <summary>Asset name.</summary>
        public string name;
        /// <summary>Starting value, or null to leave it alone.</summary>
        public string value;
        internal int line;
    }

    /// <summary>One step of a scenario.</summary>
    public class ScenarioStep
    {
        /// <summary>Name, unique in the scenario.</summary>
        public string name;
        /// <summary>Name it had before, so a renamed step keeps its identity.</summary>
        public string was;
        /// <summary>Clip to play, by name or path.</summary>
        public string audio;
        /// <summary>Seconds before the clip plays.</summary>
        public float? audioDelay;
        /// <summary>Finishes when the clip ends.</summary>
        public bool waitAudio;
        /// <summary>May be finished before it starts.</summary>
        public bool early;
        /// <summary>What can finish the step. The first to happen does.</summary>
        public readonly List<ScenarioWait> waits = new();
        /// <summary>What the step does when it starts and finishes.</summary>
        public readonly List<ScenarioEffect> effects = new();
        /// <summary>Where it can lead. The first whose condition holds is taken.</summary>
        public readonly List<ScenarioLink> links = new();
        internal int line;
    }

    /// <summary>One way to finish a step: a sequence action and its fields.</summary>
    public class ScenarioWait
    {
        /// <summary>Action type name, with or without "Action" at the end.</summary>
        public string action;
        /// <summary>Field names and values, in order.</summary>
        public readonly List<KeyValuePair<string, string>> fields = new();
        /// <summary>The check to wait for, when the action is ConditionAction.</summary>
        public ScenarioCheck check;
        internal int line;
    }

    /// <summary>A comparison of a variable with a value.</summary>
    public class ScenarioCheck
    {
        /// <summary>Variable name.</summary>
        public string variable;
        /// <summary>One of = != &gt; &lt; &gt;= &lt;=.</summary>
        public string op;
        /// <summary>Value to compare with.</summary>
        public string value;
    }

    /// <summary>What a step can do.</summary>
    public enum ScenarioVerb
    {
        /// <summary>Sets a variable.</summary>
        Set,
        /// <summary>Raises an event.</summary>
        Raise,
        /// <summary>Turns an object on.</summary>
        Show,
        /// <summary>Turns an object off.</summary>
        Hide,
        /// <summary>Calls a public method of a component.</summary>
        Call
    }

    /// <summary>Something a step does when it starts or finishes.</summary>
    public class ScenarioEffect
    {
        /// <summary>Happens when the step finishes, and not when it starts.</summary>
        public bool onFinish;
        /// <summary>What it does.</summary>
        public ScenarioVerb verb;
        /// <summary>Variable, event or object.</summary>
        public string target;
        /// <summary>Component.Method for a call.</summary>
        public string method;
        /// <summary>Value to set, or the argument of a call. Null for none.</summary>
        public string value;
        internal int line;
    }

    /// <summary>A way from one step to another.</summary>
    public class ScenarioLink
    {
        /// <summary>Step it leads to, or null to end the sequence.</summary>
        public string target;
        /// <summary>When it may be taken. Null for always.</summary>
        public ScenarioCheck check;
        /// <summary>Event raised when it is taken.</summary>
        public string raise;
        /// <summary>Label shown in the graph.</summary>
        public string label;
        internal int line;
    }
}
