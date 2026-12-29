using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using NetPulse.Models;

namespace NetPulse.Services;

public sealed class SpeedTestService : IDisposable
{
    private const string ServersApiUrl = "https://www.speedtest.net/api/js/servers?engine=js&limit=8";
    private const string CloudflareDownUrl = "https://speed.cloudflare.com/__down";
    private const string CloudflareUpUrl = "https://speed.cloudflare.com/__up";

    private const int DownloadStreams = 4;
    private const int DownloadWarmupMs = 2_000;
    private const int DownloadDurationMs = 11_000;

    private const int UploadWarmupMs = 1_800;
    private const int UploadDurationMs = 11_000;

    private const int SampleIntervalMs = 250;
    private const int ReportIntervalMs = 125;

    private readonly HttpClient _httpClient;
    private SpeedServer? _selectedServer;

    private sealed record SpeedServer(string Name, string Sponsor, string BaseUrl, bool IsCloudflareFallback)
    {
        public string Label => IsCloudflareFallback ? "Cloudflare Edge" : $"{Sponsor} ({Name})";
    }

    public SpeedTestService()
    {
        var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = 12,
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(8)
        };

        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("NetPulse/4.0");
        _httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
        {
            NoCache = true,
            NoStore = true
        };
    }

    public async Task<NetworkInfo> GetNetworkInfoAsync(CancellationToken ct)
    {
        string ip = "—";
        string city = "";
        string country = "";
        string isp = "Genel Bağlantı";

        try
        {
            using var res = await _httpClient.GetAsync("https://ipinfo.io/json", ct);
            if (res.IsSuccessStatusCode)
            {
                using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                var root = doc.RootElement;
                ip = TryGetString(root, "ip") ?? ip;
                city = TryGetString(root, "city") ?? "";
                country = TryGetString(root, "country") ?? "";
                string org = TryGetString(root, "org") ?? "";
                if (!string.IsNullOrWhiteSpace(org))
                {
                    // "AS34984 Superonline Iletisim Hizmetleri A.S." -> temiz isim
                    int sp = org.IndexOf(' ');
                    isp = sp > 0 && org.StartsWith("AS", StringComparison.OrdinalIgnoreCase)
                        ? org[(sp + 1)..]
                        : org;
                }
            }
        }
        catch { }

        var server = await SelectBestServerAsync(city, isp, ct);
        return new NetworkInfo(ip, city, country, isp, server.Label);
    }

    private async Task<SpeedServer> SelectBestServerAsync(string userCity, string userIsp, CancellationToken ct)
    {
        try
        {
            using var res = await _httpClient.GetAsync(ServersApiUrl, ct);
            res.EnsureSuccessStatusCode();

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                var candidates = new List<SpeedServer>();

                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    string? host = TryGetString(el, "host");
                    string? name = TryGetString(el, "name") ?? "";
                    string? sponsor = TryGetString(el, "sponsor") ?? "";
                    bool httpsOk = el.TryGetProperty("https_functional", out var hf) && hf.GetInt32() == 1;

                    if (string.IsNullOrWhiteSpace(host) || !httpsOk)
                        continue;

                    string baseUrl = $"https://{host}/speedtest";
                    candidates.Add(new SpeedServer(name, sponsor, baseUrl, false));
                    if (candidates.Count >= 6)
                        break;
                }

                string normCity = NormalizeTr(userCity);
                string normIsp = NormalizeTr(userIsp);

                // Her adaya 1 warm-up + 2 ping atıp minimum süreyi al,
                // kullanıcının şehri ve ISS'siyle eşleşen sunucuya Speedtest.net gibi öncelik ver.
                SpeedServer? best = null;
                double bestScore = double.MaxValue;

                foreach (var c in candidates)
                {
                    try
                    {
                        using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        probeCts.CancelAfter(TimeSpan.FromSeconds(2.5));

                        using (var warm = await _httpClient.GetAsync($"{c.BaseUrl}/latency.txt?r={Guid.NewGuid():N}", probeCts.Token))
                        {
                            if (!warm.IsSuccessStatusCode) continue;
                            await warm.Content.CopyToAsync(Stream.Null, probeCts.Token);
                        }

                        double minMs = double.MaxValue;
                        for (int p = 0; p < 2; p++)
                        {
                            var sw = Stopwatch.StartNew();
                            using var r = await _httpClient.GetAsync($"{c.BaseUrl}/latency.txt?r={Guid.NewGuid():N}", probeCts.Token);
                            if (!r.IsSuccessStatusCode) continue;
                            await r.Content.CopyToAsync(Stream.Null, probeCts.Token);
                            sw.Stop();
                            if (sw.Elapsed.TotalMilliseconds < minMs)
                                minMs = sw.Elapsed.TotalMilliseconds;
                        }

                        if (minMs == double.MaxValue) continue;

                        double score = minMs;
                        string normSponsor = NormalizeTr(c.Sponsor);
                        string normServerCity = NormalizeTr(c.Name);

                        // Aynı şehir bonusu
                        if (!string.IsNullOrEmpty(normCity) && normServerCity.Contains(normCity))
                            score -= 4.0;

                        // Aynı ISS bonusu (ör. Superonline <-> Turkcell)
                        bool sameIsp = !string.IsNullOrEmpty(normIsp) && (
                            normSponsor.Contains(normIsp) ||
                            normIsp.Contains(normSponsor) ||
                            (normIsp.Contains("superonline") && normSponsor.Contains("turkcell")));
                        if (sameIsp)
                            score -= 8.0;

                        if (score < bestScore)
                        {
                            bestScore = score;
                            best = c;
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch { }
                }

                if (best is not null)
                {
                    _selectedServer = best;
                    return best;
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        _selectedServer = new SpeedServer("Edge", "Cloudflare", "", true);
        return _selectedServer;
    }

    private static string NormalizeTr(string text)
    {
        return text.ToLowerInvariant()
            .Replace('ı', 'i')
            .Replace('İ', 'i')
            .Replace('ğ', 'g')
            .Replace('ü', 'u')
            .Replace('ş', 's')
            .Replace('ö', 'o')
            .Replace('ç', 'c')
            .Trim();
    }

    public async Task<SpeedTestRecord> RunFullTestAsync(
        NetworkInfo networkInfo,
        IProgress<SpeedProgress> progress,
        CancellationToken ct)
    {
        var server = _selectedServer ?? await SelectBestServerAsync(networkInfo.City, networkInfo.Isp, ct);

        // 1. Ping & Jitter
        progress.Report(new SpeedProgress(
            TestPhase.Ping, 0, 0, 0, 0, null, null,
            $"Gecikme ölçülüyor ({server.Label})..."));

        var (pingMs, jitterMs) = await MeasurePingAsync(server, progress, ct);

        // 2. Download
        progress.Report(new SpeedProgress(
            TestPhase.Download, 0, 0, pingMs, jitterMs, null, null,
            "İndirme hızı ölçülüyor..."));

        double downloadMbps = await MeasureDownloadAsync(server, pingMs, jitterMs, progress, ct);

        // Kısa dinlenme
        progress.Report(new SpeedProgress(
            TestPhase.Upload, 0, 0, pingMs, jitterMs, downloadMbps, null,
            "Yükleme testi hazırlanıyor..."));
        await Task.Delay(500, ct);

        // 3. Upload (sunucu onaylı — TCP send-buffer şişmesi yok)
        double uploadMbps = await MeasureUploadAsync(server, pingMs, jitterMs, downloadMbps, progress, ct);

        var record = new SpeedTestRecord(
            DateTime.UtcNow,
            Math.Round(pingMs, 1),
            Math.Round(jitterMs, 1),
            Math.Round(downloadMbps, 1),
            Math.Round(uploadMbps, 1),
            server.Label,
            networkInfo.Isp
        );

        progress.Report(new SpeedProgress(
            TestPhase.Completed, 0, 1.0,
            record.PingMs, record.JitterMs, record.DownloadMbps, record.UploadMbps,
            "Test tamamlandı"));

        return record;
    }

    private async Task<(double PingMs, double JitterMs)> MeasurePingAsync(
        SpeedServer server,
        IProgress<SpeedProgress> progress,
        CancellationToken ct)
    {
        string pingUrl = server.IsCloudflareFallback
            ? $"{CloudflareDownUrl}?bytes=0"
            : $"{server.BaseUrl}/latency.txt";

        // 2 warm-up isteği: TCP + TLS + Keep-Alive otursun
        for (int w = 0; w < 2; w++)
        {
            try
            {
                using var warm = await _httpClient.GetAsync($"{pingUrl}{(pingUrl.Contains('?') ? '&' : '?')}r={Guid.NewGuid():N}", ct);
                warm.EnsureSuccessStatusCode();
                await warm.Content.CopyToAsync(Stream.Null, ct);
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        const int count = 10;
        var samples = new List<double>(count);

        for (int i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{pingUrl}{(pingUrl.Contains('?') ? '&' : '?')}r={Guid.NewGuid():N}");
            using var res = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
            res.EnsureSuccessStatusCode();
            sw.Stop();

            samples.Add(sw.Elapsed.TotalMilliseconds);
            var (currentPing, currentJitter) = ComputeStablePingAndJitter(samples);

            progress.Report(new SpeedProgress(
                TestPhase.Ping, 0, (i + 1) / (double)count,
                currentPing, currentJitter, null, null,
                $"Gecikme ölçülüyor ({i + 1}/{count})"));

            if (i < count - 1)
                await Task.Delay(50, ct);
        }

        return ComputeStablePingAndJitter(samples);
    }

    private static (double PingMs, double JitterMs) ComputeStablePingAndJitter(List<double> samples)
    {
        if (samples.Count == 0) return (0, 0);
        if (samples.Count == 1) return (samples[0], 0);

        var sorted = samples.OrderBy(x => x).ToList();
        int trimHigh = sorted.Count >= 6 ? 2 : (sorted.Count >= 4 ? 1 : 0);
        var clean = sorted.Take(sorted.Count - trimHigh).ToList();

        double pingMs = clean.Take(Math.Min(3, clean.Count)).Average();
        double median = clean[clean.Count / 2];
        double jitterMs = clean.Average(x => Math.Abs(x - median));

        return (pingMs, jitterMs);
    }

    private async Task<double> MeasureDownloadAsync(
        SpeedServer server,
        double pingMs,
        double jitterMs,
        IProgress<SpeedProgress> progress,
        CancellationToken ct)
    {
        long totalBytes = 0;
        var bucketRates = new List<double>();
        var window = new Queue<(long Ms, long Bytes)>();
        window.Enqueue((0, 0));

        using var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sw = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, DownloadStreams)
            .Select(_ => DownloadWorkerAsync(server, bytes => Interlocked.Add(ref totalBytes, bytes), phaseCts.Token))
            .ToArray();

        long lastBucketMs = 0;
        long lastBucketBytes = 0;
        bool warmupDone = false;

        try
        {
            while (sw.ElapsedMilliseconds < DownloadDurationMs)
            {
                await Task.Delay(ReportIntervalMs, ct);
                long nowMs = sw.ElapsedMilliseconds;
                long currentTotal = Interlocked.Read(ref totalBytes);

                if (!warmupDone && nowMs >= DownloadWarmupMs)
                {
                    warmupDone = true;
                    lastBucketMs = nowMs;
                    lastBucketBytes = currentTotal;
                }
                else if (warmupDone && nowMs - lastBucketMs >= SampleIntervalMs)
                {
                    double dt = (nowMs - lastBucketMs) / 1000.0;
                    long db = Math.Max(0, currentTotal - lastBucketBytes);
                    if (dt > 0.05 && db > 0)
                        bucketRates.Add((db * 8.0) / dt / 1_000_000.0);

                    lastBucketMs = nowMs;
                    lastBucketBytes = currentTotal;
                }

                double liveMbps = ComputeWindowMbps(window, nowMs, currentTotal, 1000);
                double pct = Math.Clamp(nowMs / (double)DownloadDurationMs, 0, 1);

                progress.Report(new SpeedProgress(
                    TestPhase.Download,
                    liveMbps,
                    pct,
                    pingMs,
                    jitterMs,
                    liveMbps,
                    null,
                    warmupDone ? "İndirme hızı ölçülüyor..." : "Bağlantı dengeleniyor..."));
            }
        }
        finally
        {
            phaseCts.Cancel();
            try { await Task.WhenAll(tasks); }
            catch (OperationCanceledException) { }
            catch { }
        }

        ct.ThrowIfCancellationRequested();

        if (bucketRates.Count >= 4)
            return ComputeTrimmedMean(bucketRates, 0.15, 0.15);

        double elapsedSec = Math.Max(0.2, sw.Elapsed.TotalSeconds);
        return (Interlocked.Read(ref totalBytes) * 8.0) / elapsedSec / 1_000_000.0;
    }

    private async Task DownloadWorkerAsync(SpeedServer server, Action<long> onBytes, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];

        while (!ct.IsCancellationRequested)
        {
            try
            {
                string url = server.IsCloudflareFallback
                    ? $"{CloudflareDownUrl}?bytes=25000000&t={Guid.NewGuid():N}"
                    : $"{server.BaseUrl}/random4000x4000.jpg?r={Guid.NewGuid():N}";

                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                using var res = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                res.EnsureSuccessStatusCode();

                using var stream = await res.Content.ReadAsStreamAsync(ct);
                int read;
                while ((read = await stream.ReadAsync(buffer, ct)) > 0)
                {
                    onBytes(read);
                }
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                if (ct.IsCancellationRequested) break;
                await Task.Delay(120, ct);
            }
        }
    }

    private async Task<double> MeasureUploadAsync(
        SpeedServer server,
        double pingMs,
        double jitterMs,
        double downloadMbps,
        IProgress<SpeedProgress> progress,
        CancellationToken ct)
    {
        string uploadUrl = server.IsCloudflareFallback
            ? CloudflareUpUrl
            : $"{server.BaseUrl}/upload.php";

        // Hızlı probe ile chunk boyutunu ve akış sayısını ayarla
        int probeBytes = 512_000;
        var probePayload = CreateRandomPayload(probeBytes);
        double probeMbps = 25;

        try
        {
            var probeSw = Stopwatch.StartNew();
            using var probeReq = CreateUploadRequest(uploadUrl, probePayload);
            using var probeRes = await _httpClient.SendAsync(probeReq, ct);
            probeRes.EnsureSuccessStatusCode();
            probeSw.Stop();
            probeMbps = (probeBytes * 8.0) / Math.Max(0.05, probeSw.Elapsed.TotalSeconds) / 1_000_000.0;
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        int chunkBytes;
        int streams;
        if (probeMbps < 15)
        {
            chunkBytes = 256_000;
            streams = 2;
        }
        else if (probeMbps < 80)
        {
            chunkBytes = 512_000;
            streams = 3;
        }
        else if (probeMbps < 250)
        {
            chunkBytes = 1_000_000;
            streams = 4;
        }
        else
        {
            chunkBytes = 2_000_000;
            streams = 4;
        }

        var payload = CreateRandomPayload(chunkBytes);

        long ackedBytes = 0;
        long ackedSinceWarmup = 0;
        long warmupEndMs = 0;
        long lastAckMsAfterWarmup = 0;
        bool warmupDone = false;

        var completionEvents = new Queue<(long Ms, long Bytes)>();
        var bucketRates = new List<double>();
        var sync = new object();

        using var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sw = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, streams)
            .Select(_ => UploadWorkerAsync(
                uploadUrl,
                payload,
                bytes =>
                {
                    long now = sw.ElapsedMilliseconds;
                    Interlocked.Add(ref ackedBytes, bytes);
                    lock (sync)
                    {
                        completionEvents.Enqueue((now, bytes));
                        while (completionEvents.Count > 0 && now - completionEvents.Peek().Ms > 1800)
                            completionEvents.Dequeue();
                    }

                    if (Volatile.Read(ref warmupDone))
                    {
                        Interlocked.Add(ref ackedSinceWarmup, bytes);
                        Interlocked.Exchange(ref lastAckMsAfterWarmup, now);
                    }
                },
                phaseCts.Token))
            .ToArray();

        long lastBucketMs = 0;
        long lastBucketBytes = 0;

        try
        {
            while (sw.ElapsedMilliseconds < UploadDurationMs)
            {
                await Task.Delay(ReportIntervalMs, ct);
                long nowMs = sw.ElapsedMilliseconds;

                if (!warmupDone && nowMs >= UploadWarmupMs)
                {
                    Volatile.Write(ref warmupDone, true);
                    warmupEndMs = nowMs;
                    lastBucketMs = nowMs;
                    lastBucketBytes = Interlocked.Read(ref ackedBytes);
                    Interlocked.Exchange(ref lastAckMsAfterWarmup, nowMs);
                }
                else if (warmupDone && nowMs - lastBucketMs >= 1_000)
                {
                    long currentAcked = Interlocked.Read(ref ackedBytes);
                    double dt = (nowMs - lastBucketMs) / 1000.0;
                    long db = currentAcked - lastBucketBytes;
                    if (dt > 0.2 && db > 0)
                        bucketRates.Add((db * 8.0) / dt / 1_000_000.0);

                    lastBucketMs = nowMs;
                    lastBucketBytes = currentAcked;
                }

                double liveMbps = 0;
                lock (sync)
                {
                    long totalWinBytes = 0;
                    long oldestMs = nowMs;
                    foreach (var ev in completionEvents)
                    {
                        totalWinBytes += ev.Bytes;
                        if (ev.Ms < oldestMs) oldestMs = ev.Ms;
                    }
                    double winSec = Math.Max(0.4, (nowMs - oldestMs) / 1000.0);
                    liveMbps = (totalWinBytes * 8.0) / winSec / 1_000_000.0;
                }

                double pct = Math.Clamp(nowMs / (double)UploadDurationMs, 0, 1);

                progress.Report(new SpeedProgress(
                    TestPhase.Upload,
                    liveMbps,
                    pct,
                    pingMs,
                    jitterMs,
                    downloadMbps,
                    liveMbps,
                    warmupDone ? "Yükleme hızı ölçülüyor..." : "Bağlantı dengeleniyor..."));
            }
        }
        finally
        {
            phaseCts.Cancel();
            try { await Task.WhenAll(tasks); }
            catch (OperationCanceledException) { }
            catch { }
        }

        ct.ThrowIfCancellationRequested();

        long steadyBytes = Interlocked.Read(ref ackedSinceWarmup);
        long lastAck = Interlocked.Read(ref lastAckMsAfterWarmup);
        double steadySec = (lastAck - warmupEndMs) / 1000.0;

        if (steadyBytes > 0 && steadySec >= 2.0)
        {
            double overallSteady = (steadyBytes * 8.0) / steadySec / 1_000_000.0;
            if (bucketRates.Count >= 4)
            {
                double trimmed = ComputeTrimmedMean(bucketRates, 0.15, 0.15);
                return (overallSteady * 0.65) + (trimmed * 0.35);
            }
            return overallSteady;
        }

        double fallbackSec = Math.Max(0.5, sw.Elapsed.TotalSeconds);
        return (Interlocked.Read(ref ackedBytes) * 8.0) / fallbackSec / 1_000_000.0;
    }

    private async Task UploadWorkerAsync(string uploadUrl, byte[] payload, Action<long> onConfirmedBytes, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var req = CreateUploadRequest(uploadUrl, payload);
                using var res = await _httpClient.SendAsync(req, ct);
                res.EnsureSuccessStatusCode();
                onConfirmedBytes(payload.Length);
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                if (ct.IsCancellationRequested) break;
                await Task.Delay(120, ct);
            }
        }
    }

    private static HttpRequestMessage CreateUploadRequest(string uploadUrl, byte[] payload)
    {
        var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new HttpRequestMessage(HttpMethod.Post, $"{uploadUrl}?r={Guid.NewGuid():N}")
        {
            Content = content
        };
    }

    private static byte[] CreateRandomPayload(int size)
    {
        var data = new byte[size];
        new Random(42).NextBytes(data);
        return data;
    }

    private static double ComputeWindowMbps(Queue<(long Ms, long Bytes)> window, long nowMs, long currentTotal, int spanMs)
    {
        window.Enqueue((nowMs, currentTotal));
        while (window.Count > 2 && nowMs - window.Peek().Ms > spanMs)
            window.Dequeue();

        var oldest = window.Peek();
        double dtSec = Math.Max(0.05, (nowMs - oldest.Ms) / 1000.0);
        long dBytes = Math.Max(0, currentTotal - oldest.Bytes);
        return (dBytes * 8.0) / dtSec / 1_000_000.0;
    }

    private static double ComputeTrimmedMean(List<double> values, double lowTrim, double highTrim)
    {
        var sorted = values.OrderBy(x => x).ToList();
        int skipLow = (int)Math.Floor(sorted.Count * lowTrim);
        int skipHigh = (int)Math.Floor(sorted.Count * highTrim);
        int take = Math.Max(1, sorted.Count - skipLow - skipHigh);
        return sorted.Skip(skipLow).Take(take).Average();
    }

    private static string? TryGetString(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            return prop.GetString();
        return null;
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
