using System;
using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// One episode/chapter from GET .../contents/{uuid}/playlist.
    /// </summary>
    [DataContract]
    public sealed class AudiobookPlaylistEpisode
    {
        [DataMember(Name = "episode_uuid")]
        public string EpisodeUuid { get; set; }

        [DataMember(Name = "title")]
        public string Title { get; set; }

        [DataMember(Name = "progress")]
        public double? Progress { get; set; }

        [DataMember(Name = "duration_as_seconds")]
        public double? DurationAsSeconds { get; set; }

        [DataMember(Name = "duration")]
        public string Duration { get; set; }

        public string DisplayTitle
        {
            get
            {
                return string.IsNullOrWhiteSpace(Title) ? "فصل" : Title;
            }
        }

        public string DisplayDuration
        {
            get
            {
                if (DurationAsSeconds.HasValue && DurationAsSeconds.Value > 0)
                {
                    var totalSeconds = (int)Math.Round(DurationAsSeconds.Value);
                    var minutes = totalSeconds / 60;
                    var seconds = totalSeconds % 60;
                    return minutes.ToString() + ":" + seconds.ToString("00");
                }

                return string.IsNullOrWhiteSpace(Duration) ? string.Empty : Duration;
            }
        }
    }
}
