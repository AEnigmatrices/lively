using Lively.Models.Services;
using NPSMLib;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace Lively.Common.Services
{
    public class NpsmNowPlayingService : INowPlayingService
    {
        public event EventHandler<NowPlayingEventArgs> NowPlayingTrackChanged;

        private static readonly bool isWindows11_OrGreater = Environment.OSVersion.Version.Build >= 22000;
        private readonly NowPlayingSessionManager manager = new NowPlayingSessionManager();
        private readonly NowPlayingSubscription<MediaPlaybackDataSource> subscription;
        private volatile NowPlayingEventArgs model;

        public NpsmNowPlayingService()
        {
            subscription = new NowPlayingSubscription<MediaPlaybackDataSource>(
                () => manager.SessionListChanged += SessionListChanged,
                () => manager.SessionListChanged -= SessionListChanged,
                () => manager.CurrentSession?.ActivateMediaPlaybackDataSource(),
                source => source.MediaPlaybackDataChanged += MediaPlaybackDataChanged,
                source => source.MediaPlaybackDataChanged -= MediaPlaybackDataChanged);
        }

        public NowPlayingEventArgs CurrentTrack => model;

        public void Start()
        {
            try
            {
                if (subscription.Start())
                    SessionListChanged(null, null);
            }
            catch (Exception error) { Debug.WriteLine(error); }
        }

        public void Stop()
        {
            try { subscription.Stop(); }
            catch (Exception error) { Debug.WriteLine(error); }
        }

        private void SessionListChanged(object sender, NowPlayingSessionManagerEventArgs e)
        {
            PublishUpdate(update => subscription.Refresh(update));
        }

        private void MediaPlaybackDataChanged(object sender, MediaPlaybackDataChangedArgs e)
        {
            if (sender is MediaPlaybackDataSource source)
                PublishUpdate(update => subscription.Read(source, (item, revision) => update(item, revision)));
        }

        private void PublishUpdate(Action<Action<MediaPlaybackDataSource, long>> read)
        {
            try
            {
                bool changed = false;
                long version = 0;
                NowPlayingEventArgs snapshot = null;
                read((source, revision) =>
                {
                    changed = UpdateMedia(source);
                    version = revision;
                    snapshot = model;
                });

                // Do not hold the subscription gate while a consumer invokes
                // the UI. Stop/switch can still race an already admitted event.
                if (changed && subscription.IsCurrent(version))
                    NowPlayingTrackChanged?.Invoke(this, snapshot);
            }
            catch (Exception error) { Debug.WriteLine(error); }
        }

        private bool UpdateMedia(MediaPlaybackDataSource source)
        {
            if (source == null)
            {
                model = null;
                return true;
            }

            var media = source.GetMediaObjectInfo();
            var mediaPlaybackInfo = source.GetMediaPlaybackInfo();
            using var thumbnail = source.GetThumbnailStream();
            var thumbnailString = thumbnail is null ? null : CreateThumbnail(thumbnail);

            switch (mediaPlaybackInfo.PlaybackState)
            {
                case MediaPlaybackState.Playing:
                case MediaPlaybackState.Changing:
                case MediaPlaybackState.Opened:
                case MediaPlaybackState.Paused:
                    if (string.IsNullOrEmpty(media.Title))
                        break;

                    if (model is null
                        || media.Title != model.Title || media.Artist != model.Artist
                        || model.Thumbnail is null && thumbnailString != null
                        || model.Thumbnail != null && thumbnailString != null && !thumbnailString.Equals(model.Thumbnail))
                    {
                        model = new NowPlayingEventArgs
                        {
                            AlbumArtist = media.AlbumArtist,
                            AlbumTitle = media.AlbumTitle,
                            AlbumTrackCount = (int)media.AlbumTrackCount,
                            Artist = media.Artist,
                            Genres = media.Genres?.ToList(),
                            PlaybackType = MediaPlaybackDataSource.MediaSchemaToMediaPlaybackMode(media.MediaClassPrimaryID).ToString(),
                            Subtitle = media.Subtitle,
                            Thumbnail = thumbnailString,
                            Title = media.Title,
                            TrackNumber = (int)media.TrackNumber
                        };
                        return true;
                    }
                    break;
                case MediaPlaybackState.Closed:
                case MediaPlaybackState.Stopped:
                case MediaPlaybackState.Unknown:
                    break;
            }
            return false;
        }

        private static string CreateThumbnail(Stream stream)
        {
            using var ms = new MemoryStream();
            ms.Seek(0, SeekOrigin.Begin);
            stream.CopyTo(ms);
            if (!isWindows11_OrGreater)
            {
                //In Win10 there is transparent borders for some apps
                using var bmp = new Bitmap(ms);
                if (IsPixelAlpha(bmp, 0, 0))
                    return CropImage(bmp, 34, 1, 233, 233);
            }
            var array = ms.ToArray();
            return Convert.ToBase64String(array);
        }

        private static string CropImage(Bitmap bmp, int x, int y, int width, int height)
        {
            var rect = new Rectangle(x, y, width, height);

            using var croppedBitmap = new Bitmap(rect.Width, rect.Height, bmp.PixelFormat);

            using var gfx = Graphics.FromImage(croppedBitmap);
            gfx.DrawImage(bmp, 0, 0, rect, GraphicsUnit.Pixel);

            using var ms = new MemoryStream();
            croppedBitmap.Save(ms, ImageFormat.Png);
            byte[] byteImage = ms.ToArray();
            return Convert.ToBase64String(byteImage);
        }

        private static bool IsPixelAlpha(Bitmap bmp, int x, int y) => bmp.GetPixel(x, y).A == 0;
    }
}
