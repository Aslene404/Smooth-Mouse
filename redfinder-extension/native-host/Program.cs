using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

internal sealed class Settings
{
    // Target color from the supplied script: #EFF3F6 (RGB 239, 243, 246).
    public int TargetR { get; set; } = 239;
    public int TargetG { get; set; } = 243;
    public int TargetB { get; set; } = 246;
    public int ColorTolerance { get; set; } = 1;
    public int MinAreaPx { get; set; } = 150;
    public int SearchTimeoutSeconds { get; set; } = 15;
    public int ScanIntervalMs { get; set; } = 250;
    public string ClickButton { get; set; } = "Left";
    public bool DoubleClick { get; set; }
    public double DurationOverride { get; set; }
    public double MinBend { get; set; } = 0.08;
    public double MaxBend { get; set; } = 0.40;
    public int MinEvents { get; set; } = 2;
    public int MaxEvents { get; set; } = 3;
    public int GridCell { get; set; } = 12;
    public int PixelStep { get; set; } = 2;
}

internal static class Program
{
    private static readonly object OutputLock = new();
    private static readonly Stream Input = Console.OpenStandardInput();
    private static readonly Random Rng = new();
    private static CancellationTokenSource? scanCts;
    private static Task? scanTask;
    private static Settings settings = new();

    private static void Main()
    {
        Native.SetProcessDPIAware();
        Native.timeBeginPeriod(1);
        try
        {
            while (true)
            {
                var message = ReadMessage();
                if (message is null) break;
                Handle(message);
            }
        }
        catch { /* Native messaging must never write diagnostics to stdout. */ }
        finally
        {
            StopScan();
            Native.timeEndPeriod(1);
        }
    }

    private static JsonDocument? ReadMessage()
    {
        var header = new byte[4];
        int first = Input.ReadByte();
        if (first < 0) return null;
        header[0] = (byte)first;
        ReadExactly(Input, header, 1, 3);
        int length = BitConverter.ToInt32(header, 0);
        if (length <= 0 || length > 1024 * 1024) return null;
        var payload = new byte[length];
        ReadExactly(Input, payload, 0, length);
        return JsonDocument.Parse(payload);
    }

    private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
    {
        while (count > 0)
        {
            int n = stream.Read(buffer, offset, count);
            if (n <= 0) throw new EndOfStreamException();
            offset += n; count -= n;
        }
    }

