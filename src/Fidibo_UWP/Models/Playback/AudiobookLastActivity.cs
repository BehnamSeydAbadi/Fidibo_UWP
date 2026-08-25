using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// Resume hint from playlist: last_activity.
    /// </summary>
    [DataContract]
    public sealed class AudiobookLastActivity
    {
        [DataMember(Name = "episode_uuid")]
        public string EpisodeUuid { get; set; }

        [DataMember(Name = "progress")]
        public double? Progress { get; set; }
    }
}
