// Copied from Gantry v0.3.0 (Editor/Client/ProcessResult.cs). Kept in sync by hand; see the
// Mortise design, "Package shape".
namespace PatrionDigital.Mortise.Editor
{
    public readonly struct ProcessResult
    {
        public int ExitCode { get; }
        public string StdOut { get; }
        public string StdErr { get; }
        public bool Started { get; }              // false when the executable could not be launched
        public string LaunchError { get; }        // populated when Started==false

        public ProcessResult(int exitCode, string stdOut, string stdErr)
        {
            ExitCode = exitCode;
            StdOut = stdOut ?? string.Empty;
            StdErr = stdErr ?? string.Empty;
            Started = true;
            LaunchError = null;
        }

        public static ProcessResult NotStarted(string error)
            => new ProcessResult(false, error);

        private ProcessResult(bool _, string launchError)
        {
            ExitCode = -1;
            StdOut = string.Empty;
            StdErr = string.Empty;
            Started = false;
            LaunchError = launchError ?? string.Empty;
        }
    }
}
