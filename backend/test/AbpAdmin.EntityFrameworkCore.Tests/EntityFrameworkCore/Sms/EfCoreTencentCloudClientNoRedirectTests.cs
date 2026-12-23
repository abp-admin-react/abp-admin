using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Sms;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreTencentCloudClientNoRedirectTests : AbpAdminEntityFrameworkCoreTestBase
{
    [Fact]
    public async Task Named_Client_Does_Not_Follow_Redirect_To_Internal_Target()
    {
        var factory = GetRequiredService<IHttpClientFactory>();
        await using var target = new LoopbackServer();
        await using var entry = new LoopbackServer();
        entry.RespondWith = $"HTTP/1.1 302 Found\r\nLocation: {target.Url}/internal\r\nConnection: close\r\n\r\n";

        using var client = factory.CreateClient("DefaultTencentCloud");
        using var response = await client.GetAsync(entry.Url);

        ((int)response.StatusCode).ShouldBe(302);
        entry.HitCount.ShouldBeGreaterThanOrEqualTo(1);
        target.HitCount.ShouldBe(0);
    }

    private sealed class LoopbackServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly Task _serveLoop;

        public int HitCount { get; private set; }
        public string RespondWith { get; set; } = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok";
        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public LoopbackServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _serveLoop = Task.Run(ServeAsync);
        }

        private async Task ServeAsync()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync();
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                HitCount++;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var _ = client;
                        await HandleAsync(client, RespondWith);
                    }
                    catch
                    {
                    }
                });
            }
        }

        private static async Task HandleAsync(TcpClient client, string respondWith)
        {
            using var ns = client.GetStream();
            var buffer = new byte[4096];
            var received = 0;
            while (received < buffer.Length)
            {
                var read = await ns.ReadAsync(buffer.AsMemory(received, buffer.Length - received));
                if (read == 0)
                {
                    break;
                }

                received += read;
                if (Encoding.ASCII.GetString(buffer, 0, received).Contains("\r\n\r\n"))
                {
                    break;
                }
            }

            var bytes = Encoding.ASCII.GetBytes(respondWith);
            await ns.WriteAsync(bytes);
            await ns.FlushAsync();
        }

        public async ValueTask DisposeAsync()
        {
            _listener.Stop();
            await _serveLoop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
