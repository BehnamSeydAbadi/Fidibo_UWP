using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Auth
{
    /// <summary>
    /// Response for POST /identity/login/prepare.
    /// Fields are optional because the API may return a sparse object.
    /// </summary>
    [DataContract]
    public sealed class LoginPrepareResult
    {
        [DataMember(Name = "username")]
        public string Username { get; set; }

        [DataMember(Name = "exists")]
        public bool? Exists { get; set; }

        [DataMember(Name = "has_password")]
        public bool? HasPassword { get; set; }

        [DataMember(Name = "next_step")]
        public string NextStep { get; set; }
    }
}
