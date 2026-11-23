// Copied from Gantry v0.3.0 (Editor/Client/IProcessRunner.cs). Kept in sync by hand; see the
// Mortise design, "Package shape".
using System.Threading;
using System.Threading.Tasks;

namespace PatrionDigital.Mortise.Editor
{
    public interface IProcessRunner
    {
        Task<ProcessResult> RunAsync(string fileName, string arguments, string workingDirectory, CancellationToken ct);
    }
}
