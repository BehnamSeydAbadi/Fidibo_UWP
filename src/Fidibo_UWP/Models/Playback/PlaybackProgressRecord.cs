namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// Locally persisted listen position for an audiobook.
    /// </summary>
    public sealed class PlaybackProgressRecord
    {
        public string ContentUuid { get; set; }

        public string AccountKey { get; set; }

        public string EpisodeUuid { get; set; }

        public string Title { get; set; }

        public double PositionSeconds { get; set; }

        public long UpdatedUtcTicks { get; set; }
    }
}
