using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Player;
using Windows.Storage;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace Fidibo_UWP.Views.Library
{
    public sealed partial class LibraryPage
    {
        private OfflineAudiobook _sheetBook;
        private bool _openingChapters;
        private string _offlineLibrarySignature;
        private readonly HashSet<string> _chapterActions = new HashSet<string>();

        private async void BookChaptersButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var book = button == null ? null : _allBooks.FirstOrDefault(x => x.Uuid == button.Tag as string);
            if (book == null) return;
            await ShowBookChaptersAsync(book.Uuid, book.Title, book.CoverUrl);
        }

        private async Task ShowBookChaptersAsync(string uuid, string title, string cover)
        {
            if (_openingChapters || string.IsNullOrWhiteSpace(uuid)) return;
            _openingChapters = true;
            try
            {
                _sheetBook = await OfflineAudioService.Current.GetBookAsync(uuid, title, cover);
                RefreshChapterModalHeader();
                BuildChapterList();
                ChapterModalOverlay.Visibility = Visibility.Visible;
            }
            catch (Exception ex) { ShowMessage(ex.Message); }
            finally { _openingChapters = false; }
        }

        private async void DownloadChapterButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var episode = button == null ? null : button.Tag as string;
            if (_sheetBook == null || string.IsNullOrEmpty(episode)) return;
            var content = _sheetBook.ContentUuid;
            var key = content + "/" + episode;
            if (!_chapterActions.Add(key)) return;
            var service = OfflineAudioService.Current;
            var row = _chapters.FirstOrDefault(x => x.EpisodeUuid == episode);
            if (row != null) row.SetDownloadError(null);
            try
            {
                var record = service.GetDownload(content, episode);
                var state = record == null ? ChapterDownloadState.NotDownloaded : record.State;
                if (state == ChapterDownloadState.Downloaded) await service.RemoveAsync(content, episode);
                else if (state == ChapterDownloadState.Paused) await service.ResumeAsync(content, episode);
                else if (state == ChapterDownloadState.Downloading || state == ChapterDownloadState.WaitingForNetwork)
                    await service.PauseAsync(content, episode);
                else if (state != ChapterDownloadState.Validating && state != ChapterDownloadState.Queued)
                    await service.DownloadAsync(content, episode);
            }
            catch (Exception ex) { ShowDownloadError(episode, ex.Message); }
            finally { _chapterActions.Remove(key); UpdateDownloadRows(); }
        }

        private async void CancelChapterButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var episode = button == null ? null : button.Tag as string;
            if (_sheetBook == null || string.IsNullOrEmpty(episode)) return;
            var content = _sheetBook.ContentUuid;
            var key = content + "/" + episode;
            if (!_chapterActions.Add(key)) return;
            try { await OfflineAudioService.Current.RemoveAsync(content, episode); }
            catch (Exception ex) { ShowDownloadError(episode, ex.Message); }
            finally { _chapterActions.Remove(key); }
        }

        private void ShowDownloadError(string episodeUuid, string message)
        {
            var row = _chapters.FirstOrDefault(x => x.EpisodeUuid == episodeUuid);
            if (row != null) row.SetDownloadError(message);
            StatusText.Text = message;
        }

        private void DownloadedOnly_Changed(object sender, RoutedEventArgs e) { ApplySearchFilter(); }

        private async void Offline_Changed(object sender, EventArgs e)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                UpdateDownloadRows();
                var signature = string.Join("|", OfflineAudioService.Current.Books.Select(x =>
                    x.ContentUuid + ":" + x.Downloads.Count(d => d.State == ChapterDownloadState.Downloaded) + ":" + x.CoverPath));
                if (signature != _offlineLibrarySignature)
                {
                    _offlineLibrarySignature = signature;
                    MergeOfflineBooks();
                    ApplySearchFilter();
                }
            });
        }

        private void UpdateDownloadRows()
        {
            if (_sheetBook == null) return;
            foreach (var row in _chapters)
                row.UpdateDownload(OfflineAudioService.Current.GetDownload(_sheetBook.ContentUuid, row.EpisodeUuid));
        }

        private void MergeOfflineBooks()
        {
            foreach (var book in OfflineAudioService.Current.Books)
            {
                var existing = _allBooks.FirstOrDefault(x => x.Uuid == book.ContentUuid);
                if (existing != null) _allBooks.Remove(existing);
                _allBooks.Add(new LibraryBookItemView
                {
                    Uuid = book.ContentUuid, Title = book.Title, ContentType = "کتاب صوتی",
                    ContentTypeKey = "audiobook", CoverUrl = book.CoverPath ?? (OfflineAudioService.IsOnline ? book.CoverUrl : null)
                });
            }
        }

        internal static BitmapImage CreateCover(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            Uri uri;
            if (Uri.TryCreate(path, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http"))
                return OfflineAudioService.IsOnline ? new BitmapImage(uri) : null;
            var bitmap = new BitmapImage();
            LoadLocalCoverAsync(bitmap, path);
            return bitmap;
        }

        private static async void LoadLocalCoverAsync(BitmapImage bitmap, string path)
        {
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(path);
                using (var stream = await file.OpenReadAsync()) await bitmap.SetSourceAsync(stream);
            }
            catch { /* The cover is optional. */ }
        }
    }
}
