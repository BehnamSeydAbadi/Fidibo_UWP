using System;

namespace Fidibo_UWP.Services.Api
{
    /// <summary>
    /// Shared access point for the Fidibo API client.
    /// </summary>
    public static class FidiboApi
    {
        private static readonly Lazy<FidiboApiClient> SharedClient =
            new Lazy<FidiboApiClient>(() => new FidiboApiClient());

        public static IFidiboApiClient Client
        {
            get { return SharedClient.Value; }
        }
    }
}
