using System;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>
    /// Shared access point for the native audiobook player.
    /// </summary>
    public static class FidiboPlayer
    {
        private static readonly Lazy<FidiboPlayerService> Shared =
            new Lazy<FidiboPlayerService>(() => new FidiboPlayerService());

        public static IFidiboPlayerService Current
        {
            get { return Shared.Value; }
        }
    }
}
