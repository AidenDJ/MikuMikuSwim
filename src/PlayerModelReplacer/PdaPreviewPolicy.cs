namespace MikuPlayerReplacer
{
    internal static class PdaPreviewPolicy
    {
        public static bool Show(bool built,bool lastFrame){return built||lastFrame;}
        public static bool Render(bool built,bool pending){return built&&!pending;}
    }
}
