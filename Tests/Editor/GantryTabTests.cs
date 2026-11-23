using System.IO;
using NUnit.Framework;

namespace PatrionDigital.Mortise.Tests
{
    public class GantryTabTests
    {
        [Test] public void TabAssemblyIsGatedOnGantryBeingPresent()
        {
            string asmdef = File.ReadAllText(TestFixtures.PluginPath("Editor/GantryTab/PatrionDigital.Mortise.GantryTab.asmdef"));
            StringAssert.Contains("\"MORTISE_HAS_GANTRY\"", asmdef);
            StringAssert.Contains("\"com.patriondigital.gantry\"", asmdef);
            StringAssert.Contains("PatrionDigital.Gantry.Editor", asmdef);
        }

        [Test] public void TheMainAssemblyNeverReferencesGantry()
        {
            foreach (var (file, source) in TestFixtures.EditorSources())
            {
                if (file.StartsWith("Editor/GantryTab/")) continue;
                StringAssert.DoesNotContain("PatrionDigital.Gantry", source, file);
            }
        }
    }
}
