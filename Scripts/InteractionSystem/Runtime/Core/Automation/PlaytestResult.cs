#if UNITY_EDITOR
namespace Shababeek.Interactions.Automation
{
    /// <summary>Outcome of one playtest action.</summary>
    public readonly struct PlaytestResult
    {
        /// <summary>Whether the action did what was asked.</summary>
        public readonly bool Ok;

        /// <summary>What happened, or why it failed.</summary>
        public readonly string Message;

        /// <summary>True when the action bypassed the physical hand path.</summary>
        public readonly bool Forced;

        private PlaytestResult(bool ok, string message, bool forced)
        {
            Ok = ok;
            Message = message;
            Forced = forced;
        }

        /// <summary>A successful physical action.</summary>
        public static PlaytestResult Pass(string message = "ok") => new(true, message, false);

        /// <summary>A failed action.</summary>
        public static PlaytestResult Fail(string message) => new(false, message, false);

        /// <summary>A successful action that skipped the physical path.</summary>
        public static PlaytestResult ForcedPass(string message) => new(true, message, true);

        /// <summary>Readable summary.</summary>
        public override string ToString() => (Ok ? "OK" : "FAIL") + (Forced ? " (forced)" : "") + ": " + Message;
    }
}
#endif
