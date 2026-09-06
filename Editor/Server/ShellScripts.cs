using System.Text;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// Every string that is handed to a shell is built here, and only here, because the
    /// quoting is the fiddly part and this is the file with tests. <see cref="Quote"/> is
    /// POSIX single-quoting (Gantry <c>ClaudeCommand.Quote</c>).
    /// </summary>
    internal static class ShellScripts
    {
        internal static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value)) return "''";
            return "'" + value.Replace("'", "'\\''") + "'";
        }

        /// <summary>POSIX double-quoting: only `\`, `"`, `$` and backtick are special inside.</summary>
        internal static string DoubleQuote(string value) =>
            "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "\\$").Replace("`", "\\`") + "\"";

        internal static string PsFieldOf(string pidWord, string field) =>
            "ps -p " + pidWord + " -o " + field + "= 2>/dev/null";

        /// <summary>
        /// Launches the headless server detached. The shell owns the redirections, so Unity
        /// holds no pipe on the child and a domain reload cannot take it down (Gantry README,
        /// "One long-lived process"). The socket file is removed first: a leftover from a
        /// crashed server would make `--listen` fail with EADDRINUSE. The caller has already
        /// established nothing is answering on it.
        /// </summary>
        internal static string BuildStartScript(
            string nvimPath, string socket, string libraryDir, string pidFile, string stdoutLog, string stderrLog)
        {
            var sb = new StringBuilder();
            sb.Append("mkdir -p ").Append(Quote(libraryDir)).Append('\n');
            sb.Append("rm -f ").Append(Quote(socket)).Append('\n');
            sb.Append(Quote(nvimPath)).Append(" --headless --listen ").Append(Quote(socket))
              .Append(" < /dev/null > ").Append(Quote(stdoutLog)).Append(" 2> ").Append(Quote(stderrLog)).Append(" &\n");
            sb.Append("n=$!\n");
            ProcessRecord.AppendWrite(sb, pidFile, "\"$n\"");
            sb.Append("exit 0\n");
            return sb.ToString();
        }

        internal static string BuildRemoteUiCommand(string nvimPath, string socket) =>
            Quote(nvimPath) + " --server " + Quote(socket) + " --remote-ui";

        internal static string BuildTailCommand(string logPath) => "tail -n +1 -f " + Quote(logPath);

        /// <summary>Wraps a shell command as an AppleScript that opens Terminal and runs it (Gantry).</summary>
        internal static string BuildTerminalScript(string shellCommand)
        {
            string literal = (shellCommand ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "tell application \"Terminal\"\nactivate\ndo script \"" + literal + "\"\nend tell";
        }

        internal static string BuildTerminalArguments(string appleScript) => "-e " + Quote(appleScript);
    }
}
