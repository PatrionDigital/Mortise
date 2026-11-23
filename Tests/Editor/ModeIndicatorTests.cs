using System.Collections;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.TestTools;

namespace PatrionDigital.Mortise.Tests
{
    public class ModeIndicatorTests
    {
        [Test] public void InsertIsTheScrollAndNormalIsTheCompass()
        {
            Assert.AreEqual("📜", ModeIndicator.Label("insert"));
            Assert.AreEqual("🧭", ModeIndicator.Label("normal"));
        }

        [Test] public void AClickSendsTheKeyAUserWouldPress()
        {
            Assert.AreEqual("<Esc>", ModeIndicator.ToggleKeys("insert"));
            Assert.AreEqual("i", ModeIndicator.ToggleKeys("normal"));
        }

        [TestCase("visual", "visual")]
        [TestCase("cmdline_normal", "cmdline normal")]
        [TestCase("operator", "operator")]
        [TestCase("replace", "replace")]
        [TestCase("", "?")]
        [TestCase(null, "?")]
        public void OtherModesShowTheirNameAndHaveNoToggle(string mode, string label)
        {
            Assert.AreEqual(label, ModeIndicator.Label(mode));
            Assert.IsNull(ModeIndicator.ToggleKeys(mode));
        }

        [Test] public void TheFailedFaceIsTheTableFlip() =>
            Assert.AreEqual("(╯°□°）╯︵ ┻━┻", MortiseWindow.FailedFace);

#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
        [UnityTest] public IEnumerator TheToggleKeysRoundTripARealServerBetweenTheTwoModes()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            string dir = TestFixtures.NewTempDir("mortise-mode");
            NvimPaths.SetRootOverride(dir);
            NvimServer.ExtraArgs = "--clean";
            NvimSession.ResetForTests();
            try
            {
                NvimSession.Ensure(60, 10);
                yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
                yield return Until(() => NvimSession.Grid.CurrentMode.Name == "normal", 5f, "starts in normal");

                NvimSession.Input(ModeIndicator.ToggleKeys("normal"));
                yield return Until(() => NvimSession.Grid.CurrentMode.Name == "insert", 5f, "normal -> insert");

                NvimSession.Input(ModeIndicator.ToggleKeys("insert"));
                yield return Until(() => NvimSession.Grid.CurrentMode.Name == "normal", 5f, "insert -> normal");
            }
            finally
            {
                NvimSession.KillForTests();
                NvimServer.ExtraArgs = null;
                NvimPaths.SetRootOverride(null);
                TestFixtures.DeleteTempDir(dir);
            }
        }

        private static IEnumerator Until(System.Func<bool> cond, float seconds, string what)
        {
            double end = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while (!cond() && UnityEditor.EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(cond(), what + " (mode " + NvimSession.Grid.CurrentMode.Name + ")");
        }
#endif
    }
}
