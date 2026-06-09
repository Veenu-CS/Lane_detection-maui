#pragma warning disable CA1416 // Suppress multi-platform compatibility warnings
using Microsoft.Maui.Controls;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using OpenCvSharp;
using Android.Media;
using Android.Graphics;

using driver_assistance.Services;

namespace driver_assistance
{
    public partial class MainPage : ContentPage
    {
        private FileResult? _chosenVideoMedia;
        private CancellationTokenSource? _cts;
        private LaneDetection _laneDetection = new LaneDetection();

        private bool _isPaused = false;
        private TaskCompletionSource<bool>? _pauseTcs;
        private bool _isProcessingActive = false;

        private long _durationMs = 0;
        private long _currentTimeMs = 0;
        private bool _isUserScrubbing = false;

        private int _totalFrames = 0;
        private double _videoFps = 30.0;
        private double _frameTimeStepMs = 33.333;

        private int _processedFrameCounter = 0;
        private int _nextTimelineFrameToDecode = 0;
        private bool _wasStoppedViaButton = false;

        public MainPage()
        {
            InitializeComponent();
        }

        // -------------------------PICK VIDEO-------------------------  
        private async void OnPickVideoClicked(object sender, EventArgs e)
        {
            try
            {
                var result = await MediaPicker.Default.PickVideoAsync();
                if (result != null)
                {
                    SelectedFileLabel.Text = $"Selected: {result.FileName}";
                    _chosenVideoMedia = result;

#if ANDROID
                    using (var retriever = new MediaMetadataRetriever())
                    {
                        retriever.SetDataSource(_chosenVideoMedia.FullPath);
                        string? durationStr = retriever.ExtractMetadata(MetadataKey.Duration);
                        _durationMs = long.TryParse(durationStr, out var res) ? res : 5000;

                        string frameCountStr = retriever.ExtractMetadata(MetadataKey.VideoFrameCount);
                        _totalFrames = int.TryParse(frameCountStr, out var total) ? total : 0;
                    }

#else
_durationMs = 5000; _totalFrames = 150;
#endif
                    if (_totalFrames <= 0) _totalFrames = (int)((_durationMs / 1000.0) * _videoFps);

                    _videoFps = 30.0;
                    _frameTimeStepMs = 1000.0 / _videoFps;

                    PlayheadSlider.Maximum = _durationMs;
                    PlayheadSlider.Value = 0;
                    PlayheadSlider.IsEnabled = true;

                    CurrentTimeLabel.Text = "00:00";
                    FrameCountLabel.Text = "Frame: 0";
                    TotalTimeLabel.Text = FormatTime(_durationMs);

                    StartButton.IsEnabled = true;
                    PauseButton.IsEnabled = false;
                    StopButton.IsEnabled = false;
                    CancelButton.IsEnabled = true;
                    StatusLabel.Text = "Ready to parse.";

                    _currentTimeMs = 0;
                    _processedFrameCounter = 0;
                    _nextTimelineFrameToDecode = 0;
                    _wasStoppedViaButton = false;
                }
            }
            catch (Exception ex) { await DisplayAlert("Selection Error", ex.Message, "OK"); }
        }

