using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>
    /// Prepares audiobook playback via Fidibo APIs and plays with native MediaPlayer.
    /// Does not own authentication; uses the shared API client session.
    /// </summary>
    public interface IFidiboPlayerService : IDisposable
    {
        bool IsPlaying { get; }

        bool IsPaused { get; }

        bool HasActiveItem { get; }

        string CurrentContentUuid { get; }

        string CurrentEpisodeUuid { get; }

        string CurrentTitle { get; }

        string CurrentEpisodeTitle { get; }

        string CurrentCoverUrl { get; }

        /// <summary>
        /// Current playback position within the active chapter stream.
        /// </summary>
        TimeSpan Position { get; }

        /// <summary>
        /// Natural duration of the active chapter stream. Zero when unknown.
        /// </summary>
        TimeSpan Duration { get; }

        /// <summary>
        /// Chapters from the playlist API for the currently prepared audiobook.
        /// </summary>
        IReadOnlyList<AudiobookPlaylistEpisode> Chapters { get; }

        event EventHandler PlaybackStateChanged;

        /// <summary>
        /// Prepares and starts a new audiobook.
        /// If the same audiobook is already loaded, resumes without reloading the media source.
        /// </summary>
        Task PlayAudiobookAsync(
            string contentUuid,
            string title = null,
            string coverUrl = null,
            CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Switches to another chapter of the current audiobook.
        /// Same chapter already loaded → resume from current position.
        /// Different chapter → fetch stream and play from the beginning.
        /// </summary>
        Task PlayChapterAsync(
            string episodeUuid,
            CancellationToken cancellationToken = default(CancellationToken));

        Task PlayBookChapterAsync(string contentUuid, string episodeUuid,
            CancellationToken cancellationToken = default(CancellationToken));

        void Pause();

        void Resume();

        void Stop();

        /// <summary>
        /// Seeks within the current chapter. Clamped to [0, Duration].
        /// </summary>
        void Seek(TimeSpan position);

        void SaveProgress();
    }
}
