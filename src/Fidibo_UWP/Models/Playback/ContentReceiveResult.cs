using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// First item from GET .../contents/{uuid}/receive (data.result[0]).
    /// Playback continues only when State is 0 or 1.
    /// </summary>
    [DataContract]
    public sealed class ContentReceiveResult
    {
        [DataMember(Name = "state")]
        public int? State { get; set; }

        [DataMember(Name = "remaining_capacity")]
        public int? RemainingCapacity { get; set; }

        public bool AllowsPlayback
        {
            get
            {
                return State.HasValue && (State.Value == 0 || State.Value == 1);
            }
        }
    }
}
