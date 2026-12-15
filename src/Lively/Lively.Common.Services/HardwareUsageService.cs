using Lively.Helpers.Hardware;
using Lively.Models.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    public class HardwareUsageService : IHardwareUsageService
    {
        public event EventHandler<HardwareUsageEventArgs> HWMonitor = delegate { };
        private readonly HardwareUsageEventArgs perfData = new HardwareUsageEventArgs();
        private readonly HardwareMonitorLifetime lifetime;

        //counter variables
        private PerformanceCounter cpuCounter = null;
        private PerformanceCounter ramCounter = null;
        private PerformanceCounter netDownCounter = null;
        private PerformanceCounter netUpCounter = null;

        public HardwareUsageService()
        {
            InitializePerfCounters();
            lifetime = new HardwareMonitorLifetime(SampleAsync, ReleaseCounters,
                error => Debug.WriteLine($"Hardware monitoring failed: {error.Message}"), TimeSpan.FromSeconds(1));
        }

        public void Start() => lifetime.Start();

        public void Stop() => _ = lifetime.StopAsync();

        private void InitializePerfCounters()
        {
            try
            {
                //hw info
                perfData.NameCpu = SystemInfo.GetCpu().Count != 0 ? SystemInfo.GetCpu()[0] : null;
                perfData.NameGpu = SystemInfo.GetGpu().Count != 0 ? SystemInfo.GetGpu()[0] : null;
                perfData.NameNetCard = GetNetworkCards().Count != 0 ? GetNetworkCards()[0] : null;
                perfData.TotalRam = SystemInfo.GetTotalInstalledMemory();

                //counters
                cpuCounter = new PerformanceCounter
                    ("Processor", "% Processor Time", "_Total");

                ramCounter = new PerformanceCounter
                    ("Memory", "Available MBytes");

                if (perfData.NameNetCard != null)
                {
                    //only considering the first card for now.
                    netDownCounter = new PerformanceCounter("Network Interface",
                                   "Bytes Received/sec", perfData.NameNetCard);

                    netUpCounter = new PerformanceCounter("Network Interface",
                                   "Bytes Sent/sec", perfData.NameNetCard);
                }
            }
            catch
            {
                //TODO
            }
        }

        private async Task SampleAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            perfData.CurrentCpu = perfData.CurrentGpu3D = perfData.CurrentRamAvail =
                perfData.CurrentNetUp = perfData.CurrentNetDown = 0;
            perfData.CurrentCpu = cpuCounter?.NextValue() ?? 0f;
            perfData.CurrentRamAvail = ramCounter?.NextValue() ?? 0f;
            perfData.CurrentNetDown = netDownCounter?.NextValue() ?? 0f;
            perfData.CurrentNetUp = netUpCounter?.NextValue() ?? 0f;
            perfData.CurrentGpu3D = await GetGPUUsage(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            HWMonitor?.Invoke(this, perfData);
        }

        private void ReleaseCounters()
        {
            // Attempt every release even if a native counter disposal fails.
            foreach (var counter in new[] { cpuCounter, ramCounter, netDownCounter, netUpCounter })
            {
                try { counter?.Dispose(); }
                catch (Exception error) { Debug.WriteLine($"Failed to release hardware counter: {error.Message}"); }
            }
        }

        #region public helpers

        public static async Task<float> GetCPUUsage()
        {
            try
            {
                using (PerformanceCounter cpuCounter =
                    new PerformanceCounter("Processor", "% Processor Time", "_Total"))
                {
                    _ = cpuCounter.NextValue();
                    await Task.Delay(1000);
                    return cpuCounter.NextValue();
                }
            }
            catch
            {
                return 0f;
            }
        }

        public static float GetMemoryUsage()
        {
            try
            {
                using (PerformanceCounter memCounter =
                    new PerformanceCounter("Memory", "Available MBytes"))
                {
                    return memCounter.NextValue();
                }
            }
            catch
            {
                return 0f;
            }
        }

        //ref: https://stackoverflow.com/questions/56830434/c-sharp-get-total-usage-of-gpu-in-percentage
        public static Task<float> GetGPUUsage() => GetGPUUsage(CancellationToken.None);

        private static async Task<float> GetGPUUsage(CancellationToken token)
        {
            var gpuCounters = new List<PerformanceCounter>();
            var result = 0f;
            try
            {
                var category = new PerformanceCounterCategory("GPU Engine");
                var counterNames = category.GetInstanceNames();

                foreach (string counterName in counterNames)
                {
                    if (counterName.EndsWith("engtype_3D"))
                    {
                        foreach (PerformanceCounter counter in category.GetCounters(counterName))
                        {
                            if (counter.CounterName == "Utilization Percentage")
                            {
                                gpuCounters.Add(counter);
                            }
                            else
                            {
                                counter.Dispose();
                            }
                        }
                    }
                }

                gpuCounters.ForEach(x =>
                {
                    _ = x.NextValue();
                });
                await Task.Delay(1000, token).ConfigureAwait(false);
                gpuCounters.ForEach(x =>
                {
                    result += x.NextValue();
                });
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch
            {
                result = 0f;
            }
            finally
            {
                gpuCounters.ForEach(x =>
                {
                    try { x?.Dispose(); }
                    catch (Exception error) { Debug.WriteLine($"Failed to release GPU counter: {error.Message}"); }
                });
            }
            return result;
        }

        public static async Task<Tuple<float, float>> GetNetworkUsage(string networkCard)
        {
            try
            {
                using (var netDown = new PerformanceCounter("Network Interface",
                                                   "Bytes Received/sec", networkCard))
                {
                    using (var netUp = new PerformanceCounter("Network Interface",
                                                        "Bytes Sent/sec", networkCard))
                    {
                        _ = netDown.NextValue();
                        _ = netUp.NextValue();
                        await Task.Delay(1000);
                        return Tuple.Create(netDown.NextValue(), netUp.NextValue());
                    }
                }
            }
            catch
            {
                return Tuple.Create(0f, 0f);
            }
        }

        public static List<string> GetNetworkCards()
        {
            var result = new List<string>();
            try
            {
                var category = new PerformanceCounterCategory("Network Interface");
                result.AddRange(category.GetInstanceNames());
            }
            catch { }
            return result;
        }

        #endregion // public regions
    }
}
