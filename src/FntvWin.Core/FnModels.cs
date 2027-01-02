using System.Text.Json;
using System.Text.Json.Serialization;

namespace FntvWin.Core;

public sealed class FnResponse<T>
{
    public int Code { get; set; }
    public string Msg { get; set; } = "";
    public T? Data { get; set; }
    [JsonIgnore] public bool IsSuccess => Code == 0;
}

public sealed class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string AppName { get; set; } = "trimemedia-web";
}

public sealed class LoginData
{
    public string Token { get; set; } = "";
}

public sealed class MediaDb
{
    public string Guid { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string? Poster { get; set; }
    public List<string>? Posters { get; set; }
    public bool AccessError { get; set; }
    public int ViewType { get; set; }
}

public sealed class MediaStreamInfo
{
    public List<string>? Resolutions { get; set; }
    public List<string>? AudioType { get; set; }
    public List<string>? ColorRangeType { get; set; }
}

public sealed class MediaItem
{
    public string Guid { get; set; } = "";
    public string Title { get; set; } = "";
    public string Type { get; set; } = "";
    public string? Lan { get; set; }
    public string? TvTitle { get; set; }
    public string? OriginalTitle { get; set; }
    public string? ParentGuid { get; set; }
    public string? ParentTitle { get; set; }
    public string? AncestorGuid { get; set; }
    public string? AncestorName { get; set; }
    public string? AncestorCategory { get; set; }
    public string? Poster { get; set; }
    /// <summary>注意：item 接口里 posters 是单个路径字符串（与 mediadb 的数组不同）。</summary>
    public string? Posters { get; set; }
    public string? Backdrops { get; set; }
    public string? StillPath { get; set; }
    public string? Logos { get; set; }
    public string? Overview { get; set; }
    public string? ReleaseDate { get; set; }
    public string? AirDate { get; set; }
    public string? VoteAverage { get; set; }
    public string? ImdbId { get; set; }
    public string? TrimId { get; set; }
    public string? FileName { get; set; }
    public int Runtime { get; set; }
    public long Duration { get; set; }
    public long Ts { get; set; }
    public int Watched { get; set; }
    public long WatchedTs { get; set; }
    public int IsFavorite { get; set; }
    public int CanPlay { get; set; }
    public string? PlayError { get; set; }
    public MediaStreamInfo? MediaStream { get; set; }
    public int SeasonNumber { get; set; }
    public int EpisodeNumber { get; set; }
    public int NumberOfSeasons { get; set; }
    public int NumberOfEpisodes { get; set; }
    public int LocalNumberOfSeasons { get; set; }
    public int LocalNumberOfEpisodes { get; set; }
    public string? SingleChildGuid { get; set; }
    public List<int>? Genres { get; set; }
}

public sealed class ItemListRequest
{
    public string AncestorGuid { get; set; } = "";
    public int ExcludeGroupedVideo { get; set; } = 1;
    public string SortType { get; set; } = "DESC";
    public string SortColumn { get; set; } = "release_date";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 30;
    /// <summary>服务端标签过滤：tags.type（如 ["TV"] 只返回剧集；["Movie"] 只返回电影）。</summary>
    public ItemTags? Tags { get; set; }
}

public sealed class ItemTags
{
    public List<string> Type { get; set; } = new();
}

public sealed class ItemListData
{
    public string? MdbName { get; set; }
    public string? MdbCategory { get; set; }
    public string? TopDir { get; set; }
    public string? Dir { get; set; }
    public int Total { get; set; }
    public List<MediaItem> List { get; set; } = new();
}

public sealed class PlayInfoData
{
    public string Guid { get; set; } = "";
    public string ParentGuid { get; set; } = "";
    public string GrandGuid { get; set; } = "";
    public string MediaGuid { get; set; } = "";
    public string VideoGuid { get; set; } = "";
    public string AudioGuid { get; set; } = "";
    public string SubtitleGuid { get; set; } = "";
    public string Type { get; set; } = "";
    public long Ts { get; set; }
    public MediaItem? Item { get; set; }
    public JsonElement? PlayConfig { get; set; }
    public int DirectLinkAudioIndex { get; set; }
}

public sealed class StreamRequestHeader
{
    [JsonPropertyName("User-Agent")]
    public List<string>? UserAgent { get; set; }
}

public sealed class StreamRequest
{
    public string MediaGuid { get; set; } = "";
    public string Ip { get; set; } = "";
    public StreamRequestHeader Header { get; set; } = new();
    public int Level { get; set; } = 1;
}

public sealed class StreamHeaderInfo
{
    [JsonPropertyName("User-Agent")]
    public List<string>? UserAgent { get; set; }
    [JsonPropertyName("Cookie")]
    public List<string>? Cookie { get; set; }
}

public sealed class FileStreamInfo
{
    public string Guid { get; set; } = "";
    public string? Path { get; set; }
    public string? FileName { get; set; }
    public long Size { get; set; }
    public int Type { get; set; }
    public int CanPlay { get; set; }
    public string? PlayError { get; set; }
}

public sealed class VideoStreamInfo
{
    public string MediaGuid { get; set; } = "";
    public string Guid { get; set; } = "";
    public string? Title { get; set; }
    public string? ResolutionType { get; set; }
    public string? ColorRangeType { get; set; }
    public string? CodecName { get; set; }
    public string? CodecType { get; set; }
    public string? Profile { get; set; }
    public string? PixFmt { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int BitDepth { get; set; }
    public int? BitDepthRaw { get; set; }
    public long Duration { get; set; }
    public long Bps { get; set; }
    public int Index { get; set; }
    public double FrameRate { get; set; }
}

public sealed class AudioStreamInfo
{
    public string MediaGuid { get; set; } = "";
    public string Guid { get; set; } = "";
    public string? Title { get; set; }
    public string? CodecName { get; set; }
    public string? AudioType { get; set; }
    public string? Language { get; set; }
    public int Channels { get; set; }
    public string? ChannelLayout { get; set; }
    public int IsDefault { get; set; }
    public int Index { get; set; }
    public long Bps { get; set; }
}

public sealed class SubtitleStreamInfo
{
    public string MediaGuid { get; set; } = "";
    public string Guid { get; set; } = "";
    public string? Title { get; set; }
    public string? CodecName { get; set; }
    public string? Language { get; set; }
    public string? Format { get; set; }
    public int Index { get; set; }
    public int IsDefault { get; set; }
    public int IsExternal { get; set; }
    public int IsBitmap { get; set; }
}

public sealed class QualityInfo
{
    public long Bitrate { get; set; }
    public string? Resolution { get; set; }
    public bool Progressive { get; set; }
    public bool IsM3u8 { get; set; }
}

public sealed class DirectLinkQuality
{
    public long Bitrate { get; set; }
    public string? Resolution { get; set; }
    public bool Progressive { get; set; }
    public string Url { get; set; } = "";
    public bool IsM3u8 { get; set; }
    public long ExpiredAt { get; set; }
}

public sealed class CloudStorageInfo
{
    public bool Valid { get; set; }
    public bool Disabled { get; set; }
    public int CloudStorageType { get; set; }
    public string? CloudNickName { get; set; }
    public bool IsVip { get; set; }
}

public sealed class StreamResponseData
{
    public FileStreamInfo? FileStream { get; set; }
    public VideoStreamInfo? VideoStream { get; set; }
    public List<AudioStreamInfo> AudioStreams { get; set; } = new();
    public List<SubtitleStreamInfo> SubtitleStreams { get; set; } = new();
    public List<QualityInfo> Qualities { get; set; } = new();
    public CloudStorageInfo? CloudStorageInfo { get; set; }
    public StreamHeaderInfo? Header { get; set; }
    public List<DirectLinkQuality> DirectLinkQualities { get; set; } = new();
}

public sealed class StreamListVideo
{
    public string MediaGuid { get; set; } = "";
    public string Guid { get; set; } = "";
    public string? ResolutionType { get; set; }
    public string? ColorRangeType { get; set; }
    public string? CodecName { get; set; }
    public string? Title { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int BitDepth { get; set; }
    public long Bps { get; set; }
}

public sealed class StreamListData
{
    public List<FileStreamInfo> Files { get; set; } = new();
    public List<StreamListVideo> VideoStreams { get; set; } = new();
}

public sealed class PlayRecordRequest
{
    public string ItemGuid { get; set; } = "";
    public string MediaGuid { get; set; } = "";
    public string VideoGuid { get; set; } = "";
    public string AudioGuid { get; set; } = "";
    public string SubtitleGuid { get; set; } = "";
    public string PlayLink { get; set; } = "";
    public long Ts { get; set; }
    public long Duration { get; set; }
    public string? Resolution { get; set; }
    public long? Bitrate { get; set; }
    public double? PlaybackSpeed { get; set; }
}

public sealed class ContinueWatchingItem
{
    public string Guid { get; set; } = "";
    public string Title { get; set; } = "";
    public string? TvTitle { get; set; }
    public string Type { get; set; } = "";
    public string? Poster { get; set; }
    public string? ParentGuid { get; set; }
    public string? AncestorGuid { get; set; }
    public string? AncestorName { get; set; }
    public string? AncestorCategory { get; set; }
    public long Ts { get; set; }
    public long Duration { get; set; }
    public int Watched { get; set; }
    public int SeasonNumber { get; set; }
    public int EpisodeNumber { get; set; }
    public string? MediaGuid { get; set; }
    public string? VideoGuid { get; set; }
    public string? AudioGuid { get; set; }
    public string? SubtitleGuid { get; set; }
}

public sealed class ServerInfoData
{
    public string? Guid { get; set; }
    public string? Name { get; set; }
    public int GpuAcc { get; set; }
    public int CpuAllowDecoding { get; set; }
    public int DirectLinkEnable { get; set; }
    public int DirectLinkAllowedLevel { get; set; }
    public string? MediasrvCacheDir { get; set; }
}

public sealed class PlaySource
{
    public string Url { get; init; } = "";
    public List<string> HeaderFields { get; init; } = new();
    public bool IsCloudDirect { get; init; }
    public string MediaGuid { get; init; } = "";
}
