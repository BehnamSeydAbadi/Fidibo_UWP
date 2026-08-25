using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    [DataContract]
    public sealed class LoginPrepareRequest
    {
        [DataMember(Name = "username")]
        public string Username { get; set; }

        public LoginPrepareRequest()
        {
        }

        public LoginPrepareRequest(string username)
        {
            Username = username;
        }
    }
}
