using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace DesktopClock.Services
{
    public class NtpSyncResult
    {
        public bool Success { get; set; }
        public string Server { get; set; }
        public TimeSpan Offset { get; set; }
        public double RoundTripMs { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class NtpService
    {
        private static readonly string[] DefaultServers = new[]
        {
            "ntp.aliyun.com",
            "time.windows.com",
            "pool.ntp.org"
        };

        private static readonly DateTime NtpEpoch = new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static async Task<NtpSyncResult> SyncAsync()
        {
            string lastError = "NTP 不可达";
            for (int i = 0; i < DefaultServers.Length; i++)
            {
                string server = DefaultServers[i];
                NtpSyncResult result = await QueryServerAsync(server, 2500).ConfigureAwait(false);
                if (result.Success)
                {
                    return result;
                }
                lastError = result.ErrorMessage;
            }

            return new NtpSyncResult
            {
                Success = false,
                ErrorMessage = lastError
            };
        }

        private static Task<NtpSyncResult> QueryServerAsync(string server, int timeoutMs)
        {
            return Task.Run(() =>
            {
                try
                {
                    IPAddress[] addresses = Dns.GetHostAddresses(server);
                    if (addresses == null || addresses.Length == 0)
                    {
                        return new NtpSyncResult { Success = false, Server = server, ErrorMessage = "DNS 解析失败" };
                    }

                    IPAddress targetIp = addresses[0];
                    for (int i = 0; i < addresses.Length; i++)
                    {
                        if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                        {
                            targetIp = addresses[i];
                            break;
                        }
                    }

                    byte[] ntpData = new byte[48];
                    ntpData[0] = 0x1B; // LI = 0, VN = 3, Mode = 3 (Client)

                    DateTime t1Utc;
                    DateTime t4Utc;

                    using (var socket = new Socket(targetIp.AddressFamily, SocketType.Dgram, ProtocolType.Udp))
                    {
                        socket.ReceiveTimeout = timeoutMs;
                        socket.SendTimeout = timeoutMs;
                        socket.Connect(new IPEndPoint(targetIp, 123));

                        t1Utc = DateTime.UtcNow;
                        socket.Send(ntpData);
                        int received = socket.Receive(ntpData);
                        t4Utc = DateTime.UtcNow;

                        if (received < 48)
                        {
                            return new NtpSyncResult { Success = false, Server = server, ErrorMessage = "NTP 响应不完整" };
                        }
                    }

                    DateTime t2Utc = ParseNtpTimestamp(ntpData, 32);
                    DateTime t3Utc = ParseNtpTimestamp(ntpData, 40);

                    // Standard NTP clock offset: ((T2 - T1) + (T3 - T4)) / 2
                    double offsetTicks = ((t2Utc - t1Utc).Ticks + (t3Utc - t4Utc).Ticks) / 2.0;
                    double rttMs = ((t4Utc - t1Utc) - (t3Utc - t2Utc)).TotalMilliseconds;
                    if (rttMs < 0) rttMs = 0;

                    return new NtpSyncResult
                    {
                        Success = true,
                        Server = server,
                        Offset = TimeSpan.FromTicks((long)offsetTicks),
                        RoundTripMs = rttMs
                    };
                }
                catch (Exception ex)
                {
                    return new NtpSyncResult
                    {
                        Success = false,
                        Server = server,
                        ErrorMessage = ex.Message
                    };
                }
            });
        }

        private static DateTime ParseNtpTimestamp(byte[] data, int offset)
        {
            ulong intPart = SwapEndianness(BitConverter.ToUInt32(data, offset));
            ulong fractPart = SwapEndianness(BitConverter.ToUInt32(data, offset + 4));
            double milliseconds = (intPart * 1000.0) + ((fractPart * 1000.0) / 0x100000000L);
            return NtpEpoch.AddMilliseconds(milliseconds);
        }

        private static uint SwapEndianness(uint x)
        {
            return ((x & 0x000000ff) << 24) +
                   ((x & 0x0000ff00) << 8) +
                   ((x & 0x00ff0000) >> 8) +
                   ((x & 0xff000000) >> 24);
        }
    }
}
