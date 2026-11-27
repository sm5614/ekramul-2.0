using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace MinimalistVideoPlayer.Helpers;

public static class ImageSaver
{
    /// <summary>Saves the captured PNG to the chosen destination, converting to JPEG when the name ends in .jpg/.jpeg.</summary>
    public static void Save(string sourcePng, string destination)
    {
        string ext = Path.GetExtension(destination).ToLowerInvariant();
        if (ext == ".jpg" || ext == ".jpeg")
        {
            var decoder = BitmapDecoder.Create(new Uri(sourcePng), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(decoder.Frames[0]);
            using var fs = new FileStream(destination, FileMode.Create, FileAccess.Write);
            encoder.Save(fs);
        }
        else
        {
            File.Copy(sourcePng, destination, true);
        }
    }
}
