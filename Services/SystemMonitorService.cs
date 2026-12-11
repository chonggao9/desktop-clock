using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace DesktopClock.Services
{
    public class SystemStats
    {
        public int CpuPercent { get; set; }
        public int MemoryPercent { get; set; }
        public string DownloadSpeed { get; set; }
        public string UploadSpeed { get; set; }
    }

    public class SystemMonitorService
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasCpuSample = false;

        private long _prevRxBytes = 0;
        private long _prevTxBytes = 0;
        private DateTime _prevNetTime = DateTime.MinValue;

        public SystemStats Sample()
        {
            var stats = new SystemStats();
            stats.CpuPercent = SampleCpuPercent();
            stats.MemoryPercent = SampleMemoryPercent();

            string down;
            string up;
            SampleNetworkSpeed(out down, out up);
            stats.DownloadSpeed = down;
            stats.UploadSpeed = up;
            return stats;
        }

        private int SampleCpuPercent()
        {
            FILETIME idleFt, kernelFt, userFt;
            if (!GetSystemTimes(out idleFt, out kernelFt, out userFt))
            {
                return 0;
            }

            ulong idle = ToUInt64(idleFt);
            ulong kernel = ToUInt64(kernelFt);
            ulong user = ToUInt64(userFt);

            if (!_hasCpuSample)
            {
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasCpuSample = true;
                return 0;
            }

            ulong idleDelta = idle - _prevIdle;
            ulong kernelDelta = kernel - _prevKernel;
            ulong userDelta = user - _prevUser;

            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;

            ulong total = kernelDelta + userDelta;
            if (total == 0) return 0;

            double busy = (double)(total - idleDelta) / total * 100.0;
            if (busy < 0) busy = 0;
            if (busy > 100) busy = 100;
            return (int)Math.Round(busy);
        }

        private int SampleMemoryPercent()
        {
            MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref mem))
            {
                return (int)mem.dwMemoryLoad;
            }
            return 0;
        }

        private void SampleNetworkSpeed(out string downSpeed, out string upSpeed)
        {
            long rxTotal = 0;
            long txTotal = 0;

            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }

                    IPInterfaceStatistics ipStats = nic.GetIPStatistics();
                    rxTotal += ipStats.BytesReceived;
                    txTotal += ipStats.BytesSent;
                }
            }
            catch
            {
                downSpeed = "0 KB/s";
                upSpeed = "0 KB/s";
                return;
            }

            DateTime now = DateTime.UtcNow;
            if (_prevNetTime == DateTime.MinValue)
            {
                _prevRxBytes = rxTotal;
                _prevTxBytes = txTotal;
                _prevNetTime = now;
                downSpeed = "0 KB/s";
                upSpeed = "0 KB/s";
                return;
            }

            double seconds = (now - _prevNetTime).TotalSeconds;
            if (seconds < 0.1) seconds = 1.0;

            long rxDelta = rxTotal - _prevRxBytes;
            long txDelta = txTotal - _prevTxBytes;
            if (rxDelta < 0) rxDelta = 0;
            if (txDelta < 0) txDelta = 0;

            _prevRxBytes = rxTotal;
            _prevTxBytes = txTotal;
            _prevNetTime = now;

            downSpeed = FormatSpeed(rxDelta / seconds);
            upSpeed = FormatSpeed(txDelta / seconds);
        }

        private static string FormatSpeed(double bytesPerSec)
        {
            double kb = bytesPerSec / 1024.0;
            if (kb >= 1024.0)
            {
                return string.Format("{0:0.0} MB/s", kb / 1024.0);
            }
            return string.Format("{0:0} KB/s", kb);
        }

        private static ulong ToUInt64(FILETIME ft)
        {
            return ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
        }
    }
}
