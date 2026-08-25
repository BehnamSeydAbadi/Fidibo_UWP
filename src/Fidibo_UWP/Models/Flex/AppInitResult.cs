using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Flex
{
    /// <summary>
    /// Subset of GET /flex/init used by the login flow.
    /// </summary>
    [DataContract]
    public sealed class AppInitResult
    {
        [DataMember(Name = "is_login")]
        public bool IsLoggedIn { get; set; }

        [DataMember(Name = "app")]
        public AppUpdateInfo App { get; set; }
    }

    [DataContract]
    public sealed class AppUpdateInfo
    {
        [DataMember(Name = "onboarding_feature_show")]
        public bool ShowOnboarding { get; set; }

        [DataMember(Name = "force_update_message")]
        public string ForceUpdateMessage { get; set; }

        [DataMember(Name = "update_message")]
        public string UpdateMessage { get; set; }
    }
}
