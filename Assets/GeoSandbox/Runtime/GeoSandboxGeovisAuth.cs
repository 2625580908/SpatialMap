using System;
using System.Collections.Generic;
using CesiumForUnity;
using UnityEngine.Networking;

namespace GeoSandbox
{
    // Cesium's native loader resolves relative content URIs without the root query.
    // Apply the service token to each request, restricted to explicitly trusted hosts.
    public sealed class GeoSandboxGeovisAuth : IDisposable
    {
        readonly GeoSandboxDomesticConfig config;
        readonly Action<UnityWebRequest> handler;

        public GeoSandboxGeovisAuth(GeoSandboxDomesticConfig config)
        {
            this.config = config;
            handler = Apply;
            CesiumHttpRequestHook.BeforeSend = handler;
        }

        public string Authenticate(string url)
        {
            if (!config.IsAuthorizedUrl(url) || string.IsNullOrWhiteSpace(config.geovisToken)) return url;
            var builder = new UriBuilder(url);
            var query = new List<string>();
            foreach (string part in builder.Query.TrimStart('?').Split('&'))
            {
                if (part.Length == 0) continue;
                string name = part.Split('=')[0];
                if (!Uri.UnescapeDataString(name).Equals("token", StringComparison.OrdinalIgnoreCase))
                    query.Add(part);
            }
            query.Add("token=" + UnityWebRequest.EscapeURL(config.geovisToken.Trim()));
            builder.Query = string.Join("&", query);
            return builder.Uri.AbsoluteUri;
        }

        public void Apply(UnityWebRequest web)
        {
            if (!config.IsAuthorizedUrl(web.url) || string.IsNullOrWhiteSpace(config.geovisToken)) return;
            web.url = Authenticate(web.url);
            // Redirect destinations must be explicitly configured, never forward credentials blindly.
            web.redirectLimit = 0;
        }

        public void Dispose()
        {
            if (CesiumHttpRequestHook.BeforeSend == handler) CesiumHttpRequestHook.BeforeSend = null;
        }
    }
}
