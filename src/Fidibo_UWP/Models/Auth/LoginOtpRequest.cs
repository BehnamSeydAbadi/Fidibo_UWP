using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    [DataContract]
    public sealed class LoginOtpRequest
    {
        [DataMember(Name = "username")]
        public string Username { get; set; }

        [DataMember(Name = "otp_code")]
        public string OtpCode { get; set; }

        public LoginOtpRequest()
        {
        }

        public LoginOtpRequest(string username, string otpCode)
        {
            Username = username;
            OtpCode = otpCode;
        }
    }
}
