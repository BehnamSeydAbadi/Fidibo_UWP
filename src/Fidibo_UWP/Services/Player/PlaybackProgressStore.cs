using System;
using System.Diagnostics;
using Fidibo_UWP.Models.Playback;
using Windows.Storage;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>
    /// Stores audiobook playback positions in local app settings
    /// so progress survives Stop and app restarts.
    /// </summary>
    public sealed class PlaybackProgressStore
    {
        private const string ContainerName = "FidiboPlaybackProgress";
        private const string KeyEpisodeUuid = "EpisodeUuid";
        private const string KeyTitle = "Title";
        private const string KeyPositionSeconds = "PositionSeconds";
        private const string KeyUpdatedUtcTicks = "UpdatedUtcTicks";

        private readonly ApplicationDataContainer _root;

        public PlaybackProgressStore()
        {
            _root = ApplicationData.Current.LocalSettings
                .CreateContainer(ContainerName, ApplicationDataCreateDisposition.Always);
        }

        public void Save(PlaybackProgressRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.ContentUuid))
            {
                return;
            }

            if (record.PositionSeconds < 0)
            {
                record.PositionSeconds = 0;
            }

            var container = _root.CreateContainer(
                NormalizeKey(record.ContentUuid, record.AccountKey),
                ApplicationDataCreateDisposition.Always);

            container.Values[KeyEpisodeUuid] = record.EpisodeUuid ?? string.Empty;
            container.Values[KeyTitle] = record.Title ?? string.Empty;
            container.Values[KeyPositionSeconds] = record.PositionSeconds;
            container.Values[KeyUpdatedUtcTicks] = record.UpdatedUtcTicks > 0
                ? record.UpdatedUtcTicks
                : DateTime.UtcNow.Ticks;

            Log("Saved progress content=" + record.ContentUuid
                + " episode=" + record.EpisodeUuid
                + " positionSeconds=" + record.PositionSeconds.ToString("0.###"));
        }

        public PlaybackProgressRecord Load(string contentUuid)
        {
            if (string.IsNullOrWhiteSpace(contentUuid))
            {
                return null;
            }

            ApplicationDataContainer container;
            if (!_root.Containers.TryGetValue(NormalizeKey(contentUuid), out container))
            {
                return null;
            }

            object positionValue;
            if (!container.Values.TryGetValue(KeyPositionSeconds, out positionValue) || positionValue == null)
            {
                return null;
            }

            double positionSeconds;
            try
            {
                positionSeconds = Convert.ToDouble(positionValue);
            }
            catch
            {
                return null;
            }

            object episodeValue;
            container.Values.TryGetValue(KeyEpisodeUuid, out episodeValue);

            object titleValue;
            container.Values.TryGetValue(KeyTitle, out titleValue);

            object ticksValue;
            long ticks = 0;
            if (container.Values.TryGetValue(KeyUpdatedUtcTicks, out ticksValue) && ticksValue != null)
            {
                try
                {
                    ticks = Convert.ToInt64(ticksValue);
                }
                catch
                {
                    ticks = 0;
                }
            }

            return new PlaybackProgressRecord
            {
                ContentUuid = contentUuid,
                EpisodeUuid = episodeValue as string,
                Title = titleValue as string,
                PositionSeconds = positionSeconds,
                UpdatedUtcTicks = ticks
            };
        }

        public void Clear(string contentUuid)
        {
            if (string.IsNullOrWhiteSpace(contentUuid))
            {
                return;
            }

            var key = NormalizeKey(contentUuid);
            if (_root.Containers.ContainsKey(key))
            {
                _root.DeleteContainer(key);
                Log("Cleared progress for content=" + contentUuid);
            }
        }

        private static string NormalizeKey(string contentUuid, string accountKey = null)
        {
            if (string.IsNullOrEmpty(accountKey))
            {
                var session = Auth.AuthService.Current.CurrentSession;
                accountKey = OfflineAudioStore.AccountKey(session == null ? null : session.UserUuid);
            }
            return accountKey
                + "_" + contentUuid.Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void Log(string message)
        {
            Debug.WriteLine("[PlaybackProgressStore] " + message);
        }
    }
}