    private static void Send(object data)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(data);
        byte[] header = BitConverter.GetBytes(payload.Length);
        lock (OutputLock)
        {
            var output = Console.OpenStandardOutput();
            output.Write(header); output.Write(payload); output.Flush();
        }
    }

    private static void Handle(JsonDocument doc)
    {
        var root = doc.RootElement;
        string command = root.TryGetProperty("command", out var c) ? c.GetString() ?? "" : "";
        switch (command)
        {
            case "start":
                if (root.TryGetProperty("settings", out var s))
                    settings = JsonSerializer.Deserialize<Settings>(s.GetRawText()) ?? new Settings();
                settings.TargetR = Math.Clamp(settings.TargetR, 0, 255);
                settings.TargetG = Math.Clamp(settings.TargetG, 0, 255);
                settings.TargetB = Math.Clamp(settings.TargetB, 0, 255);
                settings.ColorTolerance = Math.Clamp(settings.ColorTolerance, 0, 255);
                settings.MinAreaPx = Math.Max(1, settings.MinAreaPx);
                settings.ScanIntervalMs = Math.Clamp(settings.ScanIntervalMs, 50, 5000);
                settings.GridCell = Math.Clamp(settings.GridCell, 2, 64);
                settings.PixelStep = Math.Clamp(settings.PixelStep, 1, 8);
                StopScan();
                scanCts = new CancellationTokenSource();
                scanTask = Task.Run(() => RunScan(settings, scanCts.Token));
                Send(new { type = "status", state = "searching", message = $"Searching the desktop for {Describe(settings)}…" });
                break;
            case "stop":
                StopScan();
                Send(new { type = "status", state = "stopped", message = "Stopped." });
                break;
            case "status":
                Send(new { type = "status", state = scanCts is { IsCancellationRequested: false } ? "running" : "stopped", message = "Ready." });
                break;
        }
    }

    private static void StopScan()
    {
        try { scanCts?.Cancel(); scanTask?.Wait(500); } catch { }
        scanCts?.Dispose(); scanCts = null; scanTask = null;
    }

    private static void RunScan(Settings cfg, CancellationToken token)
    {
        try
        {
            var watch = Stopwatch.StartNew();
            int[]? found = null;
            while (!token.IsCancellationRequested)
            {
                found = RedFinder.Find(cfg.TargetR, cfg.TargetG, cfg.TargetB, cfg.ColorTolerance, cfg.MinAreaPx, cfg.GridCell, cfg.PixelStep);
                if (found != null) break;
                if (cfg.SearchTimeoutSeconds > 0 && watch.Elapsed.TotalSeconds >= cfg.SearchTimeoutSeconds)
                {
                    Send(new { type = "status", state = "not-found", message = $"Target color {Describe(cfg)} not found before timeout." });
                    return;
                }
                Thread.Sleep(cfg.ScanIntervalMs);
            }
            if (token.IsCancellationRequested) return;
            Send(new { type = "target", state = "target-found", x = found![0], y = found[1], area = found[2], message = $"Target color found at ({found[0]}, {found[1]}), approx. {found[2]} px." });
            MoveHuman(found[0], found[1], cfg, token);
            if (token.IsCancellationRequested) return;
            ClickHuman(cfg, token);
            if (token.IsCancellationRequested) return;
            ClickHuman(cfg, token); // Preserves the two Click-Human calls in the supplied script.
            if (!token.IsCancellationRequested)
                Send(new { type = "status", state = "done", message = "Clicked the largest matching area. Finished." });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Send(new { type = "status", state = "error", message = "Helper error: " + ex.Message }); }
    }

    private static string Describe(Settings s) => $"#{s.TargetR:X2}{s.TargetG:X2}{s.TargetB:X2}";

    private static double Rand(double min, double max) { lock (Rng) return min + (max - min) * Rng.NextDouble(); }
    private static int Next(int min, int max) { lock (Rng) return Rng.Next(min, max); }
    private static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
    private static void Pause(double min, double max, CancellationToken token) => token.WaitHandle.WaitOne((int)Rand(min, max));

    private static void ClickOnce(Settings cfg, CancellationToken token)
    {
        uint down = cfg.ClickButton.Equals("Right", StringComparison.OrdinalIgnoreCase) ? Native.RIGHTDOWN : Native.LEFTDOWN;
        uint up = cfg.ClickButton.Equals("Right", StringComparison.OrdinalIgnoreCase) ? Native.RIGHTUP : Native.LEFTUP;
        Native.mouse_event(down, 0, 0, 0, UIntPtr.Zero);
        Pause(45, 115, token);
        Native.mouse_event(up, 0, 0, 0, UIntPtr.Zero);
    }

    private static void ClickHuman(Settings cfg, CancellationToken token)
    {
        Pause(80, 220, token);
        if (token.IsCancellationRequested) return;
        ClickOnce(cfg, token);
        if (cfg.DoubleClick)
        {
            Pause(70, 140, token);
            if (!token.IsCancellationRequested) ClickOnce(cfg, token);
        }
    }

    private static void MoveHuman(double tx, double ty, Settings cfg, CancellationToken token)
    {
        Native.GetCursorPos(out var p);
        double sx = p.X, sy = p.Y, dx = tx - sx, dy = ty - sy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 1) return;
        double duration = cfg.DurationOverride > 0 ? cfg.DurationOverride : (0.7 + 0.30 * Math.Log(dist / 40 + 1, 2)) * Rand(0.9, 1.3);
        double ux = dx / dist, uy = dy / dist, perpX = -uy, perpY = ux;
        int side = Next(0, 2) == 0 ? 1 : -1;
        double bend1 = side * Rand(cfg.MinBend, cfg.MaxBend) * dist;
        double bend2 = Rand(0, 2) == 0 ? side * Rand(cfg.MinBend, cfg.MaxBend) * dist : -side * Rand(cfg.MinBend * 0.6, cfg.MaxBend * 0.8) * dist;
        double f1 = Rand(0.15, 0.40), f2 = Rand(0.60, 0.85);
        int left = Native.GetSystemMetrics(76), top = Native.GetSystemMetrics(77);
        int right = left + Native.GetSystemMetrics(78) - 1, bottom = top + Native.GetSystemMetrics(79) - 1;
        double c1x = Clamp(sx + dx * f1 + perpX * bend1, left, right), c1y = Clamp(sy + dy * f1 + perpY * bend1, top, bottom);
        double c2x = Clamp(sx + dx * f2 + perpX * bend2, left, right), c2y = Clamp(sy + dy * f2 + perpY * bend2, top, bottom);
        int eventCount = Next(cfg.MinEvents, Math.Max(cfg.MinEvents + 1, cfg.MaxEvents + 1));
        double[] centers = new double[eventCount], widths = new double[eventCount], amps = new double[eventCount];
        for (int i = 0; i < eventCount; i++)
        {
            centers[i] = Rand(0.12 + 0.76 * i / eventCount, 0.12 + 0.76 * (i + 1) / eventCount);
            widths[i] = Rand(0.05, 0.12);
            amps[i] = Rand(0, 2) < 1 ? Rand(1.8, 3.5) : Rand(-0.92, -0.75);
        }
        const int N = 2000;
        double[] cumulative = new double[N + 1];
        for (int i = 1; i <= N; i++)
        {
            double t = (i - 0.5) / N;
            double v = 0.04 + Math.Pow(Math.Sin(Math.PI * t), 0.9), mod = 1;
            for (int j = 0; j < eventCount; j++) { double z = (t - centers[j]) / widths[j]; mod += amps[j] * Math.Exp(-0.5 * z * z); }
            cumulative[i] = cumulative[i - 1] + v * Math.Max(0.08, mod);
        }
        double total = cumulative[N];
        for (int i = 0; i <= N; i++) cumulative[i] /= total;
        Pause(80, 220, token);
        var watch = Stopwatch.StartNew(); int lastX = (int)sx, lastY = (int)sy;
        while (!token.IsCancellationRequested)
        {
            double t = watch.Elapsed.TotalSeconds / duration;
            if (t >= 1) break;
            double pos = t * N; int idx = (int)Math.Floor(pos); double frac = pos - idx;
            double e = cumulative[idx] + (cumulative[idx + 1] - cumulative[idx]) * frac, m = 1 - e;
            int x = (int)Math.Round(m*m*m*sx + 3*m*m*e*c1x + 3*m*e*e*c2x + e*e*e*tx);
            int y = (int)Math.Round(m*m*m*sy + 3*m*m*e*c1y + 3*m*e*e*c2y + e*e*e*ty);
            if (x != lastX || y != lastY) { Native.SetCursorPos(x, y); lastX = x; lastY = y; }
            token.WaitHandle.WaitOne(1);
        }
        if (!token.IsCancellationRequested) Native.SetCursorPos((int)tx, (int)ty);
    }
}

