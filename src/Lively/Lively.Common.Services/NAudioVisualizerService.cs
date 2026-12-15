using Lively.Models;
using MathNet.Numerics.IntegralTransforms;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;

namespace Lively.Common.Services
{
    //Ref: https://github.com/Quozul/Audio-Visualizer
    //MIT License Copyright (c) 2019 Erwan Le Gloannec.
    public class NAudioVisualizerService : IAudioVisualizerService, IMMNotificationClient
    {
        public event EventHandler<double[]> AudioDataAvailable;

        private readonly int maxSample = 128;
        private readonly AudioCaptureLifetime<WasapiLoopbackCapture> lifetime;
        private int disposed;
        private readonly static int vertical_smoothness = 2;
        private readonly static int horizontal_smoothness = 1;
        private readonly MMDeviceEnumerator deviceEnum = new();


        public NAudioVisualizerService()
        {
            lifetime = new AudioCaptureLifetime<WasapiLoopbackCapture>(CreateWasapiLoopbackCapture,
                item => item.StartRecording(), item => item.StopRecording(), ReleaseCapture);
            var HRESULT = deviceEnum.RegisterEndpointNotificationCallback(this);
            if (HRESULT != 0)
            {
                Debug.WriteLine("Failed to register audio device notifications.");
            }
        }

        public void Start(string deviceId = null)
        {
            try
            {
                lifetime.Start(deviceId);
            }
            catch (Exception ex) {
                Debug.WriteLine($"Failed to initialize audio visualizer: {ex.Message}");
            }
        }

        public void Stop()
        {
            try { lifetime.Stop(); }
            catch (Exception error) { Debug.WriteLine($"Failed to stop audio capture: {error.Message}"); }
        }

        private WasapiLoopbackCapture CreateWasapiLoopbackCapture(string deviceId)
        {
            var device = GetDeviceById(deviceId);
            var tempCapture = device != null ? new WasapiLoopbackCapture(device) : new WasapiLoopbackCapture();
            // Retired callbacks cannot mutate the next generation's samples.
            var smooth = new List<Complex[]>();
            tempCapture.DataAvailable += (s, a) => ProcessAudioData(tempCapture, a, smooth);
            tempCapture.RecordingStopped += (s, a) => lifetime.RecordingStopped(tempCapture);
            return tempCapture;
        }

        private static void ReleaseCapture(WasapiLoopbackCapture item)
        {
            try { item.Dispose(); }
            catch (Exception error) { Debug.WriteLine($"Failed to release audio capture: {error.Message}"); }
        }

        private void ProcessAudioData(WasapiLoopbackCapture sender, WaveInEventArgs e, List<Complex[]> smooth)
        {
            try
            {
                if (!lifetime.IsCurrent(sender))
                    return;
                var buffer = new WaveBuffer(e.Buffer); // save the buffer in the class variable

                int len = buffer.FloatBuffer.Length / 8;

                // fft
                var values = new Complex[len];
                for (int i = 0; i < len; i++)
                    values[i] = new Complex(buffer.FloatBuffer[i], 0.0);
                Fourier.Forward(values, FourierOptions.Default);

                // shift array
                smooth.Add(values);
                if (smooth.Count > vertical_smoothness)
                    smooth.RemoveAt(0);

                var audioData = new double[maxSample];
                for (int i = 0; i < maxSample; i++)
                {
                    audioData[i] = BothSmooth(i, smooth);
                }
                if (lifetime.IsCurrent(sender))
                    AudioDataAvailable?.Invoke(this, audioData);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to process audio data: {ex.Message}");
            }
        }

        private double BothSmooth(int i, List<Complex[]> smooth)
        {
            var s = smooth.ToArray();
            double value = 0;
            for (int h = Math.Max(i - horizontal_smoothness, 0); h < Math.Min(i + horizontal_smoothness, maxSample); h++)
                value += VSmooth(h, s);

            return value / ((horizontal_smoothness + 1) * 2);
        }

        private static double VSmooth(int i, Complex[][] s)
        {
            double value = 0;

            for (int v = 0; v < s.Length; v++)
                value += Math.Abs(s[v] != null ? s[v][i].Magnitude : 0.0);

            return value / s.Length;
        }

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (flow == DataFlow.Render)
            {
                try
                {
                    lifetime.Restart();
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"Failed to update WasapiLoopbackCapture device: {e.Message}");
                }
            }
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState)
        {
            Debug.WriteLine($"Device state changed: Device Id -> {deviceId} State -> {newState}");
        }

        public void OnDeviceAdded(string pwstrDeviceId)
        {
            Debug.WriteLine($"Device added: {pwstrDeviceId}");
        }

        public void OnDeviceRemoved(string deviceId)
        {
            Debug.WriteLine($"Device removed: {deviceId}");
        }

        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
        {
            Debug.WriteLine($"Property Value Changed: formatId -> {key.formatId}  propertyId -> {key.propertyId}");
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
                return;
            try { lifetime.Seal(); }
            catch (Exception error) { Debug.WriteLine($"Failed to seal audio capture: {error.Message}"); }
            // Never hold the control gate across COM unregister or wait for
            // RecordingStopped on the UI thread that may deliver it.
            try { deviceEnum.UnregisterEndpointNotificationCallback(this); }
            catch (Exception error) { Debug.WriteLine($"Failed to unregister audio notifications: {error.Message}"); }
        }

        private static MMDevice GetDeviceById(string id)
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                return enumerator.GetDevice(id);
            }
            catch
            {
                // device not found or unavailable
                return null;
            }
        }
    }
}
