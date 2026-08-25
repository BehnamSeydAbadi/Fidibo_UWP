namespace Fidibo_UWP.Services.Api
{
    /// <summary>
    /// Relative paths used by the Fidibo web client against https://api.fidibo.com.
    /// </summary>
    public static class FidiboEndpoints
    {
        public const string BaseUrl = "https://api.fidibo.com/";

        public const string AppInit = "flex/init";
        public const string Logout = "identity/logout";
        public const string LoginPrepare = "identity/login/prepare";
        public const string LoginPassword = "identity/api/v1/auth/login/password";
        public const string LoginOtp = "identity/api/v1/auth/login/otp";
        public const string LoginGoogle = "identity/api/v1/auth/login/google";
        public const string Signup = "identity/api/v1/users/signup";
        public const string RegisterDevice = "identity/device";
        public const string RefreshToken = "identity/auth/refresh-token";
        public const string ResetPassword = "identity/api/v1/auth/password/reset";
        public const string VerifyCode = "identity/api/v1/auth/verify/code";
        public const string UpdatePassword = "identity/api/v1/auth/password/reset/update";
        public const string UserLibrary = "flex/user/library";

        /// <summary>
        /// GET userprofile/api/client/v1/users/contents/{contentUuid}/receive
        /// Optional query: ?is_sample=1
        /// </summary>
        public static string ContentReceive(string contentUuid, bool isSample)
        {
            var path = "userprofile/api/client/v1/users/contents/" + contentUuid + "/receive";
            return isSample ? path + "?is_sample=1" : path;
        }

        /// <summary>
        /// GET userprofile/api/client/v1/users/contents/{contentUuid}/playlist
        /// </summary>
        public static string ContentPlaylist(string contentUuid)
        {
            return "userprofile/api/client/v1/users/contents/" + contentUuid + "/playlist";
        }

        /// <summary>
        /// GET userprofile/api/client/v1/users/contents/{contentUuid}/episode/{episodeUuid}/stream
        /// </summary>
        public static string ContentEpisodeStream(string contentUuid, string episodeUuid)
        {
            return "userprofile/api/client/v1/users/contents/"
                + contentUuid
                + "/episode/"
                + episodeUuid
                + "/stream";
        }
    }
}
