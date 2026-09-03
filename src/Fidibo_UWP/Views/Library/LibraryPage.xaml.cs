using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Library;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Auth;
using Fidibo_UWP.Services.Player;
using Fidibo_UWP.Views.Auth;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace Fidibo_UWP.Views.Library
{
    public sealed partial class LibraryPage : Page
    {
        private static readonly SolidColorBrush ChapterRowCurrentBrush =
            new SolidColorBrush(Color.FromArgb(0xFF, 0x25, 0x25, 0x25));

        private static readonly SolidColorBrush ChapterRowNormalBrush =
            new SolidColorBrush(Colors.Transparent);

        private readonly List<LibraryBookItemView> _allBooks = new List<LibraryBookItemView>();

        private readonly ObservableCollection<LibraryBookItemView> _books =
            new ObservableCollection<LibraryBookItemView>();

        private readonly ObservableCollection<ChapterItemView> _chapters =
            new ObservableCollection<ChapterItemView>();

        private readonly DispatcherTimer _progressTimer;

        private int _offset;
        private int _total;
        private bool _isLoading;
        private bool _hasMore = true;
        private bool _isStartingPlayback;
        private bool _isSwitchingChapter;
        private bool _isUserSeeking;
        private bool _suppressSliderChange;

        public LibraryPage()
        {
            this.InitializeComponent();
            BooksGridView.ItemsSource = _books;
            ChaptersListView.ItemsSource = _chapters;
            AttachProgressSliderHandlers();

            _progressTimer = new DispatcherTimer();
            _progressTimer.Interval = TimeSpan.FromMilliseconds(500);
            _progressTimer.Tick += ProgressTimer_Tick;

            Loaded += LibraryPage_Loaded;
            Unloaded += LibraryPage_Unloaded;
        }

        private void AttachProgressSliderHandlers()
        {
            ProgressSlider.AddHandler(
                UIElement.PointerPressedEvent,
                new PointerEventHandler(ProgressSlider_PointerPressed),
                true);
            ProgressSlider.AddHandler(
                UIElement.PointerReleasedEvent,
                new PointerEventHandler(ProgressSlider_PointerReleased),
                true);
            ProgressSlider.AddHandler(
                UIElement.PointerCaptureLostEvent,
                new PointerEventHandler(ProgressSlider_PointerCaptureLost),
                true);
        }

        private void LibraryPage_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateBooksGridLayout();
        }

        private void LibraryPage_Unloaded(object sender, RoutedEventArgs e)
        {
            StopProgressTimer();
        }

        private void BooksHostGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateBooksGridLayout();
        }

        /// <summary>
        /// Sizes 3 title cells to fill the mobile page width.
        /// </summary>
        private void UpdateBooksGridLayout()
        {
            var panel = BooksGridView.ItemsPanelRoot as ItemsWrapGrid;
            if (panel == null)
            {
                return;
            }

            var availableWidth = BooksHostGrid.ActualWidth
                - BooksHostGrid.Padding.Left
                - BooksHostGrid.Padding.Right;

            if (availableWidth < 120)
            {
                return;
            }

            const int columns = 3;
            var cellWidth = Math.Floor(availableWidth / columns);
            var cellHeight = Math.Floor(cellWidth * 1.95);

            panel.MaximumRowsOrColumns = columns;
            panel.ItemWidth = cellWidth;
            panel.ItemHeight = cellHeight;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            FidiboPlayer.Current.PlaybackStateChanged -= Player_PlaybackStateChanged;
            FidiboPlayer.Current.PlaybackStateChanged += Player_PlaybackStateChanged;
            UpdateNowPlayingBar();

            if (!AuthService.Current.IsLoggedIn)
            {
                Frame.Navigate(typeof(LoginStartPage));
                Frame.BackStack.Clear();
                return;
            }

            try
            {
                await OfflineAudioService.Current.InitializeAsync();
                OfflineAudioService.Current.Changed -= Offline_Changed;
                OfflineAudioService.Current.Changed += Offline_Changed;
                MergeOfflineBooks();
                ApplySearchFilter();
                if (!OfflineAudioService.IsOnline) StatusText.Text = "آفلاین — فصل‌های دانلودشده قابل پخش‌اند";
            }
            catch (Exception ex) { ShowMessage(ex.Message); }
            if (OfflineAudioService.IsOnline) await LoadFirstPageAsync();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            FidiboPlayer.Current.PlaybackStateChanged -= Player_PlaybackStateChanged;
            OfflineAudioService.Current.Changed -= Offline_Changed;
            StopProgressTimer();
            base.OnNavigatedFrom(e);
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadFirstPageAsync();
        }

        private async void LoadMoreButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadNextPageAsync();
        }

        private async void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                FidiboPlayer.Current.Stop();
                await AuthService.Current.LogoutAsync();
            }
            catch
            {
                AuthService.Current.ClearLocalSession();
            }

            Frame.Navigate(typeof(LoginStartPage));
            Frame.BackStack.Clear();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplySearchFilter();
        }

        private async void BooksGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            var item = e.ClickedItem as LibraryBookItemView;
            if (item == null)
            {
                return;
            }

            if (!item.IsAudiobook)
            {
                ShowMessage("فعلاً فقط کتاب صوتی از کتابخانه پخش می‌شود.");
                return;
            }

            if (string.IsNullOrWhiteSpace(item.Uuid))
            {
                ShowMessage("شناسه کتاب صوتی نامعتبر است.");
                return;
            }

            var player = FidiboPlayer.Current;
            var isSameAudiobook = player.HasActiveItem
                && string.Equals(player.CurrentContentUuid, item.Uuid, StringComparison.OrdinalIgnoreCase);

            if (isSameAudiobook)
            {
                if (player.IsPlaying)
                {
                    return;
                }

                player.Resume();
                UpdateNowPlayingBar();
                StatusText.Text = "ادامه پخش: " + item.Title;
                return;
            }

            await StartAudiobookAsync(item);
        }

        private void ChaptersButton_Click(object sender, RoutedEventArgs e)
        {
            OpenChapterModal();
        }

        private void CloseChapterModalButton_Click(object sender, RoutedEventArgs e)
        {
            CloseChapterModal();
        }

        private void ChapterModalOverlay_Tapped(object sender, TappedRoutedEventArgs e)
        {
            CloseChapterModal();
        }

        private void ChapterSheet_Tapped(object sender, TappedRoutedEventArgs e)
        {
            e.Handled = true;
        }

        private async void ChapterPlayButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null)
            {
                return;
            }

            var episodeUuid = button.Tag as string;
            if (string.IsNullOrWhiteSpace(episodeUuid))
            {
                return;
            }

            await PlaySelectedChapterAsync(episodeUuid);
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            var player = FidiboPlayer.Current;
            if (player.IsPlaying)
            {
                player.Pause();
            }
            else
            {
                player.Resume();
            }

            UpdateNowPlayingBar();
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            CloseChapterModal();
            FidiboPlayer.Current.Stop();
            UpdateNowPlayingBar();
        }

        private void ProgressSlider_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            _isUserSeeking = true;
        }

        private void ProgressSlider_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            CommitSeekFromSlider();
        }

        private void ProgressSlider_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            CommitSeekFromSlider();
        }

        private void ProgressSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressSliderChange || !_isUserSeeking)
            {
                return;
            }

            var player = FidiboPlayer.Current;
            var duration = player.Duration;
            if (duration <= TimeSpan.Zero)
            {
                return;
            }

            var position = TimeSpan.FromSeconds(duration.TotalSeconds * ProgressSlider.Value);
            PositionText.Text = FormatClock(position);
        }

        private void CommitSeekFromSlider()
        {
            if (!_isUserSeeking)
            {
                return;
            }

            _isUserSeeking = false;

            var player = FidiboPlayer.Current;
            if (!player.HasActiveItem)
            {
                return;
            }

            var duration = player.Duration;
            if (duration <= TimeSpan.Zero)
            {
                return;
            }

            var position = TimeSpan.FromSeconds(duration.TotalSeconds * ProgressSlider.Value);
            player.Seek(position);
            UpdateProgressUi();
        }

        private void ProgressTimer_Tick(object sender, object e)
        {
            if (_isUserSeeking)
            {
                return;
            }

            UpdateProgressUi();
        }

        private async void Player_PlaybackStateChanged(object sender, EventArgs e)
        {
            await Dispatcher.RunAsync(
                CoreDispatcherPriority.Normal,
                () =>
                {
                    UpdateNowPlayingBar();
                    if (ChapterModalOverlay.Visibility == Visibility.Visible)
                    {
                        RefreshChapterModalHeader();
                        BuildChapterList();
                    }
                });
        }

        private async Task StartAudiobookAsync(LibraryBookItemView item)
        {
            if (_isStartingPlayback)
            {
                return;
            }

            _isStartingPlayback = true;
            SetBusy(true);
            HideMessage();
            StatusText.Text = "آماده‌سازی پخش: " + item.Title;

            try
            {
                await FidiboPlayer.Current.PlayAudiobookAsync(item.Uuid, item.Title, item.CoverUrl);
                UpdateNowPlayingBar();
                StatusText.Text = "در حال پخش: " + item.Title;
            }
            catch (FidiboApiException ex)
            {
                ShowMessage(string.IsNullOrWhiteSpace(ex.Message)
                    ? "شروع پخش ناموفق بود."
                    : ex.Message);
            }
            catch (Exception ex)
            {
                ShowMessage("خطا در پخش: " + ex.Message);
                if (!OfflineAudioService.IsOnline)
                    await ShowBookChaptersAsync(item.Uuid, item.Title, item.CoverUrl);
            }
            finally
            {
                _isStartingPlayback = false;
                SetBusy(false);
            }
        }

        private async Task PlaySelectedChapterAsync(string episodeUuid)
        {
            if (_isSwitchingChapter)
            {
                return;
            }

            _isSwitchingChapter = true;
            SetBusy(true);

            try
            {
                await FidiboPlayer.Current.PlayBookChapterAsync(_sheetBook.ContentUuid, episodeUuid);
                CloseChapterModal();
                UpdateNowPlayingBar();
                StatusText.Text = "فصل: " + (FidiboPlayer.Current.CurrentEpisodeTitle ?? episodeUuid);
            }
            catch (FidiboApiException ex)
            {
                ShowDownloadError(episodeUuid, string.IsNullOrWhiteSpace(ex.Message)
                    ? "تعویض فصل ناموفق بود."
                    : ex.Message);
            }
            catch (Exception ex)
            {
                ShowDownloadError(episodeUuid, "خطا در پخش فصل: " + ex.Message);
            }
            finally
            {
                _isSwitchingChapter = false;
                SetBusy(false);
            }
        }

        private async void OpenChapterModal()
        {
            var player = FidiboPlayer.Current;
            await ShowBookChaptersAsync(player.CurrentContentUuid, player.CurrentTitle, player.CurrentCoverUrl);
        }

        private void CloseChapterModal()
        {
            ChapterModalOverlay.Visibility = Visibility.Collapsed;
        }

        private void RefreshChapterModalHeader()
        {
            var player = FidiboPlayer.Current;
            ChapterModalBookTitle.Text = _sheetBook == null ? player.CurrentTitle : _sheetBook.Title;
            ChapterModalCurrentChapter.Text = _sheetBook != null && _sheetBook.ContentUuid != player.CurrentContentUuid
                ? "برای دانلود یا پخش، فصل را انتخاب کنید"
                : string.IsNullOrWhiteSpace(player.CurrentEpisodeTitle)
                ? "—"
                : player.CurrentEpisodeTitle;

            SetCoverImage(ChapterModalCover, _sheetBook == null ? player.CurrentCoverUrl : (_sheetBook.CoverPath ?? _sheetBook.CoverUrl));
        }

        private void BuildChapterList()
        {
            var player = FidiboPlayer.Current;
            _chapters.Clear();

            foreach (var episode in _sheetBook == null ? player.Chapters : _sheetBook.Chapters)
            {
                if (episode == null || string.IsNullOrWhiteSpace(episode.EpisodeUuid))
                {
                    continue;
                }

                _chapters.Add(ChapterItemView.FromEpisode(
                    episode,
                    _sheetBook != null && _sheetBook.ContentUuid != player.CurrentContentUuid ? null : player.CurrentEpisodeUuid,
                    ChapterRowCurrentBrush,
                    ChapterRowNormalBrush));
            }
            UpdateDownloadRows();
        }

        private void UpdateNowPlayingBar()
        {
            var player = FidiboPlayer.Current;
            if (!player.HasActiveItem)
            {
                NowPlayingBar.Visibility = Visibility.Collapsed;
                StopProgressTimer();
                return;
            }

            NowPlayingBar.Visibility = Visibility.Visible;
            NowPlayingTitle.Text = player.CurrentTitle ?? "کتاب صوتی";
            NowPlayingSubtitle.Text = string.IsNullOrWhiteSpace(player.CurrentEpisodeTitle)
                ? (player.IsPlaying ? "در حال پخش" : "متوقف")
                : player.CurrentEpisodeTitle;

            PlayPauseButton.Content = player.IsPlaying ? "\uE769" : "\uE768";
            ChaptersButton.IsEnabled = player.Chapters != null && player.Chapters.Count > 0;
            SetCoverImage(NowPlayingCover, player.CurrentCoverUrl);

            UpdateProgressUi();

            if (player.IsPlaying)
            {
                StartProgressTimer();
            }
            else
            {
                StopProgressTimer();
            }
        }

        private void UpdateProgressUi()
        {
            var player = FidiboPlayer.Current;
            if (!player.HasActiveItem)
            {
                return;
            }

            var position = player.Position;
            var duration = player.Duration;

            PositionText.Text = FormatClock(position);
            DurationText.Text = FormatClock(duration);

            if (_isUserSeeking)
            {
                return;
            }

            _suppressSliderChange = true;
            try
            {
                if (duration > TimeSpan.Zero)
                {
                    ProgressSlider.Maximum = 1;
                    ProgressSlider.Value = Math.Max(0, Math.Min(1, position.TotalSeconds / duration.TotalSeconds));
                    ProgressSlider.IsEnabled = true;
                }
                else
                {
                    ProgressSlider.Value = 0;
                    ProgressSlider.IsEnabled = false;
                }
            }
            finally
            {
                _suppressSliderChange = false;
            }
        }

        private void StartProgressTimer()
        {
            if (!_progressTimer.IsEnabled)
            {
                _progressTimer.Start();
            }
        }

        private void StopProgressTimer()
        {
            if (_progressTimer.IsEnabled)
            {
                _progressTimer.Stop();
            }
        }

        private static void SetCoverImage(Image image, string coverUrl)
        {
            if (image == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(coverUrl))
            {
                image.Source = null;
                return;
            }

            try
            {
                image.Source = CreateCover(coverUrl);
            }
            catch
            {
                image.Source = null;
            }
        }

        private static string FormatClock(TimeSpan value)
        {
            if (value < TimeSpan.Zero)
            {
                value = TimeSpan.Zero;
            }

            if (value.TotalHours >= 1)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}:{1:D2}:{2:D2}",
                    (int)value.TotalHours,
                    value.Minutes,
                    value.Seconds);
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}:{1:D2}",
                (int)value.TotalMinutes,
                value.Seconds);
        }

        private async Task LoadFirstPageAsync()
        {
            _offset = 0;
            _total = 0;
            _hasMore = true;
            _allBooks.Clear();
            _books.Clear();
            MergeOfflineBooks();
            ApplySearchFilter();
            if (SearchBox != null)
            {
                SearchBox.Text = string.Empty;
            }

            await LoadNextPageAsync();
        }

        private async Task LoadNextPageAsync()
        {
            if (!OfflineAudioService.IsOnline)
            {
                StatusText.Text = "آفلاین — کتاب‌های ذخیره‌شده نمایش داده می‌شوند";
                LoadMoreButton.Visibility = Visibility.Collapsed;
                return;
            }
            if (_isLoading || !_hasMore)
            {
                return;
            }

            _isLoading = true;
            SetBusy(true);
            HideMessage();

            try
            {
                var query = LibraryBooksQuery.CreateAllBooks(_offset, "newest");
                var page = await FidiboApi.Client.GetLibraryBooksAsync(query);

                if (page.Total > 0)
                {
                    _total = page.Total;
                }

                if (page.Items != null)
                {
                    foreach (var book in page.Items)
                    {
                        _allBooks.RemoveAll(x => x.Uuid == book.Uuid);
                        _allBooks.Add(LibraryBookItemView.FromModel(book));
                    }

                    _offset += page.Items.Count;
                    _hasMore = page.Items.Count > 0 && _offset < _total;
                    if (page.Items.Count == 0)
                    {
                        _hasMore = false;
                    }
                }
                else
                {
                    _hasMore = false;
                }

                MergeOfflineBooks();
                ApplySearchFilter();

                StatusText.Text = _total > 0
                    ? ("نمایش " + _allBooks.Count + " از " + _total + " کتاب")
                    : ("نمایش " + _allBooks.Count + " کتاب");

                if (_allBooks.Count == 0)
                {
                    ShowMessage("کتابی در کتابخانه شما پیدا نشد.");
                }

                LoadMoreButton.Visibility = _hasMore ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (FidiboApiException ex)
            {
                ShowMessage(string.IsNullOrWhiteSpace(ex.Message)
                    ? "بارگذاری کتابخانه ناموفق بود."
                    : ex.Message);
            }
            catch
            {
                ShowMessage("خطا در ارتباط با سرور. دوباره تلاش کنید.");
            }
            finally
            {
                _isLoading = false;
                SetBusy(false);
            }
        }

        private void ApplySearchFilter()
        {
            var query = SearchBox != null ? (SearchBox.Text ?? string.Empty).Trim() : string.Empty;

            IEnumerable<LibraryBookItemView> filtered = _allBooks;
            if (DownloadedOnly != null && DownloadedOnly.IsChecked == true)
                filtered = filtered.Where(x => {
                    var saved = OfflineAudioService.Current.FindBook(x.Uuid);
                    return saved != null && saved.Downloads.Any(d => d.State == ChapterDownloadState.Downloaded);
                });
            if (!string.IsNullOrEmpty(query))
            {
                filtered = filtered.Where(book =>
                    book != null
                    && !string.IsNullOrWhiteSpace(book.Title)
                    && book.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            _books.Clear();
            foreach (var book in filtered)
            {
                _books.Add(book);
            }

            if (_allBooks.Count > 0 && _books.Count == 0 && !string.IsNullOrEmpty(query))
            {
                ShowMessage("نتیجه‌ای برای «" + query + "» پیدا نشد.");
            }
            else if (_books.Count > 0)
            {
                HideMessage();
            }
        }

        private void SetBusy(bool isBusy)
        {
            BusyRing.IsActive = isBusy;
            BusyRing.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            RefreshButton.IsEnabled = !isBusy;
            LoadMoreButton.IsEnabled = !isBusy;
            BooksGridView.IsEnabled = !isBusy;
            if (SearchBox != null)
            {
                SearchBox.IsEnabled = !isBusy;
            }
        }

        private void ShowMessage(string message)
        {
            MessageText.Text = message;
            EmptyStatePanel.Visibility = Visibility.Visible;
        }

        private void HideMessage()
        {
            EmptyStatePanel.Visibility = Visibility.Collapsed;
            MessageText.Text = string.Empty;
        }
    }

    public sealed class ChapterItemView : INotifyPropertyChanged
    {
        private ChapterDownload _download;
        private string _downloadError;
        public event PropertyChangedEventHandler PropertyChanged;
        public void UpdateDownload(ChapterDownload download)
        {
            _download = download;
            var handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(string.Empty));
        }
        public void SetDownloadError(string message)
        {
            _downloadError = message;
            UpdateDownload(_download);
        }
        private ChapterDownloadState DownloadState { get { return _download == null ? ChapterDownloadState.NotDownloaded : _download.State; } }
        public string DownloadDiagnostic
        {
            get
            {
                return DownloadState == ChapterDownloadState.Failed && !string.IsNullOrEmpty(_download.ErrorCode)
                    ? _download.FailureStage + ": " + _download.ErrorCode : null;
            }
        }
        public Visibility DownloadDiagnosticVisibility
        {
            get { return string.IsNullOrEmpty(DownloadDiagnostic) ? Visibility.Collapsed : Visibility.Visible; }
        }
        public string DownloadText
        {
            get
            {
                if (!string.IsNullOrEmpty(_downloadError)) return _downloadError;
                switch (DownloadState)
                {
                    case ChapterDownloadState.Queued: return "در صف دانلود";
                    case ChapterDownloadState.Paused: return "دانلود متوقف شده";
                    case ChapterDownloadState.WaitingForNetwork: return "منتظر اتصال بدون محدودیت";
                    case ChapterDownloadState.Validating: return "بررسی فایل";
                    case ChapterDownloadState.Downloaded: return "دانلودشده · " + Megabytes(_download.TotalBytes);
                    case ChapterDownloadState.Failed: return _download.Error ?? "دانلود ناموفق؛ تلاش دوباره";
                    case ChapterDownloadState.Downloading:
                        return _download.TotalBytes > 0 ? "دانلود " + DownloadPercent.ToString("0") + "٪" : "دانلود " + Megabytes(_download.BytesReceived);
                    default: return "دانلود نشده";
                }
            }
        }
        private static string Megabytes(ulong bytes) { return (bytes / 1048576d).ToString("0.0") + " MB"; }
        public double DownloadPercent { get { return _download == null || _download.TotalBytes == 0 ? 0 : Math.Min(100, 100d * _download.BytesReceived / _download.TotalBytes); } }
        public bool DownloadIndeterminate { get { return _download == null || _download.TotalBytes == 0; } }
        public Visibility DownloadProgressVisibility { get { return DownloadState == ChapterDownloadState.Downloading ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility CancelDownloadVisibility
        {
            get { return DownloadState == ChapterDownloadState.Queued || DownloadState == ChapterDownloadState.Downloading ||
                DownloadState == ChapterDownloadState.Paused || DownloadState == ChapterDownloadState.WaitingForNetwork ? Visibility.Visible : Visibility.Collapsed; }
        }
        public bool DownloadActionEnabled { get { return DownloadState != ChapterDownloadState.Validating && DownloadState != ChapterDownloadState.Queued; } }
        public string DownloadActionGlyph
        {
            get
            {
                if (DownloadState == ChapterDownloadState.Downloaded) return "\uE74D";
                if (DownloadState == ChapterDownloadState.Downloading || DownloadState == ChapterDownloadState.WaitingForNetwork) return "\uE769";
                if (DownloadState == ChapterDownloadState.Paused) return "\uE768";
                return "\uE896";
            }
        }
        public string DownloadActionLabel
        {
            get
            {
                if (DownloadState == ChapterDownloadState.Downloaded) return "حذف دانلود";
                if (DownloadState == ChapterDownloadState.Downloading || DownloadState == ChapterDownloadState.WaitingForNetwork) return "توقف دانلود";
                if (DownloadState == ChapterDownloadState.Paused) return "ادامه دانلود";
                return "دانلود / تلاش دوباره";
            }
        }

        public string EpisodeUuid { get; set; }

        public string Title { get; set; }

        public string DurationText { get; set; }

        public bool IsCurrent { get; set; }

        public Brush RowBackground { get; set; }

        public Visibility AccentBarVisibility
        {
            get { return IsCurrent ? Visibility.Visible : Visibility.Collapsed; }
        }

        public Visibility StatusVisibility
        {
            get { return IsCurrent ? Visibility.Visible : Visibility.Collapsed; }
        }

        public string StatusText
        {
            get { return IsCurrent ? "در حال پخش" : string.Empty; }
        }

        public static ChapterItemView FromEpisode(
            AudiobookPlaylistEpisode episode,
            string currentEpisodeUuid,
            Brush currentBrush,
            Brush normalBrush)
        {
            var isCurrent = string.Equals(
                episode.EpisodeUuid,
                currentEpisodeUuid,
                StringComparison.OrdinalIgnoreCase);

            return new ChapterItemView
            {
                EpisodeUuid = episode.EpisodeUuid,
                Title = episode.DisplayTitle,
                DurationText = string.IsNullOrWhiteSpace(episode.DisplayDuration)
                    ? string.Empty
                    : episode.DisplayDuration,
                IsCurrent = isCurrent,
                RowBackground = isCurrent ? currentBrush : normalBrush
            };
        }
    }

    public sealed class LibraryBookItemView
    {
        public string Uuid { get; set; }

        public string Title { get; set; }

        public string ContentType { get; set; }

        public string ContentTypeKey { get; set; }

        public string CoverUrl { get; set; }

        public bool IsAudiobook
        {
            get
            {
                if (string.IsNullOrWhiteSpace(ContentTypeKey))
                {
                    return false;
                }

                return string.Equals(ContentTypeKey, "audiobook", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(ContentTypeKey, "micro_audiobook", StringComparison.OrdinalIgnoreCase);
            }
        }

        public string PlayHint
        {
            get { return IsAudiobook ? "برای پخش ضربه بزنید" : string.Empty; }
        }

        public Visibility AudiobookBadgeVisibility
        {
            get { return IsAudiobook ? Visibility.Visible : Visibility.Collapsed; }
        }

        public BitmapImage CoverImage
        {
            get
            {
                if (string.IsNullOrWhiteSpace(CoverUrl))
                {
                    return null;
                }

                try
                {
                    return LibraryPage.CreateCover(CoverUrl);
                }
                catch
                {
                    return null;
                }
            }
        }

        public static LibraryBookItemView FromModel(LibraryBook book)
        {
            if (book == null)
            {
                return new LibraryBookItemView
                {
                    Title = "(بدون عنوان)",
                    ContentType = "کتاب"
                };
            }

            return new LibraryBookItemView
            {
                Uuid = book.Uuid,
                Title = book.DisplayTitle,
                ContentType = book.DisplayContentType,
                ContentTypeKey = book.ContentType,
                CoverUrl = book.CoverImageUrl
            };
        }
    }
}