internal static class RedFinder
{
    public static int[]? Find(int targetR, int targetG, int targetB, int tolerance, int minAreaPx, int cell, int step)
    {
        int left = Native.GetSystemMetrics(76), top = Native.GetSystemMetrics(77), w = Native.GetSystemMetrics(78), h = Native.GetSystemMetrics(79);
        if (w <= 0 || h <= 0) return null;
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(left, top, 0, 0, new Size(w, h));
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride; byte[] buffer = new byte[stride * h];
        Marshal.Copy(data.Scan0, buffer, 0, buffer.Length); bmp.UnlockBits(data);
        int gw = (w + cell - 1) / cell, gh = (h + cell - 1) / cell, count = gw * gh;
        int[] counts = new int[count]; long[] sx = new long[count], sy = new long[count];
        for (int y = 0; y < h; y += step)
        {
            int row = y * stride, gy = (y / cell) * gw;
            for (int x = 0; x < w; x += step)
            {
                int i = row + x * 4;
                if (Math.Abs(buffer[i + 2] - targetR) <= tolerance &&
                    Math.Abs(buffer[i + 1] - targetG) <= tolerance &&
                    Math.Abs(buffer[i] - targetB) <= tolerance)
                { int c = gy + x / cell; counts[c]++; sx[c] += x; sy[c] += y; }
            }
        }
        bool[] seen = new bool[count]; int[] queue = new int[count]; long best = 0, bestX = 0, bestY = 0;
        for (int start = 0; start < count; start++)
        {
            if (counts[start] == 0 || seen[start]) continue;
            int head = 0, tail = 0; queue[tail++] = start; seen[start] = true; long total = 0, totalX = 0, totalY = 0;
            while (head < tail)
            {
                int c = queue[head++]; total += counts[c]; totalX += sx[c]; totalY += sy[c]; int cx = c % gw, cy = c / gw;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx, ny = cy + dy; if (nx < 0 || ny < 0 || nx >= gw || ny >= gh) continue;
                    int n = ny * gw + nx; if (!seen[n] && counts[n] > 0) { seen[n] = true; queue[tail++] = n; }
                }
            }
            if (total > best) { best = total; bestX = totalX; bestY = totalY; }
        }
        if (best == 0) return null;
        long area = best * step * step; if (area < minAreaPx) return null;
        return new[] { left + (int)(bestX / best), top + (int)(bestY / best), (int)Math.Min(int.MaxValue, area) };
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X; public int Y; }
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    public const uint LEFTDOWN = 0x0002, LEFTUP = 0x0004, RIGHTDOWN = 0x0008, RIGHTUP = 0x0010;
}
