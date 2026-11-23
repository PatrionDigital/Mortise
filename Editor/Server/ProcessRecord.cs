// Copied from Gantry v0.3.0 (Editor/Claude/ProcessRecord.cs). Kept in sync by hand; see the
// Mortise design, "Package shape".
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// A pid together with the start time <c>ps</c> reports for it — the pair that names ONE
    /// process rather than one number.
    /// <para>
    /// Issue Gantry #330 established this as the way to prove a recorded pid is still the process it
    /// was recorded for, and applied it to the session's owner. Issue Gantry #361 is the rest: the
    /// broker and the keeper were still proved by grepping their command lines for a marker,
    /// and a marker is a proxy. Making it work cost a keeper that had to fork so a second
    /// statement could carry the session id (Gantry #325 was that shape being got wrong, silently,
    /// for months), a reap that then had to kill the child as well, and a sweep check that had
    /// to be session-scoped so a recycled pid could not match a different session's keeper.
    /// A start time needs none of that: the process either was started at T or it was not.
    /// </para>
    /// <para>
    /// The one thing a start time cannot do is find a process whose pid was never recorded.
    /// That is why <c>ClaudeCommand.SenderMarker</c> (Gantry) survives — see the note there.
    /// </para>
    /// <para>
    /// There is exactly one place a bare pid is enough, and it is argued at
    /// <c>ClaudeSessionOwner.IsOwnedBy</c> (Gantry): a comparison against the caller's OWN pid,
    /// where the recycling this pairing exists to survive becomes the conclusion rather than
    /// the doubt.
    /// </para>
    /// </summary>
    internal sealed class ProcessRecord
    {
        /// <summary>Pid of the recorded process.</summary>
        internal string Pid { get; }

        /// <summary>
        /// That process's start time, exactly as <c>ps -o lstart=</c> printed it.
        /// <para>
        /// Stored verbatim rather than parsed into a <see cref="DateTime"/> so that verifying
        /// it is a comparison between two outputs of the same command rather than between two
        /// clocks and two format strings. Pids are recycled quickly on a busy machine, and the
        /// operation this gates is a kill — "some process wears that number" is not a strong
        /// enough claim to act on.
        /// </para>
        /// </summary>
        internal string Started { get; }

        internal ProcessRecord(string pid, string started)
        {
            Pid = pid;
            Started = started;
        }

        /// <summary>
        /// The record those two describe, or null when they cannot prove anything together.
        /// <para>
        /// Both, or neither is any use: the pid alone cannot survive recycling, and a start
        /// time alone names nothing to look for. Every way of obtaining a record goes through
        /// here, so that judgement has one definition rather than one per source.
        /// </para>
        /// </summary>
        internal static ProcessRecord Of(string pid, string started) =>
            string.IsNullOrEmpty(pid) || string.IsNullOrEmpty(started)
                ? null
                : new ProcessRecord(pid, started);

        /// <summary>
        /// Prints a pid's start time, or nothing at all if it is not running. Internal so a
        /// test builds its records from the same fragment the product writes them with,
        /// rather than from a hand-copied paraphrase that could drift out of agreement.
        /// </summary>
        internal static string StartTimeOf(string pid) => StartTimeOfWord(ShellScripts.Quote(pid));

        /// <summary>
        /// The same, for a pid the script holds in a variable rather than one C# knows. The
        /// only place <c>lstart</c> is named: the value this record is written from and the
        /// value it is later checked against have to be outputs of the same command, and one
        /// spelling is what makes that structural rather than a coincidence of two literals.
        /// </summary>
        internal static string StartTimeOfWord(string pidWord) =>
            ShellScripts.PsFieldOf(pidWord, "lstart");

        /// <summary>
        /// Shell that writes a record, for splicing into a launch script.
        /// <para>
        /// Written by the shell rather than from C# for two reasons. <see cref="Started"/> has
        /// to come from the same <c>ps</c> invocation that will later be used to check it —
        /// Mono's <c>Process.GetProcessById</c> is not an option on the other side of that
        /// comparison, since it reports a killed process as found indefinitely. And the pid
        /// itself is frequently a shell word (<c>"$k"</c>) that no C# caller has yet seen.
        /// </para>
        /// <para>
        /// <see cref="Started"/> is written last. A record cut short by a crash is missing it,
        /// and a record missing it is unreadable — which spares the process rather than
        /// signalling it, the direction an incomplete record should fail in.
        /// </para>
        /// </summary>
        /// <param name="pidWord">
        /// The pid as a shell word, already safe to interpolate: <c>ShellScripts.Quote(pid)</c>
        /// for a value C# knows, or <c>"$k"</c> for one only the script does.
        /// </param>
        /// <param name="extraKey">
        /// An additional field, written between the two. A C# literal, not user data — it is
        /// interpolated into the <c>printf</c> format rather than passed as an argument. Null
        /// to omit, in which case <paramref name="extraWord"/> is ignored.
        /// </param>
        /// <param name="extraWord">Its value, as a shell word.</param>
        internal static void AppendWrite(
            StringBuilder sb, string path, string pidWord,
            string extraKey = null, string extraWord = null)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(pidWord)) return;

            string quotedPath = ShellScripts.Quote(path);

            // printf rather than echo throughout, because the pid is sometimes a shell word and
            // a single form for both is one less shape to get wrong. The value is an argument,
            // never part of the format, so a `%` in a project path cannot be a directive.
            //
            // The first line truncates and the rest append, so a record rewritten over a longer
            // one cannot keep the previous launch's trailing bytes.
            sb.Append("printf 'pid=%s\\n' ").Append(pidWord)
              .Append(" > ").Append(quotedPath).Append('\n');

            if (!string.IsNullOrEmpty(extraKey) && !string.IsNullOrEmpty(extraWord))
                sb.Append("printf '").Append(extraKey).Append("=%s\\n' ").Append(extraWord)
                  .Append(" >> ").Append(quotedPath).Append('\n');

            sb.Append("printf 'started=%s\\n' \"$(").Append(StartTimeOfWord(pidWord))
              .Append(")\" >> ").Append(quotedPath).Append('\n');
        }

        /// <summary>
        /// The <c>key=value</c> lines of a record, or null when there is no readable file.
        /// Shared with <c>ClaudeSessionOwner</c> (Gantry), which reads one extra field out of the
        /// same shape.
        /// </summary>
        internal static Dictionary<string, string> ReadFields(string path)
        {
            string[] lines;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                lines = File.ReadAllLines(path);
            }
            catch (Exception) { return null; }

            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in lines)
            {
                int split = line.IndexOf('=');
                if (split <= 0) continue;

                fields[line.Substring(0, split)] = line.Substring(split + 1).Trim();
            }
            return fields;
        }

        /// <summary>The record those fields describe. See <see cref="Of"/>.</summary>
        internal static ProcessRecord From(IReadOnlyDictionary<string, string> fields)
        {
            if (fields == null) return null;

            fields.TryGetValue("pid", out string pid);
            fields.TryGetValue("started", out string started);
            return Of(pid, started);
        }

        /// <summary>
        /// The record at <paramref name="path"/>, or null when there is not enough of one to
        /// prove anything with.
        /// <para>
        /// Null covers every unusable case together — no file, an unreadable file, a record cut
        /// short, and a bare number written by a build that predates this — because they all
        /// mean the same thing to every caller: this pid can be neither confirmed to be ours
        /// nor confirmed to be somebody else's, so it is not something to signal.
        /// </para>
        /// </summary>
        internal static ProcessRecord Read(string path) => From(ReadFields(path));

        /// <summary>
        /// Is the process this names still the process wearing that pid? Exit 0 for yes.
        /// <para>
        /// It has to be a subprocess. <c>Process.GetProcessById</c> would be a thousand times
        /// cheaper and needs no shell, but on the Mono the editor runs it reports a killed
        /// process as found indefinitely: two seconds after the kill, with <c>kill -0</c>
        /// failing and <c>ps</c> printing nothing, the managed lookup still succeeds. A check
        /// that cannot observe death is worse than none, because it reads as one that can.
        /// </para>
        /// <para>
        /// <c>grep -qF</c>, not <c>grep -q</c>: a start time is data, not a pattern, and it
        /// is data full of characters a regex has opinions about.
        /// </para>
        /// </summary>
        internal string StillRunningCommand =>
            StillRunningAgainst(ShellScripts.Quote(Pid), ShellScripts.Quote(Started));

        /// <summary>
        /// The same check, for a pid and a start time the script holds in variables rather than
        /// ones C# knows.
        /// <para>
        /// Extracted for the keeper's lease (Gantry #390), which re-asks this question every thirty
        /// seconds inside a running shell and therefore cannot be handed a start time captured
        /// in C#. The extraction is the point rather than a side effect: the record written at
        /// launch and the check made against it later have to be outputs of the same command,
        /// and one expression is what makes that structural — the same argument
        /// <see cref="StartTimeOfWord"/> makes about <c>lstart</c> one level down.
        /// </para>
        /// </summary>
        /// <param name="pidWord">A shell word, already safe to interpolate.</param>
        /// <param name="startWord">Likewise — quoted, or a <c>"$var"</c> expansion.</param>
        internal static string StillRunningAgainst(string pidWord, string startWord) =>
            StartTimeOfWord(pidWord) + " | grep -qF " + startWord;
    }
}
