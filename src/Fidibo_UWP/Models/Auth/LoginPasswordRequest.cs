using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    [DataContract]
    public sealed class LoginPasswordRequest
    {
        [DataMember(Name = "username")]
        public string Username { get; set; }

        [DataMember(Name = "password")]
        public string Password { get; set; }

        public LoginPasswordRequest()
        {
        }

        public LoginPasswordRequest(string username, string password)
        {
            Username = username;
            Password = password;
        }
    }
}
