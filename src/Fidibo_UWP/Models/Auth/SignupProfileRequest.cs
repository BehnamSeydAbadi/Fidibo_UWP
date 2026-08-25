using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    /// <summary>
    /// Completes profile for a newly registered user (PUT /identity/api/v1/users/signup).
    /// </summary>
    [DataContract]
    public sealed class SignupProfileRequest
    {
        [DataMember(Name = "first_name")]
        public string FirstName { get; set; }

        [DataMember(Name = "last_name")]
        public string LastName { get; set; }

        [DataMember(Name = "password")]
        public string Password { get; set; }
    }
}
