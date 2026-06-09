using System;
using Android.Graphics;
using OpenCvSharp;

namespace driver_assistance.Services
{
    public static class SharpCVConverter
    {
        /// <summary>
        /// High-performance conversion engine using unmanaged pixel pointers to bypass GC overhead.
        /// </summary>
        public static Mat AndroidBitmapToMat(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;

            // 1. Create empty unmanaged structural framework matrix matching pixel shapes (RGBA_8888)
            Mat rgbaMat = new Mat(height, width, MatType.CV_8UC4);

            // 2. Lock native Android Bitmap memory address blocks
            IntPtr pixelPointer = bitmap.LockPixels();
            try
            {
                long totalBytes = width * height * 4; // 4 Bytes per pixel layout
                unsafe
                {
                    // 3. Direct high-speed memory block copy without creating heavy C# managed structures
                    Buffer.MemoryCopy(
                        (void*)pixelPointer,
                        (void*)rgbaMat.Data,
                        totalBytes,
                        totalBytes
                    );
                }
            }
            finally
            {
                // 4. Critical step: Always unpin native assets to prevent memory leaks
                bitmap.UnlockPixels();
            }

            // 5. Convert layout from standard Android RGBA color-space to target OpenCV BGR configuration
            Mat bgrMat = new Mat();
            Cv2.CvtColor(rgbaMat, bgrMat, ColorConversionCodes.RGBA2BGR);

            rgbaMat.Dispose();
            return bgrMat;
        }
    }
}
