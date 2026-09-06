using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class AttachLinkTests
    {
        [Test] public void CommandOpensOrJoinsATmuxSessionRunningARemoteUi()
        {
            string cmd = AttachLink.Command("/opt/homebrew/bin/nvim", "/tmp/nvim-HASHIMOTO.sock", "HASHIMOTO");
            Assert.AreEqual(
                "tmux new-session -A -s 'nvim-HASHIMOTO' \"'/opt/homebrew/bin/nvim' --server '/tmp/nvim-HASHIMOTO.sock' --remote-ui\"",
                cmd);
        }

        [Test] public void DoubleQuoteEscapesWhatTheShellExpandsInsideDoubleQuotes()
        {
            Assert.AreEqual("\"a b\"", ShellScripts.DoubleQuote("a b"));
            Assert.AreEqual("\"\\$x \\\"q\\\" \\` \\\\\"", ShellScripts.DoubleQuote("$x \"q\" ` \\"));
        }

        [Test] public void SessionNameFollowsTheSocketName() =>
            Assert.AreEqual("nvim-My-Game", AttachLink.TmuxSessionName("My-Game"));
    }
}
