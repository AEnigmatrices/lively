using System;

namespace Lively.Core.Suspend;

public partial class Playback
{
    public IDisposable DeferPlayback() => monitorLifetime.Defer(PlayWallpapers);
}
