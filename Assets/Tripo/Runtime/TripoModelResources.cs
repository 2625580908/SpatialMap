using System.Collections.Generic;
using UnityEngine;

namespace TripoUnity
{
    public sealed class TripoModelResources : MonoBehaviour
    {
        public readonly List<Object> assets = new List<Object>();
        void OnDestroy()
        {
            foreach (var asset in assets)
                if (asset != null)
                {
                    if (Application.isPlaying) Destroy(asset);
                    else DestroyImmediate(asset);
                }
            assets.Clear();
        }
    }
}
