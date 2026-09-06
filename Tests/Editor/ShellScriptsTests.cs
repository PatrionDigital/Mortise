using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class ShellScriptsTests
    {
        [Test] public void QuoteWrapsAndEscapesSingleQuotes()
        {
            Assert.AreEqual("''", ShellScripts.Quote(""));
            Assert.AreEqual("'a b'", ShellScripts.Quote("a b"));
            Assert.AreEqual("'it'\\''s'", ShellScripts.Quote("it's"));
        }

        [Test] public void StartScriptLaunchesHeadlessListenerDetachedWithShellOwnedRedirection()
        {
            string s = ShellScripts.BuildStartScript(
                "/opt/homebrew/bin/nvim", "/tmp/nvim-X.sock", "/p/Library/Mortise",
                "/p/Library/Mortise/nvim.pid", "/p/Library/Mortise/nvim.out", "/p/Library/Mortise/nvim.err");
            StringAssert.Contains("mkdir -p '/p/Library/Mortise'", s);
            StringAssert.Contains("rm -f '/tmp/nvim-X.sock'", s);
            StringAssert.Contains("'/opt/homebrew/bin/nvim' --headless --listen '/tmp/nvim-X.sock' < /dev/null > '/p/Library/Mortise/nvim.out' 2> '/p/Library/Mortise/nvim.err' &", s);
            StringAssert.Contains("printf 'pid=%s\\n' \"$n\" > '/p/Library/Mortise/nvim.pid'", s);
            StringAssert.Contains("printf 'started=%s\\n' \"$(ps -p \"$n\" -o lstart= 2>/dev/null)\" >> '/p/Library/Mortise/nvim.pid'", s);
            StringAssert.DoesNotContain("nohup", s);   // setsid/nohup not needed: sh exits, nvim is reparented
        }

        [Test] public void TerminalScriptEscapesForAppleScript()
        {
            string script = ShellScripts.BuildTerminalScript("echo \"hi\" \\ there");
            Assert.AreEqual("tell application \"Terminal\"\nactivate\ndo script \"echo \\\"hi\\\" \\\\ there\"\nend tell", script);
            Assert.AreEqual("-e 'tell application \"Terminal\"\nactivate\ndo script \"x\"\nend tell'",
                ShellScripts.BuildTerminalArguments(ShellScripts.BuildTerminalScript("x")));
        }

        [Test] public void RemoteUiAndTailCommands()
        {
            Assert.AreEqual("'/opt/homebrew/bin/nvim' --server '/tmp/nvim-X.sock' --remote-ui",
                ShellScripts.BuildRemoteUiCommand("/opt/homebrew/bin/nvim", "/tmp/nvim-X.sock"));
            Assert.AreEqual("tail -n +1 -f '/p/Library/Mortise/nvim.err'",
                ShellScripts.BuildTailCommand("/p/Library/Mortise/nvim.err"));
        }
    }
}
