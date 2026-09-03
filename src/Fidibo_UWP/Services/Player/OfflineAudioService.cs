using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Auth;
using Windows.Networking.BackgroundTransfer;
using Windows.Networking.Connectivity;
using Windows.Storage;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>
    /// Application-owned catalog and transfer queue. Public methods are called on the UI thread;
    /// Progress captures that context. Closing a sheet never cancels a download.
    /// </summary>
    public sealed class OfflineAudioService
    {
        public static OfflineAudioService Current { get; } = new OfflineAudioService();
        private readonly SemaphoreSlim _slot = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _catalogLock = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, Job> _jobs = new Dictionary<string, Job>();
        private readonly BackgroundTransferGroup _group = BackgroundTransferGroup.CreateGroup("FidiboAudio");
        private OfflineCatalog _catalog;
        private OfflineAudioStore _store;
        private Task _initialization;
        private string _account;
        private bool _closing;
        public event EventHandler Changed;

        private sealed class Job
        {
            public CancellationTokenSource Cancellation = new CancellationTokenSource();
            public DownloadOperation Operation;
            public Task Task;
            public bool PauseRequested;
            public bool Finishing;
            public DateTime LastProgressUtc;
        }

        public static bool IsOnline
        {
            get
            {
                var profile = NetworkInformation.GetInternetConnectionProfile();
                // NCSI can report LocalAccess behind a VPN even when Fidibo is reachable.
                // Treat connectivity as a hint; actual HTTP failures still decide online access.
                return profile != null && profile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None;
            }
        }

        public IReadOnlyList<OfflineAudiobook> Books
        {
            get { return _catalog == null || _closing ? new OfflineAudiobook[0] : (IReadOnlyList<OfflineAudiobook>)_catalog.Books; }
        }

        public Task InitializeAsync()
        {
            var session = AuthService.Current.CurrentSession;
            var key = OfflineAudioStore.AccountKey(session == null ? null : session.UserUuid);
            if (_closing) throw new InvalidOperationException("خروج از حساب در حال انجام است.");
            if (_initialization != null && key == _account) return _initialization;
            if (_account != null && key != _account) throw new InvalidOperationException("حساب تغییر کرده است. دوباره وارد شوید.");
            _account = key;
            _initialization = InitializeCoreAsync();
            return _initialization;
        }

        private async Task InitializeCoreAsync()
        {
            try
            {
                var pending = ApplicationData.Current.LocalSettings.Values["OfflineAudioPendingCleanup"] as string;
                if (!string.IsNullOrEmpty(pending))
                {
                    var root = await ApplicationData.Current.LocalCacheFolder.TryGetItemAsync("OfflineAudio") as StorageFolder;
                    var old = root == null ? null : await root.TryGetItemAsync(pending) as StorageFolder;
                    if (old != null) await old.DeleteAsync();
                    ApplicationData.Current.LocalSettings.Values.Remove("OfflineAudioPendingCleanup");
                }
                _store = new OfflineAudioStore();
                _catalog = await _store.OpenAsync(_account);
                var operations = await BackgroundDownloader.GetCurrentDownloadsForTransferGroupAsync(_group);
                var retained = new HashSet<Guid>();
                var restart = new List<Tuple<OfflineAudiobook, ChapterDownload, DownloadOperation>>();
                foreach (var book in _catalog.Books)
                {
                    OfflineAudioStore.Id(book.ContentUuid);
                    if (book.Chapters == null) book.Chapters = new List<AudiobookPlaylistEpisode>();
                    if (book.Downloads == null) book.Downloads = new List<ChapterDownload>();
                    var folder = await _store.BookFolderAsync(book.ContentUuid);
                    var cover = await folder.TryGetItemAsync("cover.jpg") as StorageFile;
                    book.CoverPath = cover == null ? null : cover.Path;
                    foreach (var download in book.Downloads)
                    {
                        OfflineAudioStore.Id(download.EpisodeUuid);
                        if (download.State == ChapterDownloadState.Downloaded || download.State == ChapterDownloadState.Validating ||
                            download.TransferCompleted ||
                            (download.State == ChapterDownloadState.Failed && await _store.CanFinalizeAsync(book.ContentUuid, download)))
                        {
                            var stage = "validate-file";
                            try
                            {
                                download.TransferCompleted = true;
                                await _store.ValidateAsync(book.ContentUuid, download, value => stage = value);
                                MarkDownloaded(download);
                            }
                            catch (Exception ex)
                            {
                                if (ex is InvalidDataException) download.TransferCompleted = false;
                                Fail(download, stage, ex);
                            }
                            download.OperationId = null;
                            continue;
                        }
                        var op = operations.FirstOrDefault(x => x.Guid.ToString() == download.OperationId &&
                            string.Equals(x.ResultFile.Path, _store.PartialPath(book.ContentUuid, download), StringComparison.OrdinalIgnoreCase));
                        if (op != null)
                        {
                            retained.Add(op.Guid);
                            restart.Add(Tuple.Create(book, download, op));
                        }
                        else if (download.State == ChapterDownloadState.Queued)
                            restart.Add(Tuple.Create(book, download, (DownloadOperation)null));
                        else if (download.State == ChapterDownloadState.Downloading || download.State == ChapterDownloadState.WaitingForNetwork)
                            Fail(download, "دانلود قطع شده است. برای تلاش دوباره ضربه بزنید.");
                    }
                }
                foreach (var orphan in operations.Where(x => !retained.Contains(x.Guid))) CancelOperation(orphan);
                await _store.SaveAsync(_catalog);
                foreach (var item in restart) StartJob(item.Item1, item.Item2, item.Item3);
                RaiseChanged();
            }
            catch
            {
                _initialization = null;
                _account = null;
                _catalog = null;
                _store = null;
                throw;
            }
        }

        private void CheckAccount()
        {
            var session = AuthService.Current.CurrentSession;
            if (_closing || session == null || OfflineAudioStore.AccountKey(session.UserUuid) != _account)
                throw new OperationCanceledException("حساب تغییر کرده است.");
        }

        public OfflineAudiobook FindBook(string contentUuid)
        {
            return Books.FirstOrDefault(x => string.Equals(x.ContentUuid, contentUuid, StringComparison.OrdinalIgnoreCase));
        }

        public ChapterDownload GetDownload(string contentUuid, string episodeUuid)
        {
            var book = FindBook(contentUuid);
            return book == null ? null : book.Downloads.FirstOrDefault(x => string.Equals(x.EpisodeUuid, episodeUuid, StringComparison.OrdinalIgnoreCase));
        }

        public async Task<OfflineAudiobook> GetBookAsync(string contentUuid, string title = null, string coverUrl = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            await InitializeAsync();
            OfflineAudioStore.Id(contentUuid);
            await _catalogLock.WaitAsync(cancellationToken);
            try
            {
                CheckAccount();
                var existing = FindBook(contentUuid);
                if (existing != null && existing.Chapters.Count > 0) return existing;
                if (!IsOnline) throw new InvalidOperationException("فهرست این کتاب ذخیره نشده است. ابتدا به اینترنت متصل شوید.");
                var receive = await FidiboApi.Client.ReceiveContentAsync(contentUuid, false, cancellationToken);
                CheckAccount();
                if (receive == null || !receive.AllowsPlayback) throw new InvalidOperationException("دسترسی به این کتاب امکان‌پذیر نیست.");
                var playlist = await FidiboApi.Client.GetAudiobookPlaylistAsync(contentUuid, cancellationToken);
                CheckAccount();
                if (playlist == null || playlist.Episodes == null || playlist.Episodes.Count == 0)
                    throw new InvalidOperationException("فهرست فصل‌ها در دسترس نیست.");
                var book = existing ?? new OfflineAudiobook { ContentUuid = contentUuid };
                book.Title = title ?? book.Title ?? "کتاب صوتی";
                if (IsRemoteCover(coverUrl)) book.CoverUrl = coverUrl;
                book.Chapters = playlist.Episodes.Where(x => x != null && !string.IsNullOrWhiteSpace(x.EpisodeUuid)).ToList();
                foreach (var chapter in book.Chapters) OfflineAudioStore.Id(chapter.EpisodeUuid);
                if (existing == null) _catalog.Books.Add(book);
                await _store.SaveAsync(_catalog);
                RaiseChanged();
                return book;
            }
            finally { _catalogLock.Release(); }
        }

        public async Task RememberAsync(string contentUuid, string title, string coverUrl, IList<AudiobookPlaylistEpisode> chapters)
        {
            await InitializeAsync();
            await _catalogLock.WaitAsync();
            try
            {
                CheckAccount();
                var book = FindBook(contentUuid);
                if (book == null)
                {
                    book = new OfflineAudiobook { ContentUuid = contentUuid };
                    _catalog.Books.Add(book);
                }
                book.Title = title ?? book.Title ?? "کتاب صوتی";
                if (IsRemoteCover(coverUrl)) book.CoverUrl = coverUrl;
                book.Chapters = new List<AudiobookPlaylistEpisode>(chapters);
                await _store.SaveAsync(_catalog);
            }
            finally { _catalogLock.Release(); }
        }

        public async Task<StorageFile> GetLocalFileAsync(string contentUuid, string episodeUuid)
        {
            await InitializeAsync();
            CheckAccount();
            var record = GetDownload(contentUuid, episodeUuid);
            if (record == null || record.State != ChapterDownloadState.Downloaded) return null;
            var file = await _store.FindAsync(contentUuid, episodeUuid);
            CheckAccount();
            if (file != null && (await file.GetBasicPropertiesAsync()).Size == record.TotalBytes && record.TotalBytes > 0) return file;
            Fail(record, "فایل دانلود پیدا نشد یا ناقص است. دوباره دانلود کنید.");
            record.TransferCompleted = false;
            await _store.SaveAsync(_catalog);
            RaiseChanged();
            return null;
        }

        public async Task DownloadAsync(string contentUuid, string episodeUuid)
        {
            await InitializeAsync();
            CheckAccount();
            var book = FindBook(contentUuid);
            if (book == null || !book.Chapters.Any(x => x.EpisodeUuid == episodeUuid)) throw new InvalidOperationException("فصل پیدا نشد.");
            var key = Key(contentUuid, episodeUuid);
            if (_jobs.ContainsKey(key)) return;
            var record = GetDownload(contentUuid, episodeUuid);
            if (record != null && record.State == ChapterDownloadState.Downloaded) return;
            if (record == null) { record = new ChapterDownload { EpisodeUuid = episodeUuid }; book.Downloads.Add(record); }
            record.State = ChapterDownloadState.Queued;
            record.Error = null;
            record.OperationId = null;
            // Reserve identity before the first await so repeated taps cannot schedule twice.
            var job = new Job();
            _jobs.Add(key, job);
            job.Task = RunAsync(book, record, job);
            RaiseChanged();
        }

        private void StartJob(OfflineAudiobook book, ChapterDownload download, DownloadOperation operation)
        {
            if (_jobs.ContainsKey(Key(book.ContentUuid, download.EpisodeUuid))) return;
            var job = new Job { Operation = operation, PauseRequested = download.State == ChapterDownloadState.Paused };
            _jobs.Add(Key(book.ContentUuid, download.EpisodeUuid), job);
            job.Task = RunAsync(book, download, job);
        }

        private async Task RunAsync(OfflineAudiobook book, ChapterDownload record, Job job)
        {
            var acquired = false;
            var token = job.Cancellation.Token;
            var stage = "save-catalog";
            try
            {
                await _store.SaveAsync(_catalog);
                await _slot.WaitAsync(token);
                acquired = true;
                CheckAccount();
                stage = "validate-file";
                var finalizeExisting = job.Operation == null && await _store.CanFinalizeAsync(book.ContentUuid, record);
                if (job.Operation == null && !finalizeExisting)
                {
                    record.TransferCompleted = false;
                    stage = "request-download";
                    if (!IsOnline) throw new InvalidOperationException("برای شروع دانلود به اینترنت متصل شوید و دوباره تلاش کنید.");
                    var receive = await FidiboApi.Client.ReceiveContentAsync(book.ContentUuid, false, token);
                    CheckAccount();
                    if (receive == null || !receive.AllowsPlayback) throw new InvalidOperationException("دسترسی دانلود این کتاب تأیید نشد.");
                    var stream = await FidiboApi.Client.GetAudiobookStreamAsync(book.ContentUuid, record.EpisodeUuid, token);
                    CheckAccount();
                    token.ThrowIfCancellationRequested();
                    Uri uri;
                    if (stream == null || !Uri.TryCreate(stream.StreamLink, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
                        !uri.AbsolutePath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("فعلاً دانلود فایل MP3 پشتیبانی می‌شود. این فصل را آنلاین پخش کنید.");
                    stage = "create-file";
                    // A new transfer must never validate a stale final file from an earlier attempt.
                    await _store.DeleteChapterAsync(book.ContentUuid, record.EpisodeUuid, record);
                    var partial = await _store.CreatePartialAsync(record);
                    token.ThrowIfCancellationRequested();
                    var downloader = new BackgroundDownloader { TransferGroup = _group, CostPolicy = BackgroundTransferCostPolicy.UnrestrictedOnly };
                    job.Operation = downloader.CreateDownload(uri, partial);
                    record.OperationId = job.Operation.Guid.ToString();
                    record.BytesReceived = 0;
                    record.TotalBytes = 0;
                    record.State = ChapterDownloadState.Downloading;
                    stage = "save-catalog";
                    await _store.SaveAsync(_catalog);
                }
                if (!finalizeExisting)
                {
                    stage = "transfer";
                    var progress = new Progress<DownloadOperation>(op =>
                    {
                        if (_closing || token.IsCancellationRequested || job.Finishing) return;
                        record.BytesReceived = op.Progress.BytesReceived;
                        record.TotalBytes = op.Progress.TotalBytesToReceive;
                        record.State = StateFor(op.Progress.Status);
                        if ((DateTime.UtcNow - job.LastProgressUtc).TotalMilliseconds >= 250)
                        {
                            job.LastProgressUtc = DateTime.UtcNow;
                            RaiseChanged();
                        }
                    });
                    var operation = job.Operation.Progress.Status == BackgroundTransferStatus.Idle ? job.Operation.StartAsync() : job.Operation.AttachAsync();
                    if (job.PauseRequested && job.Operation.Progress.Status == BackgroundTransferStatus.Running) job.Operation.Pause();
                    await operation.AsTask(token, progress);
                    job.Finishing = true;
                    token.ThrowIfCancellationRequested();
                    CheckAccount();
                    stage = "read-response";
                    var response = job.Operation.GetResponseInformation();
                    stage = "check-response";
                    if (response == null || response.StatusCode < 200 || response.StatusCode >= 300)
                    {
                        if (response != null) stage = "http-" + response.StatusCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        throw new InvalidOperationException("لینک دانلود نامعتبر یا منقضی شده است. دوباره تلاش کنید.");
                    }
                    stage = "read-progress";
                    record.TotalBytes = job.Operation.Progress.TotalBytesToReceive;
                    record.BytesReceived = job.Operation.Progress.BytesReceived;
                }
                job.Finishing = true;
                record.TransferCompleted = true;
                record.State = ChapterDownloadState.Validating;
                RaiseChanged();
                stage = "save-catalog";
                await _store.SaveAsync(_catalog);
                await _store.ValidateAsync(book.ContentUuid, record, value => stage = value);
                token.ThrowIfCancellationRequested();
                CheckAccount();
                MarkDownloaded(record);
                stage = "save-catalog";
                await _store.SaveAsync(_catalog);
                await CacheCoverAsync(book, token);
            }
            catch (OperationCanceledException)
            {
                job.Finishing = true;
                CancelOperation(job.Operation);
                record.State = ChapterDownloadState.NotDownloaded;
                record.OperationId = null;
                record.BytesReceived = record.TotalBytes = 0;
                record.TransferCompleted = false;
                record.Error = record.FailureStage = record.ErrorCode = null;
                try { await _store.DeleteChapterAsync(book.ContentUuid, record.EpisodeUuid, record); } catch { }
                await SaveSafelyAsync();
            }
            catch (Exception ex)
            {
                job.Finishing = true;
                if (!record.TransferCompleted) CancelOperation(job.Operation);
                if (ex is InvalidDataException) record.TransferCompleted = false;
                Fail(record, stage, ex);
                await SaveSafelyAsync();
            }
            finally
            {
                _jobs.Remove(Key(book.ContentUuid, record.EpisodeUuid));
                job.Cancellation.Dispose();
                if (acquired) _slot.Release();
                RaiseChanged();
            }
        }

        public async Task PauseAsync(string contentUuid, string episodeUuid)
        {
            CheckAccount();
            Job job;
            if (!_jobs.TryGetValue(Key(contentUuid, episodeUuid), out job)) return;
            if (job.Finishing) return;
            job.PauseRequested = true;
            if (job.Operation != null && job.Operation.Progress.Status == BackgroundTransferStatus.Running) job.Operation.Pause();
            var record = GetDownload(contentUuid, episodeUuid);
            record.State = ChapterDownloadState.Paused;
            await _store.SaveAsync(_catalog);
            RaiseChanged();
        }

        public async Task ResumeAsync(string contentUuid, string episodeUuid)
        {
            CheckAccount();
            Job job;
            if (!_jobs.TryGetValue(Key(contentUuid, episodeUuid), out job)) { await DownloadAsync(contentUuid, episodeUuid); return; }
            if (job.Finishing) return;
            job.PauseRequested = false;
            if (job.Operation != null && job.Operation.Progress.Status == BackgroundTransferStatus.PausedByApplication) job.Operation.Resume();
            GetDownload(contentUuid, episodeUuid).State = job.Operation == null ? ChapterDownloadState.Queued : StateFor(job.Operation.Progress.Status);
            await _store.SaveAsync(_catalog);
            RaiseChanged();
        }

        public async Task RemoveAsync(string contentUuid, string episodeUuid)
        {
            CheckAccount();
            var player = FidiboPlayer.Current;
            var download = GetDownload(contentUuid, episodeUuid);
            if (download != null && download.State == ChapterDownloadState.Downloaded && player.HasActiveItem &&
                player.CurrentContentUuid == contentUuid && player.CurrentEpisodeUuid == episodeUuid)
                throw new InvalidOperationException("برای حذف دانلود فصل فعلی، ابتدا پخش را قطع کنید.");
            Job job;
            if (_jobs.TryGetValue(Key(contentUuid, episodeUuid), out job))
            {
                job.Cancellation.Cancel();
                if (job.Task != null) await job.Task;
            }
            await _store.DeleteChapterAsync(contentUuid, episodeUuid, download);
            var record = GetDownload(contentUuid, episodeUuid);
            if (record != null)
            {
                record.State = ChapterDownloadState.NotDownloaded;
                record.OperationId = null;
                record.Error = null;
                record.BytesReceived = record.TotalBytes = 0;
                record.TransferCompleted = false;
                record.FailureStage = record.ErrorCode = null;
            }
            await _store.SaveAsync(_catalog);
            RaiseChanged();
        }

        public async Task ClearAccountAsync()
        {
            _closing = true;
            try
            {
                if (_initialization != null) { try { await _initialization; } catch { } }
                if (_account != null) ApplicationData.Current.LocalSettings.Values["OfflineAudioPendingCleanup"] = _account;
                var jobs = _jobs.Values.ToArray();
                foreach (var job in jobs) job.Cancellation.Cancel();
                await Task.WhenAll(jobs.Where(x => x.Task != null).Select(x => x.Task));
                await _catalogLock.WaitAsync();
                try { if (_store != null && _store.Folder != null) await _store.Folder.DeleteAsync(); }
                finally { _catalogLock.Release(); }
                ApplicationData.Current.LocalSettings.Values.Remove("OfflineAudioPendingCleanup");
            }
            finally
            {
                _catalog = null;
                _store = null;
                _account = null;
                _initialization = null;
                _closing = false;
                RaiseChanged();
            }
        }

        private async Task CacheCoverAsync(OfflineAudiobook book, CancellationToken token)
        {
            if (!string.IsNullOrEmpty(book.CoverPath) || string.IsNullOrEmpty(book.CoverUrl)) return;
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                using (var response = await client.GetAsync(book.CoverUrl, HttpCompletionOption.ResponseHeadersRead, token))
                {
                    response.EnsureSuccessStatusCode();
                    var type = response.Content.Headers.ContentType;
                    if (type == null || !type.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return;
                    using (var input = await response.Content.ReadAsStreamAsync())
                    using (var bytes = new MemoryStream())
                    {
                        var buffer = new byte[8192];
                        int count;
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                        {
                            if (bytes.Length + count > 5 * 1024 * 1024) return;
                            bytes.Write(buffer, 0, count);
                        }
                        token.ThrowIfCancellationRequested();
                        CheckAccount();
                        var folder = await _store.BookFolderAsync(book.ContentUuid);
                        var cover = await folder.CreateFileAsync("cover.jpg", CreationCollisionOption.ReplaceExisting);
                        await FileIO.WriteBytesAsync(cover, bytes.ToArray());
                        book.CoverPath = cover.Path;
                    }
                }
            }
            catch { /* Artwork is optional; a cover failure must not invalidate audio. */ }
        }

        private static bool IsRemoteCover(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http");
        }

        private async Task SaveSafelyAsync()
        {
            try { if (_store != null && _catalog != null) await _store.SaveAsync(_catalog); }
            catch (Exception ex) { Debug.WriteLine("Offline catalog save failed: " + ex.GetType().Name); }
        }

        public Task FlushAsync()
        {
            return _store == null || _catalog == null || _closing ? Task.CompletedTask : _store.SaveAsync(_catalog);
        }

        private static void Fail(ChapterDownload record, string message)
        {
            record.State = ChapterDownloadState.Failed;
            record.OperationId = null;
            record.Error = message;
            record.FailureStage = record.ErrorCode = null;
        }

        private static void Fail(ChapterDownload record, string stage, Exception exception)
        {
            // Only a fixed stage and HRESULT leave this method; exceptions can contain signed URLs.
            var message = stage == "validate-file" || stage == "rename-file" || stage == "save-catalog"
                ? "ثبت فایل دانلود ناموفق بود. دوباره تلاش کنید."
                : "دانلود ناموفق بود. اتصال، دسترسی کتاب و فضای خالی را بررسی کنید و دوباره تلاش کنید.";
            if (exception.HResult == unchecked((int)0x800700CE))
                message = "مسیر فایل دانلود برای ویندوز طولانی است. برنامه را به‌روز کنید و دوباره تلاش کنید.";
            Fail(record, message);
            record.FailureStage = stage;
            record.ErrorCode = "0x" + exception.HResult.ToString("X8");
            record.Error += " (" + stage + ": " + record.ErrorCode + ")";
            Debug.WriteLine("Offline audio failed: " + stage + " " + record.ErrorCode);
        }

        private static void MarkDownloaded(ChapterDownload record)
        {
            record.State = ChapterDownloadState.Downloaded;
            record.TransferCompleted = true;
            record.OperationId = null;
            record.Error = record.FailureStage = record.ErrorCode = null;
        }

        private static void CancelOperation(DownloadOperation operation)
        {
            if (operation == null) return;
            try
            {
                if (operation.Progress.Status == BackgroundTransferStatus.Idle) operation.StartAsync().Cancel();
                else operation.AttachAsync().Cancel();
            }
            catch { /* Completed/error operations may already have been released by Windows. */ }
        }

        private static string Key(string book, string episode) { return OfflineAudioStore.Id(book) + OfflineAudioStore.Id(episode); }

        private static ChapterDownloadState StateFor(BackgroundTransferStatus status)
        {
            if (status == BackgroundTransferStatus.PausedByApplication) return ChapterDownloadState.Paused;
            if (status == BackgroundTransferStatus.PausedCostedNetwork || status == BackgroundTransferStatus.PausedNoNetwork ||
                status == BackgroundTransferStatus.PausedSystemPolicy) return ChapterDownloadState.WaitingForNetwork;
            return ChapterDownloadState.Downloading;
        }

        private void RaiseChanged() { var handler = Changed; if (handler != null) handler(this, EventArgs.Empty); }
    }
}
