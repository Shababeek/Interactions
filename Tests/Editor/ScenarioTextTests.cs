using System.Collections.Generic;
using NUnit.Framework;
using Shababeek.Interactions.Editors;

namespace Shababeek.Interactions.Tests
{
    public class ScenarioTextTests
    {
        private const string Boiler = @"# The boiler overheats.
branching Boiler
source file
autostart
watch
delay 1.5

float Pressure = 0
text Status = ""All good""
event BoilerDone

step Open
  audio Intro after 0.5
  on start set Status = ""Open the valve""
  on start show ""Warning Light""
  wait Lever lever=Room/Valve targetValue=1
  wait 30 seconds
  on finish call Siren AudioSource.volume 0.2
  go Burst if Pressure >= 0.8 raise BoilerDone as ""too late""
  go Done

step Burst was Explode
  wait audio
  audio Bang
  go end

step Done
  wait event BoilerDone
  wait Pressure<0.1
";

        private static Scenario Read(string text)
        {
            var errors = new List<string>();
            var scenario = ScenarioText.Parse(text, errors);
            Assert.IsEmpty(errors);
            return scenario;
        }

        private static string FirstError(string text)
        {
            var errors = new List<string>();
            ScenarioText.Parse(text, errors);
            Assert.IsNotEmpty(errors);
            return errors[0];
        }

        [Test]
        public void Reads_every_kind_of_line()
        {
            var scenario = Read(Boiler);
            Assert.IsTrue(scenario.branching && scenario.autostart && scenario.watch);
            Assert.AreEqual(1.5f, scenario.delay);
            Assert.AreEqual("All good", scenario.variables[1].value);
            Assert.AreEqual(3, scenario.steps.Count);

            var open = scenario.steps[0];
            Assert.AreEqual(0.5f, open.audioDelay);
            Assert.AreEqual(3, open.effects.Count);
            Assert.AreEqual("AudioSource.volume", open.effects[2].method);
            Assert.IsTrue(open.effects[2].onFinish);
            Assert.AreEqual("Lever", open.waits[0].action);
            Assert.AreEqual("Room/Valve", open.waits[0].fields[0].Value);
            Assert.AreEqual(">=", open.links[0].check.op);
            Assert.AreEqual("too late", open.links[0].label);
            Assert.IsNull(open.links[1].check);

            Assert.AreEqual("Explode", scenario.steps[1].was);
            Assert.IsNull(scenario.steps[1].links[0].target);
            Assert.AreEqual("GameEventAction", scenario.steps[2].waits[0].action);
            Assert.AreEqual("0.1", scenario.steps[2].waits[1].check.value);
        }

        [Test]
        public void Written_text_reads_back_the_same()
        {
            string once = ScenarioText.Write(Read(Boiler));
            Assert.AreEqual(once, ScenarioText.Write(Read(once)));
        }

        [Test]
        public void Names_that_look_like_keywords_survive()
        {
            var scenario = new Scenario { name = "A \"quoted\" name", branching = true };
            scenario.steps.Add(new ScenarioStep { name = "end" });
            scenario.steps[0].links.Add(new ScenarioLink { target = "end" });
            var read = Read(ScenarioText.Write(scenario));
            Assert.AreEqual(scenario.name, read.name);
            Assert.AreEqual("end", read.steps[0].links[0].target);
        }

        [Test]
        public void Errors_name_the_line()
        {
            StringAssert.StartsWith("Line 3:", FirstError("sequence A\nstep One\n  jump Two"));
            StringAssert.Contains("never closed", FirstError("sequence A\nstep \"One"));
            StringAssert.Contains("not expected", FirstError("sequence A\nautostart now"));
            StringAssert.Contains("first line", FirstError("step One"));
        }

        [Test]
        public void Changing_the_source_keeps_the_rest()
        {
            string changed = ScenarioText.WithSource(Boiler, ScenarioSource.Scene);
            Assert.AreEqual(ScenarioSource.Scene, Read(changed).source);
            StringAssert.Contains("# The boiler overheats.", changed);
            Assert.AreEqual(ScenarioSource.Scene, Read(ScenarioText.WithSource("# note\nsequence A\nstep One", ScenarioSource.Scene)).source);
        }

        [Test]
        public void Difference_names_the_step()
        {
            var changes = ScenarioFile.Difference("sequence A\nstep One\n  wait 1 seconds", "sequence A\nstep One\n  wait 2 seconds");
            CollectionAssert.AreEqual(new[] { "+ step One: wait 2 seconds", "- step One: wait 1 seconds" }, changes);
        }
    }
}
