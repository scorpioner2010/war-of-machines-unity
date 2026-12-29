using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RAV.Scripts.Networking
{
    // No FishNet connection, player slot or ticket is needed before login.
    public sealed class ServerLatencyProbe : IDisposable
    {
        private const int PacketSize = 20;
        private readonly UdpClient _listener;

        public static int QueryPort(ushort gamePort)
        {
            return gamePort <= ushort.MaxValue - 10000 ? gamePort + 10000 : gamePort - 10000;
        }

        public ServerLatencyProbe(ushort gamePort)
        {
            _listener = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                _listener.Client.ExclusiveAddressUse = true;
                _listener.Client.Bind(new IPEndPoint(IPAddress.Any, QueryPort(gamePort)));
            }
            catch
            {
                _listener.Dispose();
                throw;
            }

            _ = RespondAsync(_listener);
        }

        public void Dispose() => _listener.Dispose();

        private static async Task RespondAsync(UdpClient listener)
        {
            var window = Stopwatch.StartNew();
            int replies = 0;
            while (true)
            {
                try
                {
                    UdpReceiveResult packet = await listener.ReceiveAsync().ConfigureAwait(false);
                    byte[] data = packet.Buffer;
                    if (data.Length != PacketSize || data[0] != 'R' || data[1] != 'A'
                        || data[2] != 'V' || data[3] != 1)
                    {
                        continue;
                    }

                    if (window.ElapsedMilliseconds >= 1000)
                    {
                        window.Restart();
                        replies = 0;
                    }

                    if (replies >= 256)
                    {
                        continue;
                    }

                    replies++;
                    data[3] = 2; // Never answer another response. No amplification.
                    await listener.SendAsync(data, data.Length, packet.RemoteEndPoint).ConfigureAwait(false);
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException error)
                {
                    if (error.SocketErrorCode == SocketError.OperationAborted || listener.Client == null)
                    {
                        return;
                    }

                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
        }

        public static async Task<int?> MeasureAsync(string host, ushort gamePort, CancellationToken cancellation)
        {
            // First-use socket setup and scheduling can skew the first measurement.
            var samples = new int[3];
            int count = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                int? sample = await MeasureOnceAsync(host, gamePort, cancellation).ConfigureAwait(false);
                if (!sample.HasValue)
                {
                    break;
                }

                samples[count++] = sample.Value;
            }

            if (cancellation.IsCancellationRequested || count == 0)
            {
                return null;
            }

            Array.Sort(samples, 0, count);
            return samples[count / 2];
        }

        private static async Task<int?> MeasureOnceAsync(string host, ushort gamePort, CancellationToken cancellation)
        {
            if (cancellation.IsCancellationRequested)
            {
                return null;
            }

            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                using (var client = new UdpClient(AddressFamily.InterNetwork))
                using (timeout.Token.Register(client.Close))
                {
                    timeout.CancelAfter(1500);
                    if (!IPAddress.TryParse(host, out IPAddress address))
                    {
                        var lookup = Dns.GetHostAddressesAsync(host);
                        if (await Task.WhenAny(lookup, Task.Delay(1500, timeout.Token)).ConfigureAwait(false) != lookup)
                        {
                            return null;
                        }

                        address = Array.Find(await lookup.ConfigureAwait(false),
                            ip => ip.AddressFamily == AddressFamily.InterNetwork);
                    }

                    if (address == null || address.AddressFamily != AddressFamily.InterNetwork || timeout.IsCancellationRequested)
                    {
                        return null;
                    }

                    client.Connect(address, QueryPort(gamePort));
                    var request = new byte[PacketSize];
                    request[0] = (byte)'R';
                    request[1] = (byte)'A';
                    request[2] = (byte)'V';
                    request[3] = 1;
                    Guid.NewGuid().ToByteArray().CopyTo(request, 4);
                    var watch = Stopwatch.StartNew();
                    await client.SendAsync(request, request.Length).ConfigureAwait(false);
                    byte[] reply = (await client.ReceiveAsync().ConfigureAwait(false)).Buffer;
                    watch.Stop();
                    if (reply.Length != PacketSize || timeout.IsCancellationRequested)
                    {
                        return null;
                    }

                    request[3] = 2;
                    for (int i = 0; i < request.Length; i++)
                    {
                        if (reply[i] != request[i])
                        {
                            return null;
                        }
                    }

                    return Math.Max(1, (int)Math.Round(watch.Elapsed.TotalMilliseconds));
                }
            }
            catch (SocketException) { return null; }
            catch (ObjectDisposedException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OperationCanceledException) { return null; }
        }
    }
}
