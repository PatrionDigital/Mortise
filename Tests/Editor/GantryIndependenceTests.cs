using NUnit.Framework;

namespace PatrionDigital.Mortise.Tests
{
    /// <summary>
    /// Mortise does not reference Gantry. It had one optional assembly that did, a "Mortise" tab
    /// inside Gantry's window, removed in 0.3.0: the two are separate panes of the Editor, docked
    /// side by side, and Gantry opens files in Mortise through Unity's External Script Editor
    /// like anything else does. This holds the package to that.
    /// </summary>
    public class GantryIndependenceTests
    {
        [Test] public void NothingInMortiseReferencesGantry()
        {
            foreach (var (file, source) in TestFixtures.EditorSources())
                StringAssert.DoesNotContain("PatrionDigital.Gantry", source, file);
        }

        [Test] public void NoAssemblyDefinitionNamesGantry()
        {
            foreach (string asmdef in System.IO.Directory.GetFiles(TestFixtures.PluginPath("Editor"), "*.asmdef", System.IO.SearchOption.AllDirectories))
                StringAssert.DoesNotContain("Gantry", System.IO.File.ReadAllText(asmdef), asmdef);
        }
    }
}
