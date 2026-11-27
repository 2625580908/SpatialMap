using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using CesiumForUnity;
using UnityEngine;
using UnityEngine.UI;

namespace GeoSandbox
{
    /// <summary>Displays Cesium's current textual credits on the exported native text panel.</summary>
    public sealed class GeoSandboxSpatialCredits : MonoBehaviour
    {
        public Text label;
        float nextUpdate;
        static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        void Update()
        {
            if (label == null || Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + 1;
            var system = CesiumCreditSystem.GetDefaultCreditSystem();
            if (system == null) return;
            var credits = system.GetType().GetProperty("onScreenCredits", Flags)?.GetValue(system) as IEnumerable;
            if (credits == null) return;
            var lines = new HashSet<string>();
            foreach (var credit in credits)
            {
                var components = credit.GetType().GetProperty("components", Flags)?.GetValue(credit) as IEnumerable;
                if (components == null) continue;
                foreach (var component in components)
                {
                    var text = component.GetType().GetProperty("text", Flags)?.GetValue(component) as string;
                    if (!string.IsNullOrWhiteSpace(text))
                        lines.Add(System.Net.WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", "")));
                }
            }
            label.text = string.Join(" · ", lines);
        }
    }
}
