using OpenCvSharp;

namespace driver_assistance.Services
{
    public class LaneDetection
    {
        public Mat ProcessFrame(Mat frame)
        {
            Mat outputFrame = frame.Clone();

            int frameH = outputFrame.Height;
            int frameW = outputFrame.Width;

            // Focus ONLY on the bottom half of the image (the road)
            OpenCvSharp.Rect roiRect = new OpenCvSharp.Rect(0, frameH / 4, frameW, frameH - frameH / 4);

            using (Mat roiFrame = new Mat(outputFrame, roiRect))
            using (Mat gray = new Mat())
            using (Mat blurred = new Mat())
            using (Mat edges = new Mat())
            {
                // Example placeholder algorithm structure:
                // 1. Convert to Gray
                Cv2.CvtColor(roiFrame, gray, ColorConversionCodes.BGR2GRAY);

                // 2. Reduce camera noise
                Cv2.GaussianBlur(gray, blurred, new OpenCvSharp.Size(5, 5), 0);

                // 3. Edge analysis
                Cv2.Canny(blurred, edges, 50, 150);

                //4. Hough Lines can go right here...
                LineSegmentPoint[] lines = Cv2.HoughLinesP(edges, 1, Cv2.PI / 180, 50, 50, 10);
                if(lines!= null)
                {
                    foreach (var l in lines)
                    {
                        Cv2.Line(roiFrame, l.P1, l.P2, Scalar.Red, 3);
                    }
                }
            }
            return outputFrame;
        }
        
    }
        
}
       // =========================================================

       
     