        // -------------------------START-------------------------  
        private async void OnStartExtractionClicked(object sender, EventArgs e)
        {
            if (_chosenVideoMedia == null || _isProcessingActive) return;

            if (!_wasStoppedViaButton && _nextTimelineFrameToDecode == 0)
            {
                _currentTimeMs = 0;
                PlayheadSlider.Value = 0;
                CurrentTimeLabel.Text = "00:00";
            }

            if (_wasStoppedViaButton)
            {
                _currentTimeMs = (long)PlayheadSlider.Value;
                _nextTimelineFrameToDecode = (int)(_currentTimeMs / _frameTimeStepMs);
                _wasStoppedViaButton = false;
            }

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _isPaused = false;
            _isProcessingActive = true;
            PauseButton.Text = "Pause";

            StartButton.IsEnabled = false; PickButton.IsEnabled = false;
            PauseButton.IsEnabled = true; StopButton.IsEnabled = true;
            CancelButton.IsEnabled = true; PlayheadSlider.IsEnabled = false;
            StatusLabel.Text = "Extracting loop running...";

            try
            {
                await Task.Run(async () =>
                {
                    int startTimelineFrame = _nextTimelineFrameToDecode;
                    if (startTimelineFrame >= _totalFrames) startTimelineFrame = 0;

                    Stopwatch fpsWatch = new Stopwatch();

#if ANDROID
                    using (var retriever = new MediaMetadataRetriever())
                    {
                        retriever.SetDataSource(_chosenVideoMedia.FullPath);

                        for (int currentTimelineFrame = startTimelineFrame; currentTimelineFrame < _totalFrames; currentTimelineFrame++)
                        {
                            if (token.IsCancellationRequested) break;
                            if (_isPaused)
                            {
                                _pauseTcs = new TaskCompletionSource<bool>();
                                await _pauseTcs.Task;
                                if (token.IsCancellationRequested) break;
                            }

                            fpsWatch.Restart();

                            using (Bitmap androidBitmap = retriever.GetFrameAtIndex(currentTimelineFrame))
                            {
                                if (androidBitmap != null && !token.IsCancellationRequested)
                                {
                                    using (Mat opencvFrame = SharpCVConverter.AndroidBitmapToMat(androidBitmap))
                                    {
                                        Mat processedFrame = _laneDetection.ProcessFrame(opencvFrame);

                                        // Encode processed matrix back directly into an image source stream  
                                        byte[] displayJpgBytes = processedFrame.ToBytes(".jpg");

                                        _nextTimelineFrameToDecode = currentTimelineFrame + 1;
                                        _processedFrameCounter++;
                                        int localFrameCounter = _processedFrameCounter;

                                        MainThread.BeginInvokeOnMainThread(() =>
                                        {
                                            if (!token.IsCancellationRequested)
                                            {
                                                FrameDisplay.Source = ImageSource.FromStream(() => new MemoryStream(displayJpgBytes));
                                                FrameCountLabel.Text = $"Frame: {localFrameCounter}";

                                                if (!_isUserScrubbing)
                                                {
                                                    _currentTimeMs = (long)(currentTimelineFrame * _frameTimeStepMs);
                                                    PlayheadSlider.Value = _currentTimeMs;
                                                    CurrentTimeLabel.Text = FormatTime(_currentTimeMs);
                                                }
                                            }
                                        });
                                    }
                                }
                            }


                            await Task.Delay(33); // Prevents UI micro-stuttering if CV calculations get intense  
                        }
                    }

#endif
                    await MainThread.InvokeOnMainThreadAsync(async () =>
                    {
                        if (token.IsCancellationRequested) StatusLabel.Text = "Stopped.";
                        else
                        {
                            StatusLabel.Text = "Finished Track!";
                            ResetPlaybackUI();
                            await DisplayAlert("Complete", "Reached final file track limit.", "OK");
                        }
                    });
                }, token);
            }
            catch (Exception ex)
            {
                await MainThread.InvokeOnMainThreadAsync(async () => { await DisplayAlert("Decoder Frame Failure", ex.Message, "OK"); StatusLabel.Text = "Error."; });
            }
            finally
            {
                _isProcessingActive = false;
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    PickButton.IsEnabled = true; StartButton.IsEnabled = true;
                    PauseButton.IsEnabled = false; StopButton.IsEnabled = false;
                    PauseButton.Text = "Pause"; _isPaused = false; PlayheadSlider.IsEnabled = true;
                    _cts?.Dispose(); _cts = null;
                });
            }
        }

        // -------------------------PAUSE-------------------------  
        private void OnPauseClicked(object sender, EventArgs e)
        {
            if (!_isPaused)
            {
                _isPaused = true; PauseButton.Text = "Resume"; StatusLabel.Text = "Paused"; PlayheadSlider.IsEnabled = true;
            }
            else
            {
                _isPaused = false; PauseButton.Text = "Pause"; StatusLabel.Text = "Extracting..."; PlayheadSlider.IsEnabled = false;
                _pauseTcs?.TrySetResult(true);
            }
        }

        // -------------------------STOP-------------------------  
        private void OnStopClicked(object sender, EventArgs e)
        {
            StatusLabel.Text = "Stopped.";
            _isPaused = false;
            _wasStoppedViaButton = true;
            _pauseTcs?.TrySetResult(false);
            _cts?.Cancel();
        }

        // -------------------------CANCEL-------------------------  
        private void OnCancelClicked(object sender, EventArgs e)
        {
            StatusLabel.Text = "Resetting core view..."; _isPaused = false; _isProcessingActive = false; _pauseTcs?.TrySetResult(false); _cts?.Cancel();
            ResetPlaybackUI();
        }

        private void ResetPlaybackUI()
        {
            _currentTimeMs = 0; PlayheadSlider.Value = 0; CurrentTimeLabel.Text = "00:00"; FrameCountLabel.Text = "Frame: 0"; FrameDisplay.Source = null; StatusLabel.Text = "Reset done.";
            _processedFrameCounter = 0; _nextTimelineFrameToDecode = 0; _wasStoppedViaButton = false;
        }

        private async void OnSliderValueChanged(object sender, EventArgs e)
        {
            _isUserScrubbing = true;
            _currentTimeMs = (long)PlayheadSlider.Value;
            CurrentTimeLabel.Text = FormatTime(_currentTimeMs);

            int targetFrameIndex = (int)(_currentTimeMs / _frameTimeStepMs);
            if (targetFrameIndex >= _totalFrames) targetFrameIndex = _totalFrames - 1;

            if (_isPaused || !_isProcessingActive) await UpdateSinglePreviewFrameAsync(targetFrameIndex);
            _isUserScrubbing = false;
        }

        private async Task UpdateSinglePreviewFrameAsync(int targetFrameIndex)
        {
            if (_chosenVideoMedia == null) return;

#if ANDROID
            try
            {
                using (var retriever = new MediaMetadataRetriever())
                {
                    retriever.SetDataSource(_chosenVideoMedia.FullPath);
                    using (Bitmap androidBitmap = retriever.GetFrameAtIndex(targetFrameIndex))
                    {
                        if (androidBitmap != null)
                        {
                            using (var opencvFrame = SharpCVConverter.AndroidBitmapToMat(androidBitmap))
                            {
                                byte[] displayBytes = opencvFrame.ToBytes(".jpg");

                                FrameDisplay.Source = ImageSource.FromStream(() => new MemoryStream(displayBytes));
                            }
                        }
                    }
                }
            }
            catch { }

#endif
            await Task.CompletedTask;
        }

        private string FormatTime(long milliseconds)
        {
            if (milliseconds < 0) milliseconds = 0;
            TimeSpan t = TimeSpan.FromMilliseconds(milliseconds);
            return string.Format("{0:D2}:{1:D2}", t.Minutes, t.Seconds);
        }
    }

}