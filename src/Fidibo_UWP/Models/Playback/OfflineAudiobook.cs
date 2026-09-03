using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Fidibo_UWP.Models.Playback
{
    [DataContract]
    public sealed class OfflineCatalog
    {
        [DataMember] public int Version { get; set; } = 1;
        [DataMember] public List<OfflineAudiobook> Books { get; set; } = new List<OfflineAudiobook>();
    }

    [DataContract]
    public sealed class OfflineAudiobook
    {
        [DataMember] public string ContentUuid { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public string CoverUrl { get; set; }
        [DataMember] public List<AudiobookPlaylistEpisode> Chapters { get; set; } = new List<AudiobookPlaylistEpisode>();
        [DataMember] public List<ChapterDownload> Downloads { get; set; } = new List<ChapterDownload>();
        // Recomputed from the app-private folder; never trust a persisted absolute path.
        public string CoverPath { get; set; }
    }

    public enum ChapterDownloadState
    {
        NotDownloaded, Queued, Downloading, Paused, WaitingForNetwork, Validating, Downloaded, Failed
    }

    [DataContract]
    public sealed class ChapterDownload
    {
        [DataMember] public string EpisodeUuid { get; set; }
        [DataMember] public ChapterDownloadState State { get; set; }
        [DataMember] public string OperationId { get; set; }
        [DataMember] public string PartialFileName { get; set; }
        [DataMember] public ulong BytesReceived { get; set; }
        [DataMember] public ulong TotalBytes { get; set; }
        [DataMember] public string Error { get; set; }
        [DataMember] public bool TransferCompleted { get; set; }
        [DataMember] public string FailureStage { get; set; }
        [DataMember] public string ErrorCode { get; set; }
    }
}
