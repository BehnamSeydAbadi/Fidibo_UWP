using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// First item from GET .../contents/{contentUuid}/episode/{episodeUuid}/stream.
    /// </summary>
    [DataContract]
    public sealed class AudiobookStreamResult
    {
        [DataMember(Name = "stream_link")]
        public string StreamLink { get; set; }
    }
}
