using System;
using Fidibo_UWP.Models.Session;
using Windows.Storage;

namespace Fidibo_UWP.Services.Session
{
    /// <summary>
    /// Persists device id and auth tokens in local app settings.
    /// </summary>
    public sealed class SessionStore
    {
        private const string ContainerName = "FidiboSession";

        private const string KeyDeviceSerial = "DeviceSerial";
        private const string KeyDeviceUuid = "DeviceUuid";
        private const string KeyUserUuid = "UserUuid";
        private const string KeyAccessToken = "AccessToken";
        private const string KeyRefreshToken = "RefreshToken";
        private const string KeyTokenType = "TokenType";
        private const string KeyIsNewUser = "IsNewUser";

        private readonly ApplicationDataContainer _settings;

        public SessionStore()
        {
            _settings = ApplicationData.Current.LocalSettings
                .CreateContainer(ContainerName, ApplicationDataCreateDisposition.Always);
        }

        public string GetOrCreateDeviceSerial()
        {
            var existing = ReadString(KeyDeviceSerial);
            if (!string.IsNullOrWhiteSpace(existing))
            {
                return existing;
            }

            var serial = Guid.NewGuid().ToString("N");
            WriteString(KeyDeviceSerial, serial);
            return serial;
        }

        public string DeviceUuid
        {
            get { return ReadString(KeyDeviceUuid); }
            set { WriteString(KeyDeviceUuid, value); }
        }

        public void Save(UserSession session)
        {
            if (session == null)
            {
                ClearAuth();
                return;
            }

            WriteString(KeyUserUuid, session.UserUuid);
            WriteString(KeyAccessToken, session.AccessToken);
            WriteString(KeyRefreshToken, session.RefreshToken);
            WriteString(KeyTokenType, session.TokenType);
            WriteString(KeyDeviceUuid, session.DeviceUuid);
            WriteString(KeyDeviceSerial, session.DeviceSerial);
            _settings.Values[KeyIsNewUser] = session.IsNewUser;
        }

        public UserSession Load()
        {
            var accessToken = ReadString(KeyAccessToken);
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                return null;
            }

            return new UserSession
            {
                UserUuid = ReadString(KeyUserUuid),
                AccessToken = accessToken,
                RefreshToken = ReadString(KeyRefreshToken),
                TokenType = ReadString(KeyTokenType) ?? "Bearer",
                DeviceUuid = ReadString(KeyDeviceUuid),
                DeviceSerial = ReadString(KeyDeviceSerial),
                IsNewUser = ReadBool(KeyIsNewUser)
            };
        }

        public void ClearAuth()
        {
            _settings.Values.Remove(KeyUserUuid);
            _settings.Values.Remove(KeyAccessToken);
            _settings.Values.Remove(KeyRefreshToken);
            _settings.Values.Remove(KeyTokenType);
            _settings.Values.Remove(KeyIsNewUser);
        }

        private string ReadString(string key)
        {
            object value;
            if (!_settings.Values.TryGetValue(key, out value) || value == null)
            {
                return null;
            }

            return value as string;
        }

        private void WriteString(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                _settings.Values.Remove(key);
                return;
            }

            _settings.Values[key] = value;
        }

        private bool ReadBool(string key)
        {
            object value;
            if (!_settings.Values.TryGetValue(key, out value) || value == null)
            {
                return false;
            }

            return value is bool && (bool)value;
        }
    }
}
