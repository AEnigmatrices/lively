using Lively.Common.Extensions;
using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers.Files;
using Lively.Common.Helpers.Shell;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;

namespace Lively.Common.Factories
{
    public class WallpaperLibraryFactory : IWallpaperLibraryFactory
    {
        public LivelyInfoModel GetMetadata(string folderPath) =>
            WallpaperMetadataPolicy.Read(folderPath);

        public LibraryModel CreateFromDirectory(string folderPath)
        {
            folderPath = ArchivePathPolicy.GetRoot(folderPath);
            var metadata = GetMetadata(folderPath);
            if (!metadata.IsAbsolutePath || WallpaperMetadataPolicy.IsInstalledEntry(folderPath))
                WallpaperMetadataPolicy.ValidatePortable(folderPath, metadata, false);
            else
                WallpaperMetadataPolicy.ValidateTypeAndSource(metadata);
            var result = new LibraryModel
            {
                LivelyInfo = metadata,
                LivelyInfoFolderPath = folderPath,
                LivelyInfoLocalizationPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, "LivelyInfo.loc.json", false),
                LivelyPropertyLocalizationPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, "LivelyProperties.loc.json", false),
                IsSubscribed = !string.IsNullOrEmpty(metadata.Id),
                Title = metadata.Title,
                Desc = metadata.Desc,
                Author = metadata.Author
            };
            if (metadata.IsAbsolutePath)
            {
                //Full filepath is stored in Livelyinfo.json metadata file.
                result.FilePath = metadata.Type.IsOnlineWallpaper() ? metadata.FileName :
                    WallpaperMetadataPolicy.ResolveExternalFile(metadata.FileName);
                // Historical absolute thumbnail/preview strings are reduced
                // to their leaf name; they never resolve outside this entry.
                result.PreviewClipPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, Path.GetFileName(metadata.Preview), false);
                result.ThumbnailPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, Path.GetFileName(metadata.Thumbnail), false);
                if (!metadata.Type.IsOnlineWallpaper())
                    result.LivelyPropertyPath = WallpaperMetadataPolicy.ResolveLocalFile(
                        Path.GetDirectoryName(result.FilePath), "LivelyProperties.json", false);
            }
            else
            {
                //Only relative path is stored, this will be inside the appdata folder
                if (metadata.Type.IsOnlineWallpaper())
                    result.FilePath = metadata.FileName;
                else
                {
                    result.FilePath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, metadata.FileName, true);
                    result.LivelyPropertyPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, "LivelyProperties.json", false);
                }
                result.PreviewClipPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, metadata.Preview, false);
                result.ThumbnailPath = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, metadata.Thumbnail, false);
            }

            //Verify
            result.ThumbnailPath = File.Exists(result.ThumbnailPath) ? result.ThumbnailPath : null;
            result.PreviewClipPath = File.Exists(result.PreviewClipPath) ? result.PreviewClipPath : null;
            //Use preview if available
            result.ImagePath = result.PreviewClipPath ?? result.ThumbnailPath;
            //Default video player property, otherwise verify if wallpaper is customisable
            if (metadata.Type.IsMediaWallpaper())
            {
                result.LivelyPropertyPath = File.Exists(result.LivelyPropertyPath) ?
                    result.LivelyPropertyPath : Path.Combine(Constants.CommonPaths.TempVideoDir, "LivelyProperties.json");

                result.LivelyPropertyLocalizationPath = File.Exists(result.LivelyPropertyLocalizationPath) ?
                    result.LivelyPropertyLocalizationPath : Path.Combine(Constants.CommonPaths.TempVideoDir, "LivelyProperties.loc.json");
            }
            else
                result.LivelyPropertyPath = File.Exists(result.LivelyPropertyPath) ? result.LivelyPropertyPath : null;

            return result;
        }

        public LibraryModel CreateFromMetadata(LivelyInfoModel metadata)
        {
            return new LibraryModel()
            {
                LivelyInfo = metadata,
                Title = metadata.Title,
                Desc = metadata.Desc,
                Author = metadata.Author,
                ImagePath = File.Exists(metadata.Preview) ? metadata.Preview : metadata.Thumbnail,
            };
        }

        public LivelyInfoModel CreateWallpaperPackage(string filePath, string destDirectory, WallpaperType type, string arguments = null)
        {
            if (type.IsDirectoryProject())
            {
                var folderPath = Path.GetDirectoryName(filePath);
                var metadaPath = Path.Combine(folderPath, "LivelyInfo.json");
                if (File.Exists(metadaPath))
                    throw new InvalidOperationException("A LivelyInfo.json file was found in this project folder.\n" +
                        "It looks like this project is already packaged.\n" +
                        "To create a new project, please remove the existing LivelyInfo.json first.");
            }

            var metadata = new LivelyInfoModel()
            {
                Title = type.IsOnlineWallpaper() ? 
                    LinkUtil.GetLastSegmentUrl(filePath) : Path.GetFileNameWithoutExtension(filePath),
                Type = type,
                IsAbsolutePath = true,
                FileName = filePath,
                Contact = type.IsOnlineWallpaper() ? filePath : string.Empty,
                Preview = string.Empty,
                Thumbnail = string.Empty,
                Arguments = arguments,
            };

            ArchivePathPolicy.CreateDirectory(destDirectory);
            WallpaperFileTransfer.WriteMetadata(destDirectory, metadata, false);
            return metadata;
        }

        public async Task<LivelyInfoModel> CreateMediaWallpaperPackageAsync(string filePath, string destDirectory, bool copyFileToDest)
        {
            var fileType = FileTypes.GetFileType(filePath);
            if (!fileType.IsMediaWallpaper() || fileType.IsOnlineWallpaper())
                return null;

            var title = Path.GetFileNameWithoutExtension(filePath);
            ArchivePathPolicy.CreateDirectory(destDirectory);
            filePath = WallpaperMetadataPolicy.ResolveExternalFile(filePath);
            var thumbnailPath = WallpaperFileTransfer.NewAssetPath(destDirectory, ".jpg");
            var metadata = new LivelyInfoModel()
            {
                Title = title,
                Type = fileType,
                IsAbsolutePath = true,
                FileName = filePath,
                Contact = string.Empty,
                Preview = string.Empty,
                Thumbnail = thumbnailPath,
                Arguments = string.Empty,
            };

            // Create thumbnail using a new file, not a pre-existing path.
            using var thumbnail = ThumbnailUtil.GetThumbnail(filePath, 512, 512, ThumbnailUtil.ThumbnailOptions.None);
            using (var output = new FileStream(thumbnailPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                thumbnail.Save(output, ImageFormat.Jpeg);
            WallpaperFileTransfer.WriteMetadata(destDirectory, metadata, false);

            if (copyFileToDest)
                await ConvertAbsoluteToRelativePathAsync(metadata, destDirectory);

            return metadata;
        }

        public async Task ConvertAbsoluteToRelativePathAsync(LivelyInfoModel metadata, string folderPath)
        {
            if (!metadata.IsAbsolutePath)
                return;

            folderPath = ArchivePathPolicy.GetRoot(folderPath);
            WallpaperMetadataPolicy.ValidateTypeAndSource(metadata);
            if (!WallpaperMetadataPolicy.IsOnline(metadata.Type))
                WallpaperMetadataPolicy.ResolveExternalFile(metadata.FileName);
            switch (metadata.Type)
            {
                case WallpaperType.video:
                case WallpaperType.gif:
                case WallpaperType.picture:
                    {
                        // Copy media file to destination.
                        var sourcePath = metadata.FileName;
                        await Task.Run(() => WallpaperFileTransfer.CopySingleFile(sourcePath, folderPath));
                        // Change fullpath to relative.
                        metadata.FileName = Path.GetFileName(sourcePath);
                    }
                    break;
                case WallpaperType.unityaudio:
                case WallpaperType.app:
                case WallpaperType.web:
                case WallpaperType.webaudio:
                case WallpaperType.bizhawk:
                case WallpaperType.unity:
                case WallpaperType.godot:
                    {
                        // Copy the entire directory containing the file.
                        var sourceDir = Path.GetDirectoryName(metadata.FileName);
                        await Task.Run(() => WallpaperFileTransfer.CopyProject(sourceDir, folderPath));
                        // Change fullpath to relative.
                        metadata.FileName = Path.GetFileName(metadata.FileName);
                    }
                    break;
                case WallpaperType.url:
                case WallpaperType.videostream:
                    {
                        // Nothing to do
                    }
                    break;
            }

            // Change fullpath to relative.
            var thumbnail = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, Path.GetFileName(metadata.Thumbnail), false);
            var preview = WallpaperMetadataPolicy.ResolveLocalFile(folderPath, Path.GetFileName(metadata.Preview), false);
            metadata.Thumbnail = File.Exists(thumbnail) ? Path.GetFileName(thumbnail) : null;
            metadata.Preview = File.Exists(preview) ? Path.GetFileName(preview) : null;
            metadata.IsAbsolutePath = false;

            // Update wallpaper metadata file.
            WallpaperFileTransfer.WriteMetadata(folderPath, metadata, true);
        }
    }
}