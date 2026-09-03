using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Windows.Storage;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Api;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>
    /// Audiobook player: prepare stream via Fidibo APIs, play with MediaPlayer,
    /// persist listen position, and switch chapters via the stream API.
    /// </summary>
    public sealed class FidiboPlayerService : IFidiboPlayerService
    {
        private static readonly TimeSpan ProgressSaveInterval = TimeSpan.FromSeconds(10);
        private static readonly AudiobookPlaylistEpisode[] EmptyChapters = new AudiobookPlaylistEpisode[0];

        private readonly IFidiboApiClient _api;
        private readonly PlaybackProgressStore _progressStore;
        private readonly MediaPlayer _mediaPlayer;
        private readonly Action<PreparedPlayback> _onPlayed;
        private readonly object _sync = new object();
        private readonly Timer _progressTimer;

        private PreparedPlayback _current;
        private IReadOnlyList<AudiobookPlaylistEpisode> _chapters = EmptyChapters;
        private TimeSpan? _savedPosition;
        private bool _applyInitialProgressOnOpen;
        private bool _disposed;
        private int _requestVersion;

        public FidiboPlayerService()
            : this(FidiboApi.Client, new PlaybackProgressStore())
        {
        }

        public FidiboPlayerService(IFidiboApiClient api, PlaybackProgressStore progressStore, MediaPlayer mediaPlayer = null,
            Action<PreparedPlayback> onPlayed = null)
        {
            if (api == null)
            {
                throw new ArgumentNullException(nameof(api));
            }

            if (progressStore == null)
            {
                throw new ArgumentNullException(nameof(progressStore));
            }

            _api = api;
            _progressStore = progressStore;
            _mediaPlayer = mediaPlayer ?? new MediaPlayer();
            _onPlayed = onPlayed ?? (book => { var update = AudiobookTileService.Current.UpdateAsync(book); });
            _mediaPlayer.AutoPlay = false;
            _mediaPlayer.AudioCategory = MediaPlayerAudioCategory.Media;
            _mediaPlayer.CommandManager.IsEnabled = true;
            _mediaPlayer.MediaFailed += MediaPlayer_MediaFailed;
            _mediaPlayer.MediaOpened += MediaPlayer_MediaOpened;
            _mediaPlayer.CurrentStateChanged += MediaPlayer_CurrentStateChanged;

            _progressTimer = new Timer(
                ProgressTimer_Callback,
                null,
                Timeout.Infinite,
                Timeout.Infinite);
        }

        public bool IsPlaying
        {
            get
            {
                return _mediaPlayer.PlaybackSession != null
                    && _mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
            }
        }

        public bool IsPaused
        {
            get
            {
                if (!HasActiveItem || _mediaPlayer.PlaybackSession == null)
                {
                    return false;
                }

                var state = _mediaPlayer.PlaybackSession.PlaybackState;
                return state == MediaPlaybackState.Paused
                    || state == MediaPlaybackState.None;
            }
        }

        public bool HasActiveItem
        {
            get { return _current != null && (_current.LocalFile != null || !string.IsNullOrWhiteSpace(_current.StreamUrl)); }
        }

        public string CurrentContentUuid
        {
            get { return _current != null ? _current.ContentUuid : null; }
        }

        public string CurrentEpisodeUuid
        {
            get { return _current != null ? _current.EpisodeUuid : null; }
        }

        public string CurrentTitle
        {
            get { return _current != null ? _current.Title : null; }
        }

        public string CurrentEpisodeTitle
        {
            get { return _current != null ? _current.EpisodeTitle : null; }
        }

        public string CurrentCoverUrl
        {
            get { return _current != null ? _current.CoverUrl : null; }
        }

        public TimeSpan Position
        {
            get
            {
                if (_mediaPlayer.PlaybackSession == null)
                {
                    return _savedPosition ?? TimeSpan.Zero;
                }

                try
                {
                    return _mediaPlayer.PlaybackSession.Position;
                }
                catch
                {
                    return _savedPosition ?? TimeSpan.Zero;
                }
            }
        }

        public TimeSpan Duration
        {
            get
            {
                if (_mediaPlayer.PlaybackSession == null)
                {
                    return TimeSpan.Zero;
                }

                try
                {
                    var duration = _mediaPlayer.PlaybackSession.NaturalDuration;
                    return duration > TimeSpan.Zero ? duration : TimeSpan.Zero;
                }
                catch
                {
                    return TimeSpan.Zero;
                }
            }
        }

        public IReadOnlyList<AudiobookPlaylistEpisode> Chapters
        {
            get { return _chapters ?? EmptyChapters; }
        }

        public event EventHandler PlaybackStateChanged;

        public async Task PlayAudiobookAsync(
            string contentUuid,
            string title = null,
            string coverUrl = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            ThrowIfDisposed();
            EnsureNotEmpty(contentUuid, nameof(contentUuid));
            var version = ++_requestVersion;

            if (IsSameAudiobookAlreadyLoaded(contentUuid))
            {
                Log("Same audiobook already loaded. Resuming without recreating media source.");
                Resume();
                return;
            }

            Log("PlayAudiobook started for contentUuid=" + contentUuid);

            var prepared = await PreparePlaybackAsync(contentUuid, title, coverUrl, cancellationToken)
                .ConfigureAwait(true);

            cancellationToken.ThrowIfCancellationRequested();
            if (version != _requestVersion) return;
            StartNativePlayback(prepared);
        }

        public async Task PlayChapterAsync(
            string episodeUuid,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!HasActiveItem) throw new InvalidOperationException("ابتدا یک کتاب انتخاب کنید.");
            await PlayBookChapterAsync(CurrentContentUuid, episodeUuid, cancellationToken);
        }

        public async Task PlayBookChapterAsync(string contentUuid, string episodeUuid,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            ThrowIfDisposed();
            EnsureNotEmpty(contentUuid, nameof(contentUuid));
            EnsureNotEmpty(episodeUuid, nameof(episodeUuid));
            var version = ++_requestVersion;
            if (CurrentContentUuid == contentUuid && CurrentEpisodeUuid == episodeUuid && _mediaPlayer.Source != null)
            {
                Resume();
                return;
            }
            var offline = OfflineAudioService.Current;
            var book = await offline.GetBookAsync(contentUuid, cancellationToken: cancellationToken);
            var chapter = book.Chapters.FirstOrDefault(x => x.EpisodeUuid == episodeUuid);
            if (chapter == null) throw new InvalidOperationException("فصل پیدا نشد.");
            var local = await offline.GetLocalFileAsync(contentUuid, episodeUuid);
            string streamUrl = null;
            if (local == null)
            {
                if (!OfflineAudioService.IsOnline) throw new InvalidOperationException("این فصل دانلود نشده است. یک فصل دانلودشده را انتخاب کنید.");
                var receive = await _api.ReceiveContentAsync(contentUuid, false, cancellationToken);
                if (receive == null || !receive.AllowsPlayback) throw new InvalidOperationException("دسترسی به این کتاب تأیید نشد.");
                var stream = await _api.GetAudiobookStreamAsync(contentUuid, episodeUuid, cancellationToken);
                if (stream == null || string.IsNullOrWhiteSpace(stream.StreamLink)) throw new FidiboApiException("Stream response did not include stream_link.");
                streamUrl = stream.StreamLink;
            }
            var prepared = new PreparedPlayback
            {
                ContentUuid = contentUuid, EpisodeUuid = episodeUuid,
                Title = book.Title, EpisodeTitle = chapter.DisplayTitle,
                CoverUrl = book.CoverPath ?? (local == null ? book.CoverUrl : null),
                CoverFile = await TryGetCoverAsync(book.CoverPath),
                LocalFile = local, StreamUrl = streamUrl,
                Chapters = book.Chapters, InitialProgressSeconds = 0
            };
            cancellationToken.ThrowIfCancellationRequested();
            if (version != _requestVersion) return;
            StartNativePlayback(prepared);
        }

        private static async Task<StorageFile> TryGetCoverAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try { return await StorageFile.GetFileFromPathAsync(path); }
            catch { return null; }
        }

        public void Pause()
        {
            ThrowIfDisposed();

            if (!HasActiveItem)
            {
                Log("Pause ignored: no active item.");
                return;
            }

            CaptureCurrentPosition();
            PersistProgress();
            StopProgressTimer();
            Log("Pause at " + FormatPosition(_savedPosition));
            _mediaPlayer.Pause();
            RaisePlaybackStateChanged();
        }

        public void Resume()
        {
            ThrowIfDisposed();

            if (!HasActiveItem)
            {
                Log("Resume ignored: no active item.");
                return;
            }

            RestoreSavedPositionIfNeeded();
            Log("Resume from " + FormatPosition(_savedPosition));
            _mediaPlayer.Play();
            StartProgressTimer();
            RaisePlaybackStateChanged();
        }

        public void Stop()
        {
            ThrowIfDisposed();
            ++_requestVersion;
            Log("Stop (persisting position before clearing media source)");

            CaptureCurrentPosition();
            PersistProgress();
            StopProgressTimer();

            _mediaPlayer.Pause();
            _mediaPlayer.Source = null;

            lock (_sync)
            {
                _current = null;
                _chapters = EmptyChapters;
                _savedPosition = null;
                _applyInitialProgressOnOpen = false;
            }

            RaisePlaybackStateChanged();
        }

        public void Seek(TimeSpan position)
        {
            ThrowIfDisposed();

            if (!HasActiveItem || _mediaPlayer.PlaybackSession == null)
            {
                Log("Seek ignored: no active playback session.");
                return;
            }

            try
            {
                var duration = Duration;
                var clamped = position;
                if (clamped < TimeSpan.Zero)
                {
                    clamped = TimeSpan.Zero;
                }

                if (duration > TimeSpan.Zero && clamped > duration)
                {
                    clamped = duration;
                }

                _mediaPlayer.PlaybackSession.Position = clamped;
                _savedPosition = clamped;
                PersistProgress();
                Log("Seek to " + FormatPosition(clamped));
                RaisePlaybackStateChanged();
            }
            catch (Exception ex)
            {
                Log("Seek failed: " + ex.Message);
            }
        }

        public void SaveProgress()
        {
            if (_disposed)
            {
                return;
            }

            CaptureCurrentPosition();
            PersistProgress();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            SaveProgress();
            StopProgressTimer();

            ++_requestVersion;
            _disposed = true;
            _mediaPlayer.MediaFailed -= MediaPlayer_MediaFailed;
            _mediaPlayer.MediaOpened -= MediaPlayer_MediaOpened;
            _mediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;
            _mediaPlayer.Source = null;
            _mediaPlayer.Dispose();
            _progressTimer.Dispose();
        }

        private bool IsSameAudiobookAlreadyLoaded(string contentUuid)
        {
            return HasActiveItem
                && string.Equals(CurrentContentUuid, contentUuid, StringComparison.OrdinalIgnoreCase)
                && _mediaPlayer.Source != null;
        }

        private async Task<PreparedPlayback> PreparePlaybackAsync(
            string contentUuid,
            string title,
            string coverUrl,
            CancellationToken cancellationToken)
        {
            var localProgress = _progressStore.Load(contentUuid);
            var offline = OfflineAudioService.Current;
            var offlineReady = false;
            try { await offline.InitializeAsync(); offlineReady = true; }
            catch when (OfflineAudioService.IsOnline) { Log("Offline catalog unavailable; continuing online playback."); }
            var cachedBook = offlineReady ? offline.FindBook(contentUuid) : null;
            if (cachedBook != null && cachedBook.Chapters.Count > 0)
            {
                var cachedPlaylist = new AudiobookPlaylistResult { Episodes = cachedBook.Chapters };
                var cachedChapter = SelectEpisode(cachedPlaylist, localProgress);
                var local = await offline.GetLocalFileAsync(contentUuid, cachedChapter.EpisodeUuid);
                if (local != null)
                {
                    return new PreparedPlayback
                    {
                        ContentUuid = contentUuid, EpisodeUuid = cachedChapter.EpisodeUuid,
                        Title = cachedBook.Title, EpisodeTitle = cachedChapter.DisplayTitle,
                        CoverUrl = cachedBook.CoverPath, CoverFile = await TryGetCoverAsync(cachedBook.CoverPath),
                        LocalFile = local, Chapters = cachedBook.Chapters,
                        InitialProgressSeconds = ResolveInitialProgress(cachedPlaylist, cachedChapter, localProgress)
                    };
                }
            }
            if (!OfflineAudioService.IsOnline)
                throw new InvalidOperationException("فصل آخر دانلود نشده است. از فهرست فصل‌ها یک فصل دانلودشده را انتخاب کنید.");

            if (localProgress != null)
            {
                Log("Local progress found: episode=" + localProgress.EpisodeUuid
                    + ", positionSeconds=" + localProgress.PositionSeconds.ToString("0.###"));
            }
            else
            {
                Log("No local progress found for content " + contentUuid);
            }

            Log("Step 1/3: GET receive for content " + contentUuid);
            var receive = await _api
                .ReceiveContentAsync(contentUuid, false, cancellationToken)
                .ConfigureAwait(true);

            if (receive == null)
            {
                throw new FidiboApiException("Receive returned an empty result.");
            }

            Log("Receive state=" + (receive.State.HasValue ? receive.State.Value.ToString() : "null")
                + ", remaining_capacity="
                + (receive.RemainingCapacity.HasValue ? receive.RemainingCapacity.Value.ToString() : "null"));

            if (!receive.AllowsPlayback)
            {
                throw new FidiboApiException(
                    "This title cannot be played right now (receive state="
                    + (receive.State.HasValue ? receive.State.Value.ToString() : "null")
                    + ").");
            }

            Log("Step 2/3: GET playlist for content " + contentUuid);
            var playlist = await _api
                .GetAudiobookPlaylistAsync(contentUuid, cancellationToken)
                .ConfigureAwait(true);

            if (playlist == null || playlist.Episodes == null || playlist.Episodes.Count == 0)
            {
                throw new FidiboApiException("Playlist is empty for this audiobook.");
            }

            if (offlineReady)
            {
                try { await offline.RememberAsync(contentUuid, title, coverUrl, playlist.Episodes); }
                catch { Log("Could not cache playlist; continuing online playback."); }
            }
            Log("Playlist episodes=" + playlist.Episodes.Count);

            var selected = SelectEpisode(playlist, localProgress);
            if (selected == null || string.IsNullOrWhiteSpace(selected.EpisodeUuid))
            {
                throw new FidiboApiException("Could not select an episode from the playlist.");
            }

            var initialProgress = ResolveInitialProgress(playlist, selected, localProgress);
            Log("Selected episodeUuid=" + selected.EpisodeUuid
                + ", title=" + (selected.Title ?? "(none)")
                + ", initialProgressSeconds=" + initialProgress.ToString("0.###"));

            Log("Step 3/3: GET stream for content=" + contentUuid + ", episode=" + selected.EpisodeUuid);
            var stream = await _api
                .GetAudiobookStreamAsync(contentUuid, selected.EpisodeUuid, cancellationToken)
                .ConfigureAwait(true);

            if (stream == null || string.IsNullOrWhiteSpace(stream.StreamLink))
            {
                throw new FidiboApiException("Stream response did not include stream_link.");
            }

            Log("Stream link obtained (length=" + stream.StreamLink.Length + ").");

            return new PreparedPlayback
            {
                ContentUuid = contentUuid,
                EpisodeUuid = selected.EpisodeUuid,
                Title = string.IsNullOrWhiteSpace(title) ? selected.Title : title,
                EpisodeTitle = selected.Title,
                CoverUrl = coverUrl,
                StreamUrl = stream.StreamLink,
                Chapters = playlist.Episodes,
                InitialProgressSeconds = initialProgress
            };
        }

        private void StartNativePlayback(PreparedPlayback prepared)
        {
            if (prepared == null)
            {
                throw new ArgumentNullException(nameof(prepared));
            }

            CaptureCurrentPosition();
            PersistProgress();
            StopProgressTimer();
            Uri streamUri = null;
            try
            {
                if (prepared.LocalFile == null) streamUri = new Uri(prepared.StreamUrl);
            }
            catch (Exception ex)
            {
                throw new FidiboApiException("stream_link is not a valid URI.", ex);
            }

            Log("Loading MediaPlayer source for episode " + prepared.EpisodeUuid
                + " at " + prepared.InitialProgressSeconds.ToString("0.###") + "s");

            var session = Auth.AuthService.Current.CurrentSession;
            prepared.AccountKey = OfflineAudioStore.AccountKey(session == null ? null : session.UserUuid);

            lock (_sync)
            {
                _current = prepared;
                if (prepared.Chapters != null)
                {
                    _chapters = new List<AudiobookPlaylistEpisode>(prepared.Chapters);
                }

                _savedPosition = prepared.InitialProgressSeconds > 0.5
                    ? TimeSpan.FromSeconds(prepared.InitialProgressSeconds)
                    : TimeSpan.Zero;
                _applyInitialProgressOnOpen = prepared.InitialProgressSeconds > 0.5;

                var source = prepared.LocalFile != null
                    ? MediaSource.CreateFromStorageFile(prepared.LocalFile)
                    : MediaSource.CreateFromUri(streamUri);
                var playbackItem = new MediaPlaybackItem(source);
                ApplyDisplayProperties(playbackItem, prepared);
                _mediaPlayer.Source = playbackItem;
                _mediaPlayer.Play();
            }

            StartProgressTimer();
            RaisePlaybackStateChanged();
        }

        private static void ApplyDisplayProperties(MediaPlaybackItem playbackItem, PreparedPlayback prepared)
        {
            if (playbackItem == null || prepared == null)
            {
                return;
            }

            var props = playbackItem.GetDisplayProperties();
            props.Type = MediaPlaybackType.Music;
            props.MusicProperties.Title = string.IsNullOrWhiteSpace(prepared.Title)
                ? "کتاب صوتی"
                : prepared.Title;
            props.MusicProperties.Artist = string.IsNullOrWhiteSpace(prepared.EpisodeTitle)
                ? "فیدیبو"
                : prepared.EpisodeTitle;
            props.MusicProperties.AlbumTitle = "فیدیبو";

            if (prepared.CoverFile != null)
            {
                props.Thumbnail = RandomAccessStreamReference.CreateFromFile(prepared.CoverFile);
            }
            else if (prepared.LocalFile == null && !string.IsNullOrWhiteSpace(prepared.CoverUrl))
            {
                try
                {
                    props.Thumbnail = RandomAccessStreamReference.CreateFromUri(new Uri(prepared.CoverUrl));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[FidiboPlayer] SMTC thumbnail skipped: " + ex.Message);
                }
            }

            playbackItem.ApplyDisplayProperties(props);
        }

        private AudiobookPlaylistEpisode FindChapter(string episodeUuid)
        {
            var chapters = Chapters;
            for (var i = 0; i < chapters.Count; i++)
            {
                var chapter = chapters[i];
                if (chapter != null
                    && string.Equals(chapter.EpisodeUuid, episodeUuid, StringComparison.OrdinalIgnoreCase))
                {
                    return chapter;
                }
            }

            return null;
        }

        private void CaptureCurrentPosition()
        {
            if (_mediaPlayer.PlaybackSession == null)
            {
                return;
            }

            try
            {
                var position = _mediaPlayer.PlaybackSession.Position;
                if (position >= TimeSpan.Zero)
                {
                    _savedPosition = position;
                }
            }
            catch (Exception ex)
            {
                Log("Could not capture position: " + ex.Message);
            }
        }

        private void PersistProgress()
        {
            PreparedPlayback current;
            TimeSpan? position;

            lock (_sync)
            {
                current = _current;
                position = _savedPosition;
            }

            if (current == null || string.IsNullOrWhiteSpace(current.ContentUuid))
            {
                return;
            }

            if (!position.HasValue || position.Value < TimeSpan.Zero)
            {
                return;
            }

            _progressStore.Save(new PlaybackProgressRecord
            {
                ContentUuid = current.ContentUuid,
                AccountKey = current.AccountKey,
                EpisodeUuid = current.EpisodeUuid,
                Title = current.Title,
                PositionSeconds = position.Value.TotalSeconds,
                UpdatedUtcTicks = DateTime.UtcNow.Ticks
            });
        }

        private void RestoreSavedPositionIfNeeded()
        {
            if (!_savedPosition.HasValue || _mediaPlayer.PlaybackSession == null)
            {
                return;
            }

            try
            {
                var current = _mediaPlayer.PlaybackSession.Position;
                var saved = _savedPosition.Value;

                if (current + TimeSpan.FromSeconds(1) < saved)
                {
                    _mediaPlayer.PlaybackSession.Position = saved;
                    Log("Restored saved position " + FormatPosition(saved));
                }
            }
            catch (Exception ex)
            {
                Log("Could not restore position: " + ex.Message);
            }
        }

        private static AudiobookPlaylistEpisode SelectEpisode(
            AudiobookPlaylistResult playlist,
            PlaybackProgressRecord localProgress)
        {
            if (localProgress != null
                && !string.IsNullOrWhiteSpace(localProgress.EpisodeUuid))
            {
                var fromLocal = FindEpisode(playlist, localProgress.EpisodeUuid);
                if (fromLocal != null)
                {
                    return fromLocal;
                }
            }

            if (playlist.LastActivity != null
                && !string.IsNullOrWhiteSpace(playlist.LastActivity.EpisodeUuid))
            {
                var fromActivity = FindEpisode(playlist, playlist.LastActivity.EpisodeUuid);
                if (fromActivity != null)
                {
                    return fromActivity;
                }
            }

            return playlist.Episodes[0];
        }

        private static double ResolveInitialProgress(
            AudiobookPlaylistResult playlist,
            AudiobookPlaylistEpisode selected,
            PlaybackProgressRecord localProgress)
        {
            double apiProgress = 0;

            if (playlist.LastActivity != null
                && string.Equals(
                    playlist.LastActivity.EpisodeUuid,
                    selected.EpisodeUuid,
                    StringComparison.OrdinalIgnoreCase)
                && playlist.LastActivity.Progress.HasValue)
            {
                apiProgress = playlist.LastActivity.Progress.Value;
            }
            else if (selected.Progress.HasValue)
            {
                apiProgress = selected.Progress.Value;
            }

            if (localProgress != null
                && string.Equals(
                    localProgress.EpisodeUuid,
                    selected.EpisodeUuid,
                    StringComparison.OrdinalIgnoreCase)
                && localProgress.PositionSeconds >= 0)
            {
                Log("Using local progress " + localProgress.PositionSeconds.ToString("0.###")
                    + "s (API had " + apiProgress.ToString("0.###") + "s)");
                return localProgress.PositionSeconds;
            }

            return apiProgress;
        }

        private static AudiobookPlaylistEpisode FindEpisode(
            AudiobookPlaylistResult playlist,
            string episodeUuid)
        {
            if (playlist == null || playlist.Episodes == null)
            {
                return null;
            }

            for (var i = 0; i < playlist.Episodes.Count; i++)
            {
                var episode = playlist.Episodes[i];
                if (episode != null
                    && string.Equals(episode.EpisodeUuid, episodeUuid, StringComparison.OrdinalIgnoreCase))
                {
                    return episode;
                }
            }

            return null;
        }

        private void MediaPlayer_MediaOpened(MediaPlayer sender, object args)
        {
            if (!_applyInitialProgressOnOpen)
            {
                return;
            }

            PreparedPlayback current;
            lock (_sync)
            {
                current = _current;
                _applyInitialProgressOnOpen = false;
            }

            if (current == null || current.InitialProgressSeconds <= 0.5)
            {
                return;
            }

            try
            {
                if (_mediaPlayer.PlaybackSession != null)
                {
                    var position = TimeSpan.FromSeconds(current.InitialProgressSeconds);
                    _mediaPlayer.PlaybackSession.Position = position;
                    _savedPosition = position;
                    PersistProgress();
                    Log("Seeked to " + FormatPosition(position) + " after MediaOpened");
                }
            }
            catch (Exception ex)
            {
                Log("Seek failed: " + ex.Message);
            }
        }

        private void MediaPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            var error = args != null ? args.ErrorMessage : "unknown";
            Log("MediaPlayer failed: " + error);
            StopProgressTimer();
            RaisePlaybackStateChanged();
        }

        private void MediaPlayer_CurrentStateChanged(MediaPlayer sender, object args)
        {
            if (IsPlaying)
            {
                StartProgressTimer();
                lock (_sync)
                {
                    if (_current != null && IsPlaying) _onPlayed(_current);
                }
            }
            else
            {
                CaptureCurrentPosition();
                PersistProgress();
                StopProgressTimer();
            }

            RaisePlaybackStateChanged();
        }

        private void ProgressTimer_Callback(object state)
        {
            if (_disposed)
            {
                return;
            }

            CaptureCurrentPosition();
            PersistProgress();
        }

        private void StartProgressTimer()
        {
            try
            {
                _progressTimer.Change(ProgressSaveInterval, ProgressSaveInterval);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void StopProgressTimer()
        {
            try
            {
                _progressTimer.Change(Timeout.Infinite, Timeout.Infinite);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void RaisePlaybackStateChanged()
        {
            var handler = PlaybackStateChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(FidiboPlayerService));
            }
        }

        private static void EnsureNotEmpty(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Value cannot be empty.", paramName);
            }
        }

        private static string FormatPosition(TimeSpan? position)
        {
            return position.HasValue ? position.Value.ToString(@"hh\:mm\:ss") : "(none)";
        }

        private static void Log(string message)
        {
            Debug.WriteLine("[FidiboPlayer] " + message);
        }
    }
}
