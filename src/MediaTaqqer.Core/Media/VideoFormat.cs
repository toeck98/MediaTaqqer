namespace MediaTaqqer.Core.Media;

public static class VideoFormat
{
    /// <summary>Übliche Stufe zur Bildgröße. Kinofilme im Breitformat haben weniger Zeilen, 1920×800 ist trotzdem 1080p.</summary>
    public static int GetResolution(int width, int height)
    {
        if (width > 2000 || height > 1200) return 2160;
        if (width > 1300 || height > 740) return 1080;
        if (width > 1050 || height > 580) return 720;
        return height > 490 ? 576 : 480;
    }
}
