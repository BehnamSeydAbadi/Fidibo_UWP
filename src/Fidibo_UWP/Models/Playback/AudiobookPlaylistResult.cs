using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// First item from GET .../contents/{uuid}/playlist (data.result[0]).
    /// </summary>
    [DataContract]
    public sealed class AudiobookPlaylistResult
    {
        [DataMember(Name = "episodes")]
        public List<AudiobookPlaylistEpisode> Episodes { get; set; }

        [DataMember(Name = "last_activity")]
        public AudiobookLastActivity LastActivity { get; set; }
    }
}
