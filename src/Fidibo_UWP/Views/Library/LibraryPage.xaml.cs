using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Library;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Auth;
using Fidibo_UWP.Services.Player;
using Fidibo_UWP.Views.Auth;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace Fidibo_UWP.Views.Library
{
    public sealed partial class LibraryPage : Page
    {
        private readonly ObservableCollection<LibraryBookItemView> _books =
            new ObservableCollection<LibraryBookItemView>();

        private readonly ObservableCollection<ChapterItemView> _chapters =
            new ObservableCollection<ChapterItemView>();

        private int _offset;
        private int _total;
        private bool _isLoading;
        private bool _hasMore = true;
        private bool _isStartingPlayback;
        private bool _isSwitchingChapter;

        public LibraryPage()
        {
            this.InitializeComponent();
            BooksGridView.ItemsSource = _books;
            ChaptersListView.ItemsSource = _chapters;
            Loaded += LibraryPage_Loaded;
        }

        private void LibraryPage_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateBooksGridLayout();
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
            // Cover + two title lines + content type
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

            if (_books.Count == 0)
            {
                await LoadFirstPageAsync();
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            FidiboPlayer.Current.PlaybackStateChanged -= Player_PlaybackStateChanged;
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

        private void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            FidiboPlayer.Current.Pause();
            UpdateNowPlayingBar();
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            FidiboPlayer.Current.Resume();
            UpdateNowPlayingBar();
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            CloseChapterModal();
            FidiboPlayer.Current.Stop();
            UpdateNowPlayingBar();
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
                await FidiboPlayer.Current.PlayChapterAsync(episodeUuid);
                CloseChapterModal();
                UpdateNowPlayingBar();
                StatusText.Text = "فصل: " + (FidiboPlayer.Current.CurrentEpisodeTitle ?? episodeUuid);
            }
            catch (FidiboApiException ex)
            {
                ShowMessage(string.IsNullOrWhiteSpace(ex.Message)
                    ? "تعویض فصل ناموفق بود."
                    : ex.Message);
            }
            catch (Exception ex)
            {
                ShowMessage("خطا در پخش فصل: " + ex.Message);
            }
            finally
            {
                _isSwitchingChapter = false;
                SetBusy(false);
            }
        }

        private void OpenChapterModal()
        {
            var player = FidiboPlayer.Current;
            if (!player.HasActiveItem)
            {
                return;
            }

            if (player.Chapters == null || player.Chapters.Count == 0)
            {
                ShowMessage("فهرست فصل‌ها در دسترس نیست.");
                return;
            }

            RefreshChapterModalHeader();
            BuildChapterList();
            ChapterModalOverlay.Visibility = Visibility.Visible;
        }

        private void CloseChapterModal()
        {
            ChapterModalOverlay.Visibility = Visibility.Collapsed;
        }

        private void RefreshChapterModalHeader()
        {
            var player = FidiboPlayer.Current;
            ChapterModalBookTitle.Text = player.CurrentTitle ?? "کتاب صوتی";
            ChapterModalCurrentChapter.Text = player.CurrentEpisodeTitle ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(player.CurrentCoverUrl))
            {
                try
                {
                    ChapterModalCover.Source = new BitmapImage(new Uri(player.CurrentCoverUrl));
                }
                catch
                {
                    ChapterModalCover.Source = null;
                }
            }
            else
            {
                ChapterModalCover.Source = null;
            }
        }

        private void BuildChapterList()
        {
            var player = FidiboPlayer.Current;
            _chapters.Clear();

            foreach (var episode in player.Chapters)
            {
                if (episode == null || string.IsNullOrWhiteSpace(episode.EpisodeUuid))
                {
                    continue;
                }

                _chapters.Add(ChapterItemView.FromEpisode(episode, player.CurrentEpisodeUuid));
            }
        }

        private void UpdateNowPlayingBar()
        {
            var player = FidiboPlayer.Current;
            if (!player.HasActiveItem)
            {
                NowPlayingBar.Visibility = Visibility.Collapsed;
                CloseChapterModal();
                return;
            }

            NowPlayingBar.Visibility = Visibility.Visible;
            NowPlayingTitle.Text = player.CurrentTitle ?? "کتاب صوتی";
            NowPlayingSubtitle.Text = string.IsNullOrWhiteSpace(player.CurrentEpisodeTitle)
                ? (player.IsPlaying ? "در حال پخش" : "متوقف")
                : player.CurrentEpisodeTitle;

            PauseButton.IsEnabled = player.IsPlaying;
            PlayButton.IsEnabled = !player.IsPlaying;
            ChaptersButton.IsEnabled = player.Chapters != null && player.Chapters.Count > 0;
        }

        private async Task LoadFirstPageAsync()
        {
            _offset = 0;
            _total = 0;
            _hasMore = true;
            _books.Clear();
            await LoadNextPageAsync();
        }

        private async Task LoadNextPageAsync()
        {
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
                        _books.Add(LibraryBookItemView.FromModel(book));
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

                StatusText.Text = _total > 0
                    ? ("نمایش " + _books.Count + " از " + _total + " کتاب")
                    : ("نمایش " + _books.Count + " کتاب");

                if (_books.Count == 0)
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

        private void SetBusy(bool isBusy)
        {
            BusyRing.IsActive = isBusy;
            BusyRing.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            RefreshButton.IsEnabled = !isBusy;
            LoadMoreButton.IsEnabled = !isBusy;
            BooksGridView.IsEnabled = !isBusy;
        }

        private void ShowMessage(string message)
        {
            MessageText.Text = message;
            MessageText.Visibility = Visibility.Visible;
        }

        private void HideMessage()
        {
            MessageText.Visibility = Visibility.Collapsed;
        }
    }

    public sealed class ChapterItemView
    {
        public string EpisodeUuid { get; set; }

        public string Title { get; set; }

        public string DurationText { get; set; }

        public bool IsCurrent { get; set; }

        public string StatusText
        {
            get { return IsCurrent ? "در حال پخش" : string.Empty; }
        }

        public static ChapterItemView FromEpisode(AudiobookPlaylistEpisode episode, string currentEpisodeUuid)
        {
            return new ChapterItemView
            {
                EpisodeUuid = episode.EpisodeUuid,
                Title = episode.DisplayTitle,
                DurationText = string.IsNullOrWhiteSpace(episode.DisplayDuration)
                    ? string.Empty
                    : ("⏱ " + episode.DisplayDuration),
                IsCurrent = string.Equals(
                    episode.EpisodeUuid,
                    currentEpisodeUuid,
                    StringComparison.OrdinalIgnoreCase)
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
                    return new BitmapImage(new Uri(CoverUrl));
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
