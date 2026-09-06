// Copied from Gantry v0.3.0 (Editor/Settings/ExecutablePathField.cs). Kept in sync by hand; see the
// Mortise design, "Package shape".
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// An override path for one external binary: text field, browse button, save, clear, and
    /// an inline <c>--version</c> probe that reverts the save when the file at the path
    /// turns out not to be the binary it claims.
    /// <para>
    /// Shared by the `gh` and `claude` fields. They differ only in which setting they read
    /// and which marker proves the binary is the right one, and the ~150 lines around that
    /// difference — the pre-flight checks, the fire-and-Repaint validation, and above all
    /// the revert — are exactly the part worth having once.
    /// </para>
    /// </summary>
    internal sealed class ExecutablePathField
    {
        private readonly string _label;
        private readonly string _hint;
        private readonly string _binaryName;
        private readonly string _versionMarker;
        private readonly string _versionArgs;
        private readonly Func<string> _load;
        private readonly Action<string> _store;

        private string _draftPath;
        private string _savedPath;
        private string _statusText;
        private MessageType _statusKind = MessageType.None;

        // What the status row actually draws, snapshotted on Layout. The status changes on
        // a button press and again when an async probe completes — both non-Layout — and it
        // decides whether a control is drawn at all, so reading it live would replay the
        // cached layout with a different control count.
        private string _shownText;
        private MessageType _shownKind = MessageType.None;
        private bool _validating;
        private CancellationTokenSource _cts;

        /// <param name="binaryName">Bare executable name, for messages ("gh", "claude").</param>
        /// <param name="versionMarker">
        /// Substring that must appear in the first line of the binary's own output for
        /// <paramref name="versionArgs"/>. Without it any executable that prints something
        /// on <c>--version</c> — python, say — would be accepted as the override and quietly
        /// break resolution everywhere.
        /// </param>
        /// <param name="versionArgs">
        /// What to run to identify the binary. Defaults to <c>--version</c>, which `gh` and
        /// `claude` print an identifiable first line for. `unity` does not: its
        /// <c>--version</c> is a bare semver, which any binary might print, so it is
        /// identified from <c>--help</c> instead, whose first line is
        /// <c>Usage: unity [options] [command]</c>. Matching a bare semver would defeat the
        /// guarantee the marker exists to provide.
        /// </param>
        internal ExecutablePathField(
            string label, string hint, string binaryName, string versionMarker,
            Func<string> load, Action<string> store, string versionArgs = "--version")
        {
            _label = label;
            _hint = hint;
            _binaryName = binaryName;
            _versionMarker = versionMarker;
            _versionArgs = versionArgs;
            _load = load;
            _store = store;
        }

        internal void OnAttach()
        {
            _cts = new CancellationTokenSource();
            _savedPath = _load() ?? string.Empty;
            _draftPath = _savedPath;
            _statusText = string.IsNullOrEmpty(_savedPath) ? AutoResolveNotice : null;
            _statusKind = string.IsNullOrEmpty(_savedPath) ? MessageType.Info : MessageType.None;
        }

        internal void OnDetach()
        {
            try { _cts?.Cancel(); _cts?.Dispose(); } catch { }
            _cts = null;
        }

        private string AutoResolveNotice =>
            $"Auto-resolving `{_binaryName}` from PATH and common install prefixes.";

        internal void Draw()
        {
            if (Event.current.type == EventType.Layout)
            {
                _shownText = _statusText;
                _shownKind = _statusKind;
            }

            GUILayout.Label(_label, EditorStyles.boldLabel);
            GUILayout.Label(_hint, EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                _draftPath = EditorGUILayout.TextField(_draftPath ?? string.Empty, EditorStyles.textField);
                if (GUILayout.Button("Browse…", GUILayout.Width(80)))
                {
                    string start = string.IsNullOrEmpty(_draftPath)
                        ? "/usr/local/bin"
                        : Path.GetDirectoryName(_draftPath);
                    string picked = EditorUtility.OpenFilePanel(
                        $"Select {_binaryName} executable", start ?? string.Empty, string.Empty);
                    if (!string.IsNullOrEmpty(picked)) _draftPath = picked;
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                bool dirty = !string.Equals(_draftPath ?? string.Empty, _savedPath ?? string.Empty);
                using (new EditorGUI.DisabledScope(_validating || !dirty))
                {
                    if (GUILayout.Button(_validating ? "Validating…" : "Save", GUILayout.Width(120)))
                        SaveAndValidate();
                }
                using (new EditorGUI.DisabledScope(_validating || string.IsNullOrEmpty(_draftPath)))
                {
                    if (GUILayout.Button("Clear (auto-resolve)", GUILayout.Width(180)))
                    {
                        _draftPath = string.Empty;
                        SaveAndValidate();
                    }
                }
            }

            if (!string.IsNullOrEmpty(_shownText))
            {
                EditorGUILayout.Space(4);
                // HelpBox is fine for info/warning/error icons; for the ✓ case we want the
                // toolbar-font label so the glyph renders on every editor skin.
                if (_shownKind == MessageType.None)
                    GUILayout.Label(_shownText, EditorStyles.wordWrappedLabel);
                else
                    EditorGUILayout.HelpBox(_shownText, _shownKind);
            }
        }

        private void SaveAndValidate()
        {
            string normalized = (_draftPath ?? string.Empty).Trim();
            _draftPath = normalized;

            if (string.IsNullOrEmpty(normalized))
            {
                // Clearing is always a valid save — persist immediately and stop.
                _store(string.Empty);
                _savedPath = string.Empty;
                _statusText = "Cleared. " + AutoResolveNotice;
                _statusKind = MessageType.Info;
                _validating = false;
                return;
            }

            // Cheap pre-flight checks before persisting OR launching a subprocess.
            // Persisting an invalid path here would silently corrupt resolution
            // (ResolveExecutable returns the override verbatim, so Process.Start would fail
            // and the status bar would show a broken binary even though we just surfaced an
            // inline error).
            if (!Path.IsPathRooted(normalized))
            {
                _statusText = $"✗ Path must be absolute (e.g. /opt/homebrew/bin/{_binaryName}).";
                _statusKind = MessageType.Error;
                return;
            }
            if (!File.Exists(normalized))
            {
                _statusText = "✗ File does not exist at that path.";
                _statusKind = MessageType.Error;
                return;
            }

            // Pre-flight passed — persist now, but remember the prior value so we can revert
            // if async validation surfaces a deeper problem (timeout, nonzero exit, or
            // "looks like an executable but isn't the right one"). Without the revert, a
            // file that exists at the path but isn't the binary would silently become the
            // active override.
            string priorSaved = _savedPath ?? string.Empty;
            _store(normalized);
            _savedPath = normalized;

            // Fire-and-Repaint: do NOT block the editor on a real subprocess. ProcessRunner
            // returns Task<ProcessResult>; await it on the editor's sync context and call
            // Repaint when it finishes so the inline status updates without a domain reload.
            _validating = true;
            _statusText = "Validating…";
            _statusKind = MessageType.None;

            // The field's own token, captured now: OnDetach nulls _cts, so the continuation
            // needs a handle on the token it actually started with to tell a teardown apart
            // from a timeout.
            _ = ValidateAsync(normalized, priorSaved, _cts?.Token ?? CancellationToken.None);
        }

        private async Task ValidateAsync(string absolutePath, string priorSaved, CancellationToken detach)
        {
            string result;
            MessageType kind;
            bool succeeded = false;
            try
            {
                // Short hard timeout — `--version` returns in ~50ms locally for both
                // binaries; a hung process means it is broken. 3s is generous.
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(detach);
                timeoutCts.CancelAfter(3000);

                var runner = new ProcessRunner();
                var probe = await runner.RunAsync(absolutePath, _versionArgs, string.Empty, timeoutCts.Token);

                if (!probe.Started)
                {
                    result = "✗ Could not start binary: " +
                             (string.IsNullOrEmpty(probe.LaunchError) ? "(no detail)" : probe.LaunchError.Trim());
                    kind = MessageType.Error;
                }
                else if (probe.ExitCode != 0)
                {
                    string err = string.IsNullOrEmpty(probe.StdErr) ? probe.StdOut : probe.StdErr;
                    result = $"✗ Exited {probe.ExitCode}. {Truncate(err)}";
                    kind = MessageType.Error;
                }
                else
                {
                    string version = ParseFirstLine(probe.StdOut);
                    if (string.IsNullOrEmpty(version)
                        || version.IndexOf(_versionMarker, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        result = $"✗ Not a recognizable `{_binaryName}` binary " +
                                 $"(no `{_versionMarker}` in its {_versionArgs} output).";
                        kind = MessageType.Error;
                    }
                    else
                    {
                        result = $"✓ {version}";
                        kind = MessageType.None;   // None → drawn as a label so ✓ renders
                        succeeded = true;
                    }
                }
            }
            catch (OperationCanceledException) when (detach.IsCancellationRequested)
            {
                // The window closed or the tab detached mid-probe. That says nothing about
                // the path, so leave the save alone — reverting it here silently undid a
                // perfectly good save whenever someone closed the window too quickly.
                _validating = false;
                return;
            }
            catch (OperationCanceledException)
            {
                result = "✗ Validation timed out after 3s.";
                kind = MessageType.Error;
            }
            catch (Exception ex)
            {
                result = "✗ " + ex.Message;
                kind = MessageType.Error;
            }
            finally
            {
                _validating = false;
            }

            if (!succeeded)
            {
                // Revert: the path passed File.Exists but isn't a working binary. Leaving it
                // active would silently break resolution everywhere else in the tool.
                _store(priorSaved ?? string.Empty);
                _savedPath = priorSaved ?? string.Empty;
            }

            _statusText = result;
            _statusKind = kind;

            // Show the inline result immediately rather than on the next mouse move.
            MortiseWindow.RepaintAll();
        }

        // Inlined from Gantry's GhJsonParser.ParseFirstLine: that type is JSON-parsing
        // machinery this package has no other use for, so only the one pure helper this
        // field actually calls is kept, not the class it lived in.
        private static string ParseFirstLine(string stdout)
        {
            if (string.IsNullOrEmpty(stdout)) return string.Empty;
            foreach (var line in stdout.Split('\n'))
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed)) return trimmed;
            }
            return string.Empty;
        }

        private static string Truncate(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string oneLine = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
            const int Max = 180;
            return oneLine.Length <= Max ? oneLine : oneLine.Substring(0, Max) + "…";
        }
    }
}
