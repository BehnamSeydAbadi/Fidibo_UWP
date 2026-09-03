using System;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Auth;
using Fidibo_UWP.Models.Device;
using Fidibo_UWP.Models.Session;
using Fidibo_UWP.Services.Api;
using Windows.ApplicationModel;

namespace Fidibo_UWP.Services.Auth
{
    /// <summary>
    /// Coordinates device registration, login calls, and local session state.
    /// </summary>
    public sealed class AuthService
    {
        private static readonly Lazy<AuthService> Shared =
            new Lazy<AuthService>(() => new AuthService(FidiboApi.Client, new Session.SessionStore()));

        private readonly IFidiboApiClient _api;
        private readonly Session.SessionStore _store;
        private readonly SemaphoreSlim _deviceLock = new SemaphoreSlim(1, 1);

        private UserSession _session;
        private bool _deviceReady;

        public AuthService(IFidiboApiClient api, Session.SessionStore store)
        {
            if (api == null)
            {
                throw new ArgumentNullException(nameof(api));
            }

            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            _api = api;
            _store = store;
        }

        public static AuthService Current
        {
            get { return Shared.Value; }
        }

        public UserSession CurrentSession
        {
            get { return _session; }
        }

        public bool IsLoggedIn
        {
            get { return _session != null && _session.HasAccessToken; }
        }

        /// <summary>
        /// Restores a previously saved session into the API client.
        /// </summary>
        public bool TryRestoreSession()
        {
            var saved = _store.Load();
            if (saved == null || !saved.HasAccessToken)
            {
                return false;
            }

            ApplySession(saved, persist: false);
            return true;
        }

        public async Task EnsureDeviceRegisteredAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            if (_deviceReady && !string.IsNullOrWhiteSpace(_store.DeviceUuid))
            {
                _api.SetDeviceUuid(_store.DeviceUuid);
                return;
            }

            await _deviceLock.WaitAsync(cancellationToken).ConfigureAwait(true);
            try
            {
                if (_deviceReady && !string.IsNullOrWhiteSpace(_store.DeviceUuid))
                {
                    _api.SetDeviceUuid(_store.DeviceUuid);
                    return;
                }

                var existingUuid = _store.DeviceUuid;
                if (!string.IsNullOrWhiteSpace(existingUuid))
                {
                    _api.SetDeviceUuid(existingUuid);
                    _deviceReady = true;
                    return;
                }

                var serial = _store.GetOrCreateDeviceSerial();
                var appVersion = GetAppVersion();
                var request = RegisterDeviceRequest.CreateForUwp(serial, appVersion);
                var device = await _api.RegisterDeviceAsync(request, cancellationToken).ConfigureAwait(true);

                if (device == null || string.IsNullOrWhiteSpace(device.DeviceUuid))
                {
                    throw new FidiboApiException("ثبت دستگاه ناموفق بود.");
                }

                _store.DeviceUuid = device.DeviceUuid;
                _api.SetDeviceUuid(device.DeviceUuid);
                _deviceReady = true;
            }
            finally
            {
                _deviceLock.Release();
            }
        }

        public async Task<LoginPrepareResult> PrepareLoginAsync(
            string username,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            await EnsureDeviceRegisteredAsync(cancellationToken).ConfigureAwait(true);
            return await _api.PrepareLoginAsync(username, cancellationToken).ConfigureAwait(true);
        }

        public async Task<UserSession> LoginWithPasswordAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            await EnsureDeviceRegisteredAsync(cancellationToken).ConfigureAwait(true);

            var auth = await _api
                .LoginWithPasswordAsync(username, password, cancellationToken)
                .ConfigureAwait(true);

            if (auth == null || string.IsNullOrWhiteSpace(auth.AccessToken))
            {
                throw new FidiboApiException("ورود ناموفق بود. پاسخ سرور ناقص است.");
            }

            var session = UserSession.FromAuthResult(
                auth,
                _store.DeviceUuid,
                _store.GetOrCreateDeviceSerial());

            ApplySession(session, persist: true);
            return session;
        }

        public async Task LogoutAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            try
            {
                Player.FidiboPlayer.Current.Stop();
                await Player.AudiobookTileService.Current.ClearAsync();
                await Player.OfflineAudioService.Current.ClearAccountAsync();
                if (IsLoggedIn)
                {
                    await _api.LogoutAsync(cancellationToken).ConfigureAwait(true);
                }
            }
            catch (FidiboApiException)
            {
                // Always clear local session even if the server logout call fails.
            }
            finally
            {
                ClearLocalSession();
            }
        }

        public void ClearLocalSession()
        {
            _session = null;
            _api.ClearAccessToken();
            _store.ClearAuth();
        }

        private void ApplySession(UserSession session, bool persist)
        {
            _session = session;
            _api.SetAccessToken(session.TokenType, session.AccessToken);

            if (!string.IsNullOrWhiteSpace(session.DeviceUuid))
            {
                _api.SetDeviceUuid(session.DeviceUuid);
                _store.DeviceUuid = session.DeviceUuid;
                _deviceReady = true;
            }

            if (persist)
            {
                _store.Save(session);
            }
        }

        private static string GetAppVersion()
        {
            try
            {
                var version = Package.Current.Id.Version;
                return version.Major + "." + version.Minor + "." + version.Build + "." + version.Revision;
            }
            catch
            {
                return "1.0.0";
            }
        }
    }
}
