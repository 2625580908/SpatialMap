using System.IO;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;

public sealed class GeoSandboxRelayManifest : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 1000;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != "com.picoxr.geosandbox.search")
            return;
        string main = Path.Combine(path, "src", "main");
        string xml = Path.Combine(main, "res", "xml");
        Directory.CreateDirectory(xml);
        File.WriteAllText(Path.Combine(xml, "geosandbox_network.xml"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<network-security-config><base-config cleartextTrafficPermitted=\"false\"/>" +
            "<domain-config cleartextTrafficPermitted=\"true\"><domain>127.0.0.1</domain>" +
            "<domain>localhost</domain></domain-config></network-security-config>");
        var document = new XmlDocument();
        string manifest = Path.Combine(main, "AndroidManifest.xml");
        document.Load(manifest);
        var application = (XmlElement)document.SelectSingleNode("/manifest/application");
        application.SetAttribute("networkSecurityConfig", "http://schemas.android.com/apk/res/android",
            "@xml/geosandbox_network");
        document.Save(manifest);
    }
}
