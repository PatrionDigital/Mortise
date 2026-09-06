using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class MortiseSettingsTests
    {
        // Source-level lint (Gantry's pattern): every scope/name pair the code stores or reads
        // must be declared in Migratable, or a package rename silently resets it.
        [Test] public void EveryStoredKeyIsMigratable()
        {
            var declared = MortiseSettings.MigratedKeys().ToHashSet();
            var used = new System.Collections.Generic.HashSet<string>();
            var call = new Regex(@"(?:Stored|Set|GetBool|GetInt|Key)\(\s*""([a-z]+)""\s*,\s*""([A-Za-z]+)""");
            foreach (var (file, source) in TestFixtures.EditorSources())
            {
                if (!file.EndsWith("MortiseSettings.cs")) continue;
                foreach (Match m in call.Matches(source)) used.Add(m.Groups[1].Value + "." + m.Groups[2].Value);
            }
            Assert.IsNotEmpty(used, "the settings file stores at least one key");
            used.Remove("migration.fromLegacyRoots");
            CollectionAssert.IsSubsetOf(used, declared);
        }

        [Test] public void KeysAreNamespacedPerProject()
        {
            StringAssert.StartsWith("PatrionDigital.Mortise.", MortiseSettings.KeyForTests("ui", "debugMode"));
            StringAssert.EndsWith(".ui.debugMode", MortiseSettings.KeyForTests("ui", "debugMode"));
            Assert.AreEqual(12, MortiseSettings.ProjectHash.Length);
        }

        [Test] public void FontSizeIsClampedAndDefaultsToZero()
        {
            int before = MortiseSettings.FontSize;
            try
            {
                MortiseSettings.FontSize = 200;
                Assert.AreEqual(48, MortiseSettings.FontSize);
                MortiseSettings.FontSize = -3;
                Assert.AreEqual(0, MortiseSettings.FontSize);
            }
            finally { MortiseSettings.FontSize = before; }
        }
    }
}
