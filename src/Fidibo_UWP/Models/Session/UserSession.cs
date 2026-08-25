namespace Fidibo_UWP.Models.Session
{
    /// <summary>
    /// Local session snapshot after a successful login or token refresh.
    /// </summary>
    public sealed class UserSession
    {
        public string UserUuid { get; set; }

        public string AccessToken { get; set; }

        public string RefreshToken { get; set; }

        public string TokenType { get; set; }

        public string DeviceUuid { get; set; }

        public string DeviceSerial { get; set; }

        public bool IsNewUser { get; set; }

        public bool HasAccessToken
        {
            get { return !string.IsNullOrWhiteSpace(AccessToken); }
        }

        public string GetAuthorizationHeaderValue()
        {
            var type = string.IsNullOrWhiteSpace(TokenType) ? "Bearer" : TokenType.Trim();
            return type + " " + AccessToken;
        }

        public static UserSession FromAuthResult(
            Models.Auth.AuthTokenResult auth,
            string deviceUuid,
            string deviceSerial)
        {
            if (auth == null)
            {
                return null;
            }

            return new UserSession
            {
                UserUuid = auth.UserUuid,
                AccessToken = auth.AccessToken,
                RefreshToken = auth.RefreshToken,
                TokenType = string.IsNullOrWhiteSpace(auth.TokenType) ? "Bearer" : auth.TokenType,
                DeviceUuid = deviceUuid,
                DeviceSerial = deviceSerial,
                IsNewUser = auth.IsNewUser
            };
        }
    }
}
