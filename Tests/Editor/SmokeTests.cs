using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class SmokeTests
    {
        [Test]
        public void PackageNameIsTheManifestName()
        {
            string manifest = System.IO.File.ReadAllText(TestFixtures.PluginPath("package.json"));
            StringAssert.Contains("\"name\": \"" + MortiseVersion.Package + "\"", manifest);
        }
    }
}
