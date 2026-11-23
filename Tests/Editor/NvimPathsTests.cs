using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class NvimPathsTests
    {
        [TestCase("/Users/psd/Projects/HASHIMOTO", "HASHIMOTO")]
        [TestCase("/Users/psd/dev/My Game", "My-Game")]
        [TestCase("/x/proj.v2 (copy)", "proj-v2--copy-")]
        [TestCase("/x/under_score-dash", "under_score-dash")]
        [TestCase("/x/日本", "--")]
        public void SocketNameFollowsTheBriefsContract(string root, string expected) =>
            Assert.AreEqual(expected, NvimPaths.SocketNameFor(root));

        [Test] public void SocketLivesInTmp() =>
            Assert.AreEqual("/tmp/nvim-HASHIMOTO.sock", NvimPaths.SocketFor("/Users/psd/Projects/HASHIMOTO"));

        [Test] public void TrailingSlashIsIgnored() =>
            Assert.AreEqual("HASHIMOTO", NvimPaths.SocketNameFor("/Users/psd/Projects/HASHIMOTO/"));

        [Test] public void LibraryPathsHangOffTheOverriddenRoot()
        {
            NvimPaths.SetRootOverride("/tmp/fake-root");
            try
            {
                Assert.AreEqual("/tmp/fake-root/Library/Mortise", NvimPaths.LibraryDir);
                Assert.AreEqual("/tmp/fake-root/Library/Mortise/nvim.pid", NvimPaths.PidFile);
                Assert.AreEqual("/tmp/fake-root/Library/Mortise/nvim.err", NvimPaths.StderrLog);
                Assert.AreEqual("/tmp/nvim-fake-root.sock", NvimPaths.Socket);
            }
            finally { NvimPaths.SetRootOverride(null); }
        }
    }
}
