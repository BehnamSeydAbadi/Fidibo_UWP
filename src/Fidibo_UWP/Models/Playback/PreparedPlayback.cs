using System.Collections.Generic;

namespace Fidibo_UWP.Models.Playback
{
    /// <summary>
    /// Resolved playback session after receive → playlist → stream.
    /// </summary>
    public sealed class PreparedPlayback
    {
        public string ContentUuid { get; set; }

        public string AccountKey { get; set; }

        public string EpisodeUuid { get; set; }

        public string Title { get; set; }

        public string EpisodeTitle { get; set; }

        public string CoverUrl { get; set; }

        public string StreamUrl { get; set; }

        public Windows.Storage.StorageFile LocalFile { get; set; }

        public Windows.Storage.StorageFile CoverFile { get; set; }

        /// <summary>
        /// Chapters for the current audiobook (from playlist API).
        /// </summary>
        public IList<AudiobookPlaylistEpisode> Chapters { get; set; }

        /// <summary>
        /// Resume position in seconds.
        /// </summary>
        public double InitialProgressSeconds { get; set; }
    }
}
