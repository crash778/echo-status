namespace DiscordLyricsStatus
{
    internal static class AppBuildVariant
    {
#if ECHO_DEV_BUILD
        public const bool IsDevBuild = true;
        public const string ChannelLabel = "DEV";
#else
        public const bool IsDevBuild = false;
        public const string ChannelLabel = "STABLE";
#endif
    }
}
