using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace StreakUp.App.Controls;

/// <summary>Turns the signed-in account's photo bytes into an image for a PersonPicture.</summary>
public static class ProfilePhoto
{
    public static BitmapImage Load(byte[] bytes)
    {
        var image = new BitmapImage();
        _ = DecodeAsync(image, bytes);
        return image;
    }

    // The stream must outlive the decode: disposing it while SetSourceAsync is still reading ends the process.
    private static async Task DecodeAsync(BitmapImage image, byte[] bytes)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            await image.SetSourceAsync(stream);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // Not a usable image; the PersonPicture falls back to initials.
        }
    }
}
