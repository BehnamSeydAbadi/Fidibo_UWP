using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    /// <summary>
    /// Token payload returned after password, OTP, Google, or refresh login.
    /// Maps to data.result[0] from identity endpoints.
    /// </summary>
    [DataContract]
    public sealed class AuthTokenResult
    {
        [DataMember(Name = "uuid")]
        public string UserUuid { get; set; }

        [DataMember(Name = "is_new_user")]
        public bool IsNewUser { get; set; }

        [DataMember(Name = "token_type")]
        public string TokenType { get; set; }

        [DataMember(Name = "access_token")]
        public string AccessToken { get; set; }

        [DataMember(Name = "refresh_token")]
        public string RefreshToken { get; set; }

        public string GetAuthorizationHeaderValue()
        {
            var type = string.IsNullOrWhiteSpace(TokenType) ? "Bearer" : TokenType.Trim();
            return type + " " + AccessToken;
        }
    }
}
