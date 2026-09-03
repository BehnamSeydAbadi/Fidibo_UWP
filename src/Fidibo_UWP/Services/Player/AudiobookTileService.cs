using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;
using Windows.Data.Xml.Dom;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.UI.Notifications;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>One persistent primary-tile notification for the last audiobook actually played.</summary>
    public sealed class AudiobookTileService
    {
        public static AudiobookTileService Current { get; } = new AudiobookTileService(
            () => ApplicationData.Current.LocalFolder.CreateFolderAsync("Tile", CreationCollisionOption.OpenIfExists).AsTask(),
            document =>
            {
                var updater = TileUpdateManager.CreateTileUpdaterForApplication();
                updater.EnableNotificationQueue(false);
                updater.Update(new TileNotification(document));
            },
            () => TileUpdateManager.CreateTileUpdaterForApplication().Clear());

        private readonly Func<Task<StorageFolder>> _getFolder;
        private readonly Action<XmlDocument> _publish;
        private readonly Action _clear;
        private readonly SemaphoreSlim _work = new SemaphoreSlim(1, 1);
        private readonly object _sync = new object();
        private CancellationTokenSource _cancellation;
        private string _lastKey;
        private int _version;
        private Task _pending = Task.CompletedTask;

        internal AudiobookTileService(Func<Task<StorageFolder>> getFolder, Action<XmlDocument> publish, Action clear)
        {
            _getFolder = getFolder;
            _publish = publish;
            _clear = clear;
        }

        public Task UpdateAsync(PreparedPlayback book)
        {
            if (book == null) return Task.CompletedTask;
            lock (_sync)
            {
                var key = book.AccountKey + "/" + book.ContentUuid + "/" + book.Title + "/" + book.CoverUrl;
                if (_lastKey == key) return _pending;
                _lastKey = key;
                if (_cancellation != null) _cancellation.Cancel();
                _cancellation = new CancellationTokenSource();
                _pending = UpdateCoreAsync(book, ++_version, _cancellation);
                return _pending;
            }
        }

        private async Task UpdateCoreAsync(PreparedPlayback book, int version, CancellationTokenSource cancellation)
        {
            await _work.WaitAsync();
            try
            {
                lock (_sync)
                {
                    if (version != _version) return;
                    // Never leave the previous book's cover paired with a new title.
                    _publish(CreateContent(book.Title, null));
                }
                var folder = await _getFolder();
                StorageFile cover = null;
                try { cover = await CacheCoverAsync(book, folder, cancellation.Token); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Debug.WriteLine("Tile cover skipped: " + ex.GetType().Name); }
                lock (_sync)
                {
                    if (version == _version && cover != null)
                        _publish(CreateContent(book.Title, "ms-appdata:///local/Tile/" + cover.Name));
                }
                // Each update has its own image name; a late download cannot overwrite another book's cover.
                foreach (var file in await folder.GetFilesAsync())
                {
                    if (version != Volatile.Read(ref _version)) break;
                    if (cover == null || file.Name != cover.Name)
                        await file.DeleteAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Tile update skipped: " + ex.GetType().Name);
                lock (_sync) { if (version == _version) _lastKey = null; }
            }
            finally
            {
                lock (_sync) { if (_cancellation == cancellation) _cancellation = null; }
                cancellation.Dispose();
                _work.Release();
            }
        }

        public async Task ClearAsync()
        {
            lock (_sync)
            {
                ++_version;
                _lastKey = null;
                if (_cancellation != null) _cancellation.Cancel();
            }
            await _work.WaitAsync();
            try
            {
                _clear();
                var folder = await _getFolder();
                foreach (var file in await folder.GetFilesAsync()) await file.DeleteAsync();
            }
            catch (Exception ex) { Debug.WriteLine("Tile cleanup skipped: " + ex.GetType().Name); }
            finally { _work.Release(); }
        }

        private static async Task<StorageFile> CacheCoverAsync(PreparedPlayback book, StorageFolder folder, CancellationToken token)
        {
            var cacheName = OfflineAudioStore.AccountKey(book.AccountKey + "/" + book.ContentUuid) + ".jpg";
            var cached = await folder.TryGetItemAsync(cacheName) as StorageFile;
            if (cached != null) return cached;
            using (var bytes = new MemoryStream())
            {
                if (book.CoverFile != null)
                {
                    if ((await book.CoverFile.GetBasicPropertiesAsync()).Size > 5 * 1024 * 1024) return null;
                    using (var input = await book.CoverFile.OpenStreamForReadAsync()) await input.CopyToAsync(bytes, 8192, token);
                }
                else
                {
                    Uri uri;
                    // Offline playback never needs to contact a cover server.
                    if (book.LocalFile != null || !Uri.TryCreate(book.CoverUrl, UriKind.Absolute, out uri) ||
                        (uri.Scheme != "https" && uri.Scheme != "http")) return null;
                    using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                    using (var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token))
                    {
                        response.EnsureSuccessStatusCode();
                        using (var input = await response.Content.ReadAsStreamAsync())
                        {
                            var buffer = new byte[8192];
                            int read;
                            while ((read = await input.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                            {
                                if (bytes.Length + read > 5 * 1024 * 1024) return null;
                                bytes.Write(buffer, 0, read);
                            }
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                bytes.Position = 0;
                using (var input = bytes.AsRandomAccessStream())
                {
                    var decoder = await BitmapDecoder.CreateAsync(input);
                    if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0 || decoder.PixelWidth > 8192 || decoder.PixelHeight > 8192) return null;
                    var scale = Math.Min(1d, 310d / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
                    var width = Math.Max(1u, (uint)(decoder.PixelWidth * scale));
                    var height = Math.Max(1u, (uint)(decoder.PixelHeight * scale));
                    var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                        new BitmapTransform { ScaledWidth = width, ScaledHeight = height },
                        ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
                    token.ThrowIfCancellationRequested();
                    var file = await folder.CreateFileAsync(Guid.NewGuid().ToString("N") + ".jpg", CreationCollisionOption.FailIfExists);
                    using (var output = await file.OpenAsync(FileAccessMode.ReadWrite))
                    {
                        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output);
                        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, width, height, 96, 96, pixels.DetachPixelData());
                        await encoder.FlushAsync();
                    }
                    // Stay within the older Windows 10 tile image budget too.
                    if ((await file.GetBasicPropertiesAsync()).Size > 200 * 1024) { await file.DeleteAsync(); return null; }
                    token.ThrowIfCancellationRequested();
                    await file.RenameAsync(cacheName, NameCollisionOption.ReplaceExisting);
                    return await folder.GetFileAsync(cacheName);
                }
            }
        }

        internal static XmlDocument CreateContent(string title, string coverUri)
        {
            var document = new XmlDocument();
            document.LoadXml("<tile><visual branding='none'/></tile>");
            var visual = (XmlElement)document.GetElementsByTagName("visual")[0];
            foreach (var size in new[] { "TileSmall", "TileMedium", "TileWide", "TileLarge" })
            {
                var binding = document.CreateElement("binding");
                binding.SetAttribute("template", size);
                binding.SetAttribute("hint-textStacking", "bottom");
                if (!string.IsNullOrEmpty(coverUri))
                {
                    var image = document.CreateElement("image");
                    image.SetAttribute("src", coverUri);
                    image.SetAttribute("placement", "background");
                    image.SetAttribute("hint-overlay", size == "TileSmall" ? "0" : "45");
                    binding.AppendChild(image);
                }
                if (size != "TileSmall" || string.IsNullOrEmpty(coverUri))
                {
                    var text = document.CreateElement("text");
                    text.SetAttribute("hint-style", size == "TileSmall" ? "caption" : "base");
                    text.SetAttribute("hint-wrap", "true");
                    text.SetAttribute("hint-maxLines", size == "TileSmall" ? "2" : "3");
                    text.InnerText = string.IsNullOrWhiteSpace(title) ? "کتاب صوتی" : title;
                    binding.AppendChild(text);
                }
                visual.AppendChild(binding);
            }
            return document;
        }
    }
}
