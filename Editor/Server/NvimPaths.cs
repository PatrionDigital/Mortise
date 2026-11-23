using System.IO;
using System.Text;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// Where everything lives. The socket name is the contract shared with the operator's
    /// shell (`unitydev` in the handoff brief): both sides derive it from the project folder
    /// name the same way, so a Neovim started in tmux and one started here are the same server.
    /// If this ever changes, the shell side must change with it.
    /// </summary>
    internal static class NvimPaths
    {
        private static string s_rootOverride;
        internal static void SetRootOverride(string root) => s_rootOverride = root;

        internal static string ProjectRoot =>
            s_rootOverride ?? Path.GetDirectoryName(Application.dataPath);

        internal static string SocketNameFor(string projectRoot)
        {
            string trimmed = projectRoot.TrimEnd('/', '\\');
            string basename = Path.GetFileName(trimmed);
            var sb = new StringBuilder(basename.Length);
            foreach (char c in basename)
            {
                bool keep = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                sb.Append(keep ? c : '-');
            }
            return sb.ToString();
        }

        internal static string SocketFor(string projectRoot) => "/tmp/nvim-" + SocketNameFor(projectRoot) + ".sock";
        internal static string Socket => SocketFor(ProjectRoot);

        internal static string LibraryDir => Path.Combine(ProjectRoot, "Library", "Mortise");
        internal static string StartScript => Path.Combine(LibraryDir, "start-nvim.sh");
        internal static string PidFile => Path.Combine(LibraryDir, "nvim.pid");
        internal static string StdoutLog => Path.Combine(LibraryDir, "nvim.out");
        internal static string StderrLog => Path.Combine(LibraryDir, "nvim.err");
    }
}
