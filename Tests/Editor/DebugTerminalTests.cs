using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class DebugTerminalTests
    {
        [Test] public void OsascriptArgumentsWrapTheCommandInATerminalDoScript()
        {
            string args = DebugTerminal.OsascriptArgumentsFor("tail -n +1 -f '/p/nvim.err'");
            Assert.AreEqual("-e 'tell application \"Terminal\"\nactivate\ndo script \"tail -n +1 -f '\\''/p/nvim.err'\\''\"\nend tell'", args);
        }

        [Test] public void OffMacTheCommandIsReportedNotRun()
        {
            if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXEditor) Assert.Ignore("macOS runs it");
            DebugTerminal.OpenStderrTail();
            StringAssert.Contains("tail -n +1 -f", DebugTerminal.LastReport);
        }

        [Test] public void QueuedReportsAllDrainKeepingTheLastAsLastReport()
        {
            DebugTerminal.EnqueueForTests("first report", true);
            DebugTerminal.EnqueueForTests("second report", false);

            int drained = DebugTerminal.DrainForTests();

            Assert.AreEqual(2, drained);
            Assert.AreEqual("second report", DebugTerminal.LastReport);
        }
    }
}
