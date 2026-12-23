#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace TerhonZen.Core.Ai;

/// <summary>
/// Manages the bundled offline llama.cpp server (runtime/llama-server.exe + models/terhon-zen-offline.gguf)
/// so Terhon Zen answers 100% offline with zero downloads or external dependencies.
/// </summary>
public sealed class EmbeddedLlamaServer : IDisposable
{
    private static readonly HttpClient HealthHttp = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly string _baseDir;
    private Process? _process;
    private int _port;
    private bool _disposed;

    public EmbeddedLlamaServer(string? baseDirectory = null)
    {
        _baseDir = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    public string ServerExePath => Path.Combine(_baseDir, "runtime", "llama-server.exe");
    public string ModelPath => Path.Combine(_baseDir, "models", "terhon-zen-offline.gguf");

    public bool IsBundled => File.Exists(ServerExePath) && File.Exists(ModelPath);

    public bool IsRunning => _process is { HasExited: false } && _port > 0;

    public string? BaseUrl => IsRunning ? $"http://127.0.0.1:{_port}/v1" : null;

    /// <summary>
    /// Ensures the embedded llama-server.exe is running and healthy (/health == 200).
    /// Returns its OpenAI-compatible base URL (http://127.0.0.1:{port}/v1) or null if unavailable.
    /// </summary>
    public async Task<string?> EnsureStartedAsync(CancellationToken ct = default)
    {
        if (_disposed || !IsBundled)
            return null;

        if (IsRunning && await IsHealthyAsync(_port, ct))
            return BaseUrl;

        await _startLock.WaitAsync(ct);
        try
        {
            if (_disposed || !IsBundled)
                return null;

            if (IsRunning && await IsHealthyAsync(_port, ct))
                return BaseUrl;

            StopProcessLocked();

            var port = FindAvailablePort(preferredPort: 18765);
            var threads = Math.Clamp(Environment.ProcessorCount / 2, 2, 6);
            var psi = new ProcessStartInfo
            {
                FileName = ServerExePath,
                Arguments = $"-m \"{ModelPath}\" --host 127.0.0.1 --port {port} --ctx-size 2048 --threads {threads} --batch-size 256 --no-webui",
                WorkingDirectory = Path.GetDirectoryName(ServerExePath) ?? _baseDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            var proc = Process.Start(psi);
            if (proc == null)
                return null;

            // Drain stdout/stderr asynchronously so llama-server never blocks on full pipe buffers
            proc.OutputDataReceived += (_, _) => { };
            proc.ErrorDataReceived += (_, _) => { };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            _process = proc;
            _port = port;

            // Wait up to 35 seconds for the GGUF model to finish loading into RAM
            var deadline = DateTime.UtcNow.AddSeconds(35);
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested && !_disposed)
            {
                if (proc.HasExited)
                {
                    StopProcessLocked();
                    return null;
                }

                if (await IsHealthyAsync(port, ct))
                    return $"http://127.0.0.1:{port}/v1";

                try
                {
                    await Task.Delay(250, ct);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
            }

            StopProcessLocked();
            return null;
        }
        catch
        {
            StopProcessLocked();
            return null;
        }
        finally
        {
            _startLock.Release();
        }
    }

    private static async Task<bool> IsHealthyAsync(int port, CancellationToken ct)
    {
        try
        {
            using var resp = await HealthHttp.GetAsync($"http://127.0.0.1:{port}/health", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static int FindAvailablePort(int preferredPort)
    {
        try
        {
            using var preferred = new TcpListener(IPAddress.Loopback, preferredPort);
            preferred.Start();
            preferred.Stop();
            return preferredPort;
        }
        catch
        {
            using var ephemeral = new TcpListener(IPAddress.Loopback, 0);
            ephemeral.Start();
            var port = ((IPEndPoint)ephemeral.LocalEndpoint).Port;
            ephemeral.Stop();
            return port;
        }
    }

    private void OnProcessExit(object? sender, EventArgs e) => StopProcessLocked();

    private void StopProcessLocked()
    {
        var proc = _process;
        _process = null;
        _port = 0;
        if (proc == null) return;
        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch
        {
            // Ignore shutdown races
        }
        finally
        {
            try { proc.Dispose(); } catch { }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        StopProcessLocked();
        _startLock.Dispose();
    }
}
