// Source-linked Windows integration checks. The network/catalog and progress doubles below
// isolate the production player's source selection; MediaPlayer and file storage are real.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Playback;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Player;
using Windows.Media.Playback;
using Windows.Storage;

internal static class OfflineAudioChecks
{
    private const string BookId = "11111111-1111-1111-1111-111111111111";
    private const string Episode1 = "22222222-2222-2222-2222-222222222222";
    private const string Episode2 = "33333333-3333-3333-3333-333333333333";
    private static int _checks;

    public static int Main(string[] args)
    {
        try { RunAsync(args[0], args[1], args[2]).GetAwaiter().GetResult(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        ++_checks;
        Console.WriteLine("PASS " + message);
    }

    private static async Task ExpectFailure(Func<Task> action, string message)
    {
        try { await action(); }
        catch (InvalidOperationException) { Check(true, message); return; }
        catch (InvalidDataException) { Check(true, message); return; }
        throw new Exception("Expected failure: " + message);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 150; i++) { if (condition()) return; await Task.Delay(100); }
        throw new Exception("Native playback did not reach the expected state.");
    }

    private static async Task RunAsync(string samplePath, string workPath, string coverPath)
    {
        var folder = await StorageFolder.GetFolderFromPathAsync(workPath);
        var store = new OfflineAudioStore(folder);
        var bookFolder = await store.BookFolderAsync(BookId);
        var sample = await StorageFile.GetFileFromPathAsync(samplePath);
        var partial = await sample.CopyAsync(bookFolder, OfflineAudioStore.Id(Episode1) + ".part", NameCollisionOption.ReplaceExisting);
        var length = (await partial.GetBasicPropertiesAsync()).Size;
        var record = new ChapterDownload { EpisodeUuid = Episode1, State = ChapterDownloadState.Validating, TotalBytes = length + 1 };
        await ExpectFailure(async () => { await store.ValidateAsync(BookId, record); }, "Truncated transfer is rejected");
        record.TotalBytes = length;
        Check(!await store.CanFinalizeAsync(BookId, record), "Full-size partial without transfer completion is not recovered");
        record.TransferCompleted = true;
        Check(await store.CanFinalizeAsync(BookId, record), "Successful transfer can retry finalization without a new download");
        var audio = await store.ValidateAsync(BookId, record);
        Check(audio.FileType == ".mp3", "Validated partial is promoted to an MP3 file");
        Check(await store.FindAsync(BookId, Episode1, true) == null, "Partial name disappears after promotion");
        Check((await store.ValidateAsync(BookId, record)).Path == audio.Path, "Interrupted validation can recover a renamed file");
        record.TransferCompleted = false;
        record.State = ChapterDownloadState.Failed;
        Check(await store.CanFinalizeAsync(BookId, record), "Legacy failed download with a complete renamed file can recover");
        record.FailureStage = "validate-file";
        Check(!await store.CanFinalizeAsync(BookId, record), "Rejected audio is redownloaded instead of retried indefinitely");
        record.FailureStage = null;
        record.TransferCompleted = true;

        var fake = await bookFolder.CreateFileAsync(OfflineAudioStore.Id(Episode2) + ".part", CreationCollisionOption.ReplaceExisting);
        await FileIO.WriteTextAsync(fake, "<html>expired link</html>");
        await ExpectFailure(async () => { await store.ValidateAsync(BookId, new ChapterDownload { EpisodeUuid = Episode2 }); }, "HTML error bodies cannot become downloaded chapters");
        await ExpectFailure(() => Mp3FileValidator.ValidateAsync(new MemoryStream(new byte[0])), "Empty media header is rejected");
        await ExpectFailure(() => Mp3FileValidator.ValidateAsync(new MemoryStream(new byte[] { 73, 68, 51, 4, 0, 0, 0, 0, 0, 0 })), "ID3 metadata without audio frames is rejected");
        var frames = new byte[834]; // Two MPEG-1 Layer III 128 kbps / 44100 Hz frames.
        frames[0] = frames[417] = 0xff;
        frames[1] = frames[418] = 0xfb;
        frames[2] = frames[419] = 0x90;
        await Mp3FileValidator.ValidateAsync(new MemoryStream(frames));
        Check(true, "Untagged MPEG frames pass the structural check");
        await ExpectFailure(() => Mp3FileValidator.ValidateAsync(new MemoryStream(frames.Take(500).ToArray())), "Truncated second audio frame is rejected");
        Check(!await store.CanFinalizeAsync(BookId, new ChapterDownload { EpisodeUuid = Episode2 }), "Unknown-length unfinished partial is not recovered");
        Check(OfflineAudioStore.AccountKey("account-a") == OfflineAudioStore.AccountKey("account-a") &&
              OfflineAudioStore.AccountKey("account-a") != OfflineAudioStore.AccountKey("account-b"), "Storage identity is stable and separated by account");
        try { OfflineAudioStore.Id("../outside"); throw new Exception("Unsafe ID accepted"); }
        catch (FormatException) { Check(true, "Path traversal cannot be used as a chapter ID"); }

        var book = new OfflineAudiobook { ContentUuid = BookId, Title = "Offline fixture" };
        book.Chapters.Add(new AudiobookPlaylistEpisode { EpisodeUuid = Episode1, Title = "One" });
        book.Chapters.Add(new AudiobookPlaylistEpisode { EpisodeUuid = Episode2, Title = "Two" });
        book.Downloads.Add(record);
        var catalog = new OfflineCatalog();
        catalog.Books.Add(book);
        await Task.WhenAll(store.SaveAsync(catalog), store.SaveAsync(catalog));
        var persisted = JsonUtil.Deserialize<OfflineCatalog>(await FileIO.ReadTextAsync(await folder.GetFileAsync("catalog.json")));
        Check(persisted.Books[0].Downloads[0].EpisodeUuid == Episode1, "Serialized catalog survives concurrent saves");
        Check(persisted.Books[0].Downloads[0].TransferCompleted, "Transfer completion survives catalog serialization");
        Check(await folder.TryGetItemAsync("catalog.tmp") == null, "Catalog commit leaves no temporary manifest");

        var stagedRecord = new ChapterDownload { EpisodeUuid = Episode2, TotalBytes = length, TransferCompleted = true };
        var stagedFile = await store.CreatePartialAsync(stagedRecord);
        var stagedPath = stagedFile.Path;
        var oldPath = Path.Combine(bookFolder.Path, OfflineAudioStore.Id(Episode2) + ".part");
        Check(stagedPath.Length <= oldPath.Length - 50, "Mobile transfer destination removes at least 50 path characters");
        var reloadedRecord = JsonUtil.Deserialize<ChapterDownload>(JsonUtil.Serialize(stagedRecord));
        Check(store.PartialPath(BookId, reloadedRecord) == stagedPath, "Saved transfer name resolves to the same reattachment path");
        var otherRecord = new ChapterDownload { EpisodeUuid = "44444444-4444-4444-4444-444444444444" };
        var otherPartial = await store.CreatePartialAsync(otherRecord);
        Check(otherPartial.Path != stagedPath, "Short transfer filenames do not overwrite each other");
        await store.DeleteChapterAsync(BookId, otherRecord.EpisodeUuid, otherRecord);
        Check(!File.Exists(otherPartial.Path) && File.Exists(stagedPath), "Cancel removes only its own staged file");
        await sample.CopyAndReplaceAsync(stagedFile);
        Check(await store.CanFinalizeAsync(BookId, reloadedRecord), "Completed short-path transfer can recover after restart");
        var stagedAudio = await store.ValidateAsync(BookId, reloadedRecord);
        Check(stagedAudio.Path == Path.Combine(bookFolder.Path, OfflineAudioStore.Id(Episode2) + ".mp3") &&
            !File.Exists(stagedPath) && reloadedRecord.PartialFileName == null, "Finalization moves short-path audio into its chapter folder");
        await ExpectFailure(async () => { await store.FindPartialAsync(BookId, new ChapterDownload { EpisodeUuid = Episode2, PartialFileName = "../catalog.json" }); },
            "Persisted temporary filenames cannot escape the account folder");
        await store.DeleteChapterAsync(BookId, Episode2, reloadedRecord);

        OfflineAudioService.Current.Book = book;
        OfflineAudioService.Current.Files[Episode1] = audio;
        var handler = new RejectNetworkHandler();
        var progress = new PlaybackProgressStore();
        PreparedPlayback lastPlayed = null;
        progress.Save(new PlaybackProgressRecord { ContentUuid = BookId, EpisodeUuid = Episode1, PositionSeconds = 75 });
        using (var api = new FidiboApiClient(new HttpClient(handler)))
        {
            using (var player = new FidiboPlayerService(api, progress, new MediaPlayer { Volume = 0 }, played => lastPlayed = played))
            {
                await player.PlayAudiobookAsync(BookId);
                await Until(() => player.IsPlaying && player.Position.TotalSeconds >= 75);
                Check(handler.Requests == 0, "Offline book start uses no receive, playlist or stream requests");
                Check(player.Chapters.Count == 2 && player.HasActiveItem, "Local source exposes cached chapters and an active player");
                await Until(() => lastPlayed != null);
                Check(lastPlayed.ContentUuid == BookId && lastPlayed.Title == book.Title, "Actual playback supplies audiobook metadata to the live tile");
                await ExpectFailure(() => player.PlayBookChapterAsync(BookId, Episode2), "Missing offline chapter reports a useful error");
                Check(lastPlayed.EpisodeUuid == Episode1, "Failed playback selection leaves the last-played tile metadata unchanged");
                Check(player.CurrentEpisodeUuid == Episode1 && player.IsPlaying, "Failed chapter switch preserves the current audio");
                player.Seek(TimeSpan.FromSeconds(120));
                await Until(() => player.Position.TotalSeconds >= 120);
                player.Pause();
                await Until(() => player.IsPaused);
                await player.PlayChapterAsync(Episode1);
                await Until(() => player.IsPlaying);
                Check(player.Position.TotalSeconds >= 120, "Same-chapter resume keeps the listening position");
                player.Stop();
            }
            using (var restarted = new FidiboPlayerService(api, progress, new MediaPlayer { Volume = 0 }, played => lastPlayed = played))
            {
                await restarted.PlayAudiobookAsync(BookId);
                await Until(() => restarted.IsPlaying && restarted.Position.TotalSeconds >= 120);
                Check(true, "A new player resumes the saved local position");
                OfflineAudioService.Current.Files[Episode2] = audio;
                await restarted.PlayBookChapterAsync(BookId, Episode2);
                await Until(() => restarted.IsPlaying && restarted.CurrentEpisodeUuid == Episode2 && restarted.Position.TotalSeconds < 5);
                Check(true, "Explicit downloaded chapter selection starts at zero");
                Check(handler.Requests == 0, "All local playback operations remained network-free");
                restarted.Stop();
            }
        }
        await store.DeleteChapterAsync(BookId, Episode1);
        Check(await store.FindAsync(BookId, Episode1) == null, "Deleting a download removes its local file");
        Check(progress.Load(BookId) != null, "Deleting audio does not delete listening progress");
        await CheckTileAsync(folder, coverPath);
        Console.WriteLine(_checks + " checks passed.");
    }

    private static async Task CheckTileAsync(StorageFolder folder, string coverPath)
    {
        var tileFolder = await folder.CreateFolderAsync("Tile");
        Windows.Data.Xml.Dom.XmlDocument published = null;
        var service = new AudiobookTileService(() => Task.FromResult(tileFolder), xml => published = xml, () => published = null);
        var book = new PreparedPlayback { AccountKey = "test", ContentUuid = BookId, Title = "کتاب & <صوتی>",
            CoverFile = await StorageFile.GetFileFromPathAsync(coverPath) };
        await service.UpdateAsync(book);
        Check(published.GetElementsByTagName("binding").Count == 4 && published.GetElementsByTagName("text")[0].InnerText == book.Title,
            "Tile supports all sizes and preserves Persian/XML-special title characters");
        var imageUri = ((Windows.Data.Xml.Dom.XmlElement)published.GetElementsByTagName("image")[0]).GetAttribute("src");
        var image = await tileFolder.GetFileAsync(imageUri.Substring(imageUri.LastIndexOf('/') + 1));
        Check(imageUri.StartsWith("ms-appdata:///local/Tile/") && (await image.GetBasicPropertiesAsync()).Size < 200 * 1024,
            "Tile cover is a small local image available without a network");
        var restarted = new AudiobookTileService(() => Task.FromResult(tileFolder), xml => published = xml, () => published = null);
        book.CoverFile = null;
        await restarted.UpdateAsync(book);
        Check(published.GetElementsByTagName("image").Count == 4, "A recreated tile service reuses the cached cover offline");
        await restarted.UpdateAsync(new PreparedPlayback { AccountKey = "other-account", ContentUuid = BookId, Title = "Other account" });
        Check(published.GetElementsByTagName("image").Count == 0 && published.GetElementsByTagName("text")[0].InnerText == "Other account",
            "Missing artwork shows the new title without another account's cover");

        var delayedFolder = new TaskCompletionSource<StorageFolder>();
        var racing = new AudiobookTileService(() => delayedFolder.Task, xml => published = xml, () => published = null);
        var older = racing.UpdateAsync(new PreparedPlayback { ContentUuid = BookId, Title = "Older", CoverFile = await StorageFile.GetFileFromPathAsync(coverPath) });
        var newer = racing.UpdateAsync(new PreparedPlayback { ContentUuid = Episode2, Title = "Newer" });
        delayedFolder.SetResult(tileFolder);
        await Task.WhenAll(older, newer);
        Check(published.GetElementsByTagName("text")[0].InnerText == "Newer", "Late cover work cannot replace the latest audiobook tile");
        await racing.ClearAsync();
        Check(published == null && (await tileFolder.GetFilesAsync()).Count == 0, "Logout clears the live notification and cached covers");
        var logoutFolder = new TaskCompletionSource<StorageFolder>();
        var loggingOut = new AudiobookTileService(() => logoutFolder.Task, xml => published = xml, () => published = null);
        var pending = loggingOut.UpdateAsync(book);
        var clearing = loggingOut.ClearAsync();
        logoutFolder.SetResult(tileFolder);
        await Task.WhenAll(pending, clearing);
        Check(published == null, "An in-flight tile update cannot restore a tile after logout");
    }

    private sealed class RejectNetworkHandler : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            throw new InvalidOperationException("Unexpected network request in offline playback.");
        }
    }
}

