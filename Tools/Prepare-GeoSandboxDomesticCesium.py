"""Derive a local Cesium package with a domain-specific HTTP compatibility patch."""
import io
import pathlib
import tarfile

root = pathlib.Path(__file__).resolve().parents[1]
original = root / "Packages/com.cesium.unity-1.26.1.tgz"
output = root / "Packages/com.cesium.unity-domestic-1.26.1.tgz"
callback = "package/Source/generated/Reinterop.RoslynSourceGenerator/ReinteropInitializer.cs"
old = "var result = ((UnityEngine.Networking.UnityWebRequest)Reinterop.ObjectHandleUtility.GetObjectFromHandle(thiz)!).SendWebRequest();"
new = """// GeoSandbox: compatibility for the domestic sample host only.
                var domesticRequest = (UnityEngine.Networking.UnityWebRequest)Reinterop.ObjectHandleUtility.GetObjectFromHandle(thiz)!;
                if (System.Uri.TryCreate(domesticRequest.url, System.UriKind.Absolute, out var domesticUri) &&
                    domesticUri.Host.Equals("data.mars3d.cn", System.StringComparison.OrdinalIgnoreCase))
                    domesticRequest.SetRequestHeader("User-Agent", "Mozilla/5.0");
                CesiumForUnity.CesiumHttpRequestHook.BeforeSend?.Invoke(domesticRequest);
                var result = domesticRequest.SendWebRequest();"""
patched = False
with tarfile.open(original, "r:gz") as source, tarfile.open(output, "w:gz", compresslevel=3) as target:
    for member in source:
        stream = source.extractfile(member) if member.isfile() else None
        if member.name == callback:
            content = stream.read().decode("utf-8-sig")
            count = content.count(old)
            assert count >= 2, "Unexpected Cesium generated HTTP callback; inspect package before patching"
            data = content.replace(old, new).encode("utf-8")
            member.size = len(data)
            stream = io.BytesIO(data)
            patched = True
            print("Patched platform-specific dispatch callbacks:", count)
        target.addfile(member, stream)
    hook = b"""using System;
using UnityEngine.Networking;
namespace CesiumForUnity
{
    public static class CesiumHttpRequestHook
    {
        public static Action<UnityWebRequest> BeforeSend;
    }
}
"""
    member = tarfile.TarInfo("package/Source/Runtime/CesiumHttpRequestHook.cs")
    member.size = len(hook)
    target.addfile(member, io.BytesIO(hook))
    metadata = b"""fileFormatVersion: 2
guid: ecd9a526f7ea4ecfb564ee23afdd46d1
MonoImporter:
  externalObjects: {}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {instanceID: 0}
  userData:
  assetBundleName:
  assetBundleVariant:
"""
    member = tarfile.TarInfo("package/Source/Runtime/CesiumHttpRequestHook.cs.meta")
    member.size = len(metadata)
    target.addfile(member, io.BytesIO(metadata))
assert patched, "Generated request callback not found in original package"
print("Created local compatible Cesium package:", output.name)
