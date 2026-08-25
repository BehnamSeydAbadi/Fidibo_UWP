using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    [DataContract]
    public sealed class RefreshTokenRequest
    {
        [DataMember(Name = "refresh_token")]
        public string RefreshToken { get; set; }

        public RefreshTokenRequest()
        {
        }

        public RefreshTokenRequest(string refreshToken)
        {
            RefreshToken = refreshToken;
        }
    }
}
