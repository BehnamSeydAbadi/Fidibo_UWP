using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Api;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Storage;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>Account-scoped, non-roaming audio and catalog. No signed URLs are persisted.</summary>
    public sealed class OfflineAudioStore
    {
        private readonly SemaphoreSlim _writer = new SemaphoreSlim(1, 1);
        public StorageFolder Folder { get; private set; }

        public OfflineAudioStore() { }

        internal OfflineAudioStore(StorageFolder folder) { Folder = folder; }

        public static string AccountKey(string userUuid)
        {
            if (string.IsNullOrWhiteSpace(userUuid)) throw new InvalidOperationException("شناسه حساب در دسترس نیست. دوباره وارد شوید.");
            var hash = HashAlgorithmProvider.OpenAlgorithm(HashAlgorithmNames.Sha256);
            return CryptographicBuffer.EncodeToHexString(hash.HashData(
                CryptographicBuffer.ConvertStringToBinary(userUuid, BinaryStringEncoding.Utf8)));
        }

        public static string Id(string value) { return Guid.Parse(value).ToString("N"); }

        public async Task<OfflineCatalog> OpenAsync(string accountKey)
        {
            var root = await ApplicationData.Current.LocalCacheFolder.CreateFolderAsync("OfflineAudio", CreationCollisionOption.OpenIfExists);
            Folder = await root.CreateFolderAsync(accountKey, CreationCollisionOption.OpenIfExists);
            var file = await Folder.TryGetItemAsync("catalog.json") as StorageFile;
            if (file == null) return new OfflineCatalog();
            try
            {
                var catalog = JsonUtil.Deserialize<OfflineCatalog>(await FileIO.ReadTextAsync(file));
                if (catalog == null || catalog.Version != 1 || catalog.Books == null)
                    throw new InvalidDataException("Unsupported offline catalog.");
                return catalog;
            }
            catch (System.Runtime.Serialization.SerializationException)
            {
                // Preserve unreadable metadata for diagnosis rather than silently overwriting it.
                throw new InvalidDataException("فهرست دانلودها خوانده نشد. فضای ذخیره‌سازی برنامه را بررسی کنید.");
            }
        }

        public async Task SaveAsync(OfflineCatalog catalog)
        {
            await _writer.WaitAsync();
            try
            {
                var json = JsonUtil.Serialize(catalog);
                var temp = await Folder.CreateFileAsync("catalog.tmp", CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(temp, json);
                await temp.RenameAsync("catalog.json", NameCollisionOption.ReplaceExisting);
            }
            finally { _writer.Release(); }
        }

        public Task<StorageFolder> BookFolderAsync(string bookUuid)
        {
            return Folder.CreateFolderAsync(Id(bookUuid), CreationCollisionOption.OpenIfExists).AsTask();
        }

        public async Task<StorageFile> FindAsync(string bookUuid, string episodeUuid, bool partial = false)
        {
            var folder = await Folder.TryGetItemAsync(Id(bookUuid)) as StorageFolder;
            return folder == null ? null : await folder.TryGetItemAsync(Id(episodeUuid) + (partial ? ".part" : ".mp3")) as StorageFile;
        }

        internal async Task<StorageFile> CreatePartialAsync(ChapterDownload download)
        {
            // Background Transfer on Mobile can reject a deeply nested target at completion.
            // Keep its destination short; the catalog records the OS-generated unique name.
            var file = await Folder.CreateFileAsync("d.part", CreationCollisionOption.GenerateUniqueName);
            download.PartialFileName = file.Name;
            return file;
        }

        internal string PartialPath(string bookUuid, ChapterDownload download)
        {
            if (string.IsNullOrEmpty(download.PartialFileName))
                return Path.Combine(Folder.Path, Id(bookUuid), Id(download.EpisodeUuid) + ".part");
            if (download.PartialFileName.Length > 64 ||
                !System.Text.RegularExpressions.Regex.IsMatch(download.PartialFileName, @"\Ad(?: \([1-9][0-9]*\))?\.part\z"))
                throw new InvalidDataException("نام فایل موقت دانلود نامعتبر است.");
            return Path.Combine(Folder.Path, download.PartialFileName);
        }

        internal async Task<StorageFile> FindPartialAsync(string bookUuid, ChapterDownload download)
        {
            PartialPath(bookUuid, download); // Validate persisted names before any file access.
            return string.IsNullOrEmpty(download.PartialFileName)
                ? await FindAsync(bookUuid, download.EpisodeUuid, true)
                : await Folder.TryGetItemAsync(download.PartialFileName) as StorageFile;
        }

        internal async Task<bool> CanFinalizeAsync(string bookUuid, ChapterDownload download)
        {
            var final = await FindAsync(bookUuid, download.EpisodeUuid);
            if (download.TransferCompleted)
                return final != null || await FindPartialAsync(bookUuid, download) != null;
            // Older versions renamed only after a successful transfer and size check.
            // Never infer completion from a progress percentage or an unmarked .part file.
            return download.FailureStage != "validate-file" && final != null && download.TotalBytes > 0 &&
                (await final.GetBasicPropertiesAsync()).Size == download.TotalBytes;
        }

        public async Task<StorageFile> ValidateAsync(string bookUuid, ChapterDownload download, Action<string> stageChanged = null)
        {
            if (stageChanged != null) stageChanged("validate-file");
            var file = await FindAsync(bookUuid, download.EpisodeUuid);
            if (file == null) file = await FindPartialAsync(bookUuid, download);
            if (file == null) throw new InvalidDataException("فایل دانلود پیدا نشد.");
            var size = (await file.GetBasicPropertiesAsync()).Size;
            if (size == 0 || (download.TotalBytes > 0 && size != download.TotalBytes))
                throw new InvalidDataException("دانلود کامل نیست. دوباره تلاش کنید.");
            using (var stream = await file.OpenStreamForReadAsync())
            {
                await Mp3FileValidator.ValidateAsync(stream);
            }
            if (stageChanged != null) stageChanged("rename-file");
            if (file.FileType != ".mp3")
                await file.MoveAsync(await BookFolderAsync(bookUuid), Id(download.EpisodeUuid) + ".mp3", NameCollisionOption.ReplaceExisting);
            // GetMusicPropertiesAsync is not a playback validator and may fail on Mobile.
            // Reload after rename instead of retaining cached .part file metadata.
            file = await FindAsync(bookUuid, download.EpisodeUuid);
            if (file == null) throw new IOException("فایل پس از ثبت نهایی پیدا نشد.");
            download.BytesReceived = size;
            download.TotalBytes = size;
            download.PartialFileName = null;
            return file;
        }

        public async Task DeleteChapterAsync(string bookUuid, string episodeUuid, ChapterDownload download = null)
        {
            if (download != null)
            {
                var staged = await FindPartialAsync(bookUuid, download);
                if (staged != null) await staged.DeleteAsync();
                download.PartialFileName = null;
            }
            var file = await FindAsync(bookUuid, episodeUuid);
            if (file != null) await file.DeleteAsync();
            var partial = await FindAsync(bookUuid, episodeUuid, true);
            if (partial != null) await partial.DeleteAsync();
        }
    }
}
