// Copied from Gantry v0.3.0 (Editor/Window/MonospaceFont.cs). Kept in sync by hand; see the
// Mortise design, "Package shape".
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The one font this window acquires rather than borrows: a monospace face for fenced code
    /// blocks and preformatted tables (#357), where column alignment is the whole point.
    /// <para>
    /// Everything else in <see cref="GantryStyles"/> borrows the toolbar font, because #314
    /// was a font-rendering bug — the default editor font draws doubled in this install. So
    /// acquiring a font here is the exact class of change that caused it, and the two rules
    /// that came out of #314 are kept: the face must be a real installed one, and its size
    /// must match what the borrowed font was already drawing at rather than be forced.
    /// </para>
    /// <para>
    /// <b>The installed-name check is not a nicety.</b>
    /// <c>Font.CreateDynamicFontFromOSFont</c> returns a non-null <see cref="Font"/> for a name
    /// no machine has — it simply renders as Arial, which is the doubled face. There is no
    /// return value to test, so a missing candidate has to be ruled out beforehand against
    /// <c>Font.GetOSInstalledFontNames()</c>.
    /// </para>
    /// </summary>
    internal static class MonospaceFont
    {
        /// <summary>
        /// The size a face is created at when neither the style nor the borrowed font will say.
        /// Only reachable if <c>EditorStyles</c> is read outside a repaint, where it reports a
        /// null font; a face created at size 0 is unusable, so there has to be a number.
        /// </summary>
        internal const int DefaultPointSize = 12;

        // Ordered by preference, each list ending at Courier New — the one face that ships
        // with every desktop OS these three cover. A machine with none of them falls back to
        // the borrowed toolbar font, i.e. to today's behaviour, rather than to Arial.
        private static readonly string[] Mac = { "Menlo", "Monaco", "Andale Mono", "Courier New" };
        private static readonly string[] Windows = { "Consolas", "Lucida Console", "Courier New" };
        private static readonly string[] Linux =
            { "DejaVu Sans Mono", "Liberation Mono", "Ubuntu Mono", "Courier New" };

        /// <summary>
        /// The faces worth asking for on a platform, best first. Only the three editor
        /// platforms are named: this assembly is <c>includePlatforms: ["Editor"]</c>, so
        /// <c>Application.platform</c> here is always one of them.
        /// </summary>
        internal static IReadOnlyList<string> CandidatesFor(RuntimePlatform platform) => platform switch
        {
            RuntimePlatform.WindowsEditor => Windows,
            RuntimePlatform.LinuxEditor => Linux,
            _ => Mac,
        };

        /// <summary>
        /// The first candidate this machine actually has, or <c>null</c> if it has none.
        /// <para>
        /// The match is exact, case aside. A prefix match would take <c>Menlo Bold</c> for
        /// <c>Menlo</c> and draw the whole transcript's code bold, and would take
        /// <c>Courier New</c> for <c>Courier</c>; the plain family name is listed in its own
        /// right on every platform, so there is nothing to gain by being loose.
        /// </para>
        /// </summary>
        internal static string FirstInstalled(
            IReadOnlyList<string> candidates, IReadOnlyList<string> installed)
        {
            if (candidates == null || installed == null) return null;

            return candidates.FirstOrDefault(candidate =>
                !string.IsNullOrEmpty(candidate)
                && installed.Contains(candidate, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The point size to create the face at: the style's own <c>fontSize</c> if it sets
        /// one, otherwise the native size of the font it borrowed, otherwise
        /// <see cref="DefaultPointSize"/>.
        /// <para>
        /// This is how the size is matched WITHOUT setting <c>fontSize</c> on the style, which
        /// is what #314 forbids. A style at <c>fontSize = 0</c> draws at its font's native
        /// size, so creating the replacement at the borrowed font's size makes the code block
        /// and the prose around it the same size by construction.
        /// </para>
        /// </summary>
        internal static int PointSize(int styleFontSize, int borrowedFontSize)
        {
            if (styleFontSize > 0) return styleFontSize;
            if (borrowedFontSize > 0) return borrowedFontSize;
            return DefaultPointSize;
        }

        private static Font s_face;
        private static bool s_resolved;

        /// <summary>
        /// The monospace face at <paramref name="pointSize"/>, or <c>null</c> if this machine
        /// has none of the candidates — in which case the caller keeps the borrowed font.
        /// <para>
        /// Resolved once and cached — including the answer "this machine has none", which is
        /// why <c>s_resolved</c> is a flag rather than a null test on the face: without it a
        /// machine with no candidate would walk the whole OS font list on every call.
        /// </para>
        /// <para>
        /// The face is marked <c>HideAndDontSave</c> so a scene load does not destroy it under
        /// the <see cref="GUIStyle"/> holding it. That flag also means Unity will never reclaim
        /// it on its own, so <see cref="DestroyOnReload"/> has to, or every recompile with this
        /// window open orphans a font and its glyph atlas until the editor restarts.
        /// </para>
        /// <para>
        /// Call this from inside <c>OnGUI</c> only, like everything in
        /// <see cref="GantryStyles"/>: the size it is handed comes from <c>EditorStyles</c>,
        /// which reports a null font outside a repaint, and the size is baked in here for good.
        /// </para>
        /// </summary>
        internal static Font Face(int pointSize)
        {
            if (s_resolved) return s_face;

            s_resolved = true;

            string name = FirstInstalled(
                CandidatesFor(Application.platform), Font.GetOSInstalledFontNames());
            s_face = name == null ? null : Font.CreateDynamicFontFromOSFont(name, pointSize);

            if (s_face != null) s_face.hideFlags = HideFlags.HideAndDontSave;

            return s_face;
        }

        /// <summary>
        /// Destroys the face before the domain reload that is about to discard the only
        /// reference to it. <c>HideAndDontSave</c> implies <c>DontUnloadUnusedAsset</c>, so an
        /// orphaned dynamic font is never collected — the owner has to destroy it explicitly.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void DestroyOnReload() => AssemblyReloadEvents.beforeAssemblyReload += () =>
        {
            if (s_face != null) UnityEngine.Object.DestroyImmediate(s_face);
            s_face = null;
        };
    }
}
