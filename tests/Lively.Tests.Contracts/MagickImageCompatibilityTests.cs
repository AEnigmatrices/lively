using ImageMagick;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

// Small synthetic buffers only; no user image, screen capture, external
// delegate, desktop application or ONNX model is involved.
[TestClass]
public sealed class MagickImageCompatibilityTests
{
    [TestMethod]
    public void SyntheticBitmapToJpegRoundTrip()
    {
        using var original = new MagickImage(MagickColor.FromRgb(64, 128, 192), 16, 8);
        using var bitmap = new MemoryStream();
        original.Write(bitmap, MagickFormat.Bmp);
        bitmap.Position = 0;
        using var decoded = new MagickImage();
        decoded.Read(bitmap);
        Assert.AreEqual(16u, decoded.Width);
        Assert.AreEqual(8u, decoded.Height);
        using var jpeg = new MemoryStream();
        decoded.Write(jpeg, MagickFormat.Jpeg);
        jpeg.Position = 0;
        using var roundTrip = new MagickImage();
        roundTrip.Read(jpeg);
        Assert.AreEqual(MagickFormat.Jpeg, roundTrip.Format);
        Assert.AreEqual(16u, roundTrip.Width);
        Assert.AreEqual(8u, roundTrip.Height);
    }

    [TestMethod]
    public void SyntheticGifQuantizationOptimizationAndResize()
    {
        var temp = Directory.CreateTempSubdirectory("magick-gif-contract-");
        try
        {
            var file = Path.Combine(temp.FullName, "animation.gif");
            using (var frames = new MagickImageCollection())
            {
                frames.Add(new MagickImage(MagickColor.FromRgb(255, 0, 0), 16, 8));
                frames.Add(new MagickImage(MagickColor.FromRgb(0, 0, 255), 16, 8));
                frames[0].AnimationDelay = 5;
                frames[1].AnimationDelay = 5;
                frames.Quantize(new QuantizeSettings { Colors = 256 });
                frames.Optimize();
                frames.Write(file);
            }
            using var decoded = new MagickImageCollection(file);
            Assert.AreEqual(2, decoded.Count);
            decoded.Coalesce();
            foreach (var frame in decoded)
            {
                frame.Resize(8u, 4u);
                Assert.AreEqual(8u, frame.Width);
                Assert.AreEqual(4u, frame.Height);
                Assert.AreEqual(5u, frame.AnimationDelay);
            }
        }
        finally { temp.Delete(true); }
    }

    [TestMethod]
    public void SyntheticQ8PixelAccessAndGeometryResize()
    {
        Assert.AreEqual(255, (int)Quantum.Max);
        using var image = new MagickImage(MagickColor.FromRgb(0, 0, 0), 2, 2);
        using (var pixels = image.GetPixels())
        {
            pixels.SetPixel(0, 0, new byte[] { 64, 128, 192 });
            var color = pixels.GetPixel(0, 0).ToColor();
            Assert.IsNotNull(color);
            Assert.AreEqual((byte)64, color.R);
            Assert.AreEqual((byte)128, color.G);
            Assert.AreEqual((byte)192, color.B);
        }
        image.Resize(new MagickGeometry(4u, 6u) { IgnoreAspectRatio = true });
        Assert.AreEqual(4u, image.Width);
        Assert.AreEqual(6u, image.Height);
    }
}