namespace Fidibo_UWP.Services.Player
{
    // Only these two dependencies are substituted. File validation, JSON, API client,
    // MediaPlayer, and the production FidiboPlayerService are compiled from the application.
    public sealed class OfflineAudioService
    {
        public static OfflineAudioService Current = new OfflineAudioService();
        public static bool IsOnline { get { return false; } }
        public OfflineAudiobook Book;
        public Dictionary<string, StorageFile> Files = new Dictionary<string, StorageFile>();
        public Task InitializeAsync() { return Task.CompletedTask; }
        public OfflineAudiobook FindBook(string content) { return Book; }
        public Task<OfflineAudiobook> GetBookAsync(string content, string title = null, string cover = null, CancellationToken cancellationToken = default(CancellationToken)) { return Task.FromResult(Book); }
        public Task<StorageFile> GetLocalFileAsync(string content, string episode) { StorageFile file; Files.TryGetValue(episode, out file); return Task.FromResult(file); }
        public Task RememberAsync(string content, string title, string cover, IList<AudiobookPlaylistEpisode> chapters) { throw new Exception("Offline playback attempted metadata refresh."); }
    }

    public sealed class PlaybackProgressStore
    {
        private readonly Dictionary<string, PlaybackProgressRecord> _records = new Dictionary<string, PlaybackProgressRecord>();
        public void Save(PlaybackProgressRecord record) { lock (_records) _records[record.ContentUuid] = record; }
        public PlaybackProgressRecord Load(string content) { lock (_records) { PlaybackProgressRecord record; _records.TryGetValue(content, out record); return record; } }
    }
}

namespace Fidibo_UWP.Services.Auth
{
    public sealed class AuthService
    {
        public static AuthService Current = new AuthService();
        public Fidibo_UWP.Models.Session.UserSession CurrentSession = new Fidibo_UWP.Models.Session.UserSession { UserUuid = "offline-check-account" };
    }
}
