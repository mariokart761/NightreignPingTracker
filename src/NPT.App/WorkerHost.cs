using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NPT.Core;

namespace NPT.App;

/// <summary>
/// 管理 NPT.SteamWorker 子程序：建立 Named Pipe（App 端為伺服器）、啟動 Worker、
/// 接收每秒一筆的 <see cref="WorkerReport"/>。遊戲關閉時 Worker 會自行結束。
/// </summary>
public sealed class WorkerHost : IDisposable
{
    private Process? _worker;
    private CancellationTokenSource? _cts;

    public event Action<WorkerReport>? ReportReceived;
    /// <summary>Worker 結束（正常或異常）。參數為是否是我們主動停止的。</summary>
    public event Action<bool>? WorkerExited;

    public bool IsRunning => _worker is { HasExited: false };
    public bool IsElevated { get; private set; }

    /// <summary>Worker 就是自己（帶 --worker 參數）。單一檔案打包時 ProcessPath 仍指向原本的 exe。</summary>
    public static string WorkerPath => Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, "NightreignPingTracker.exe");

    /// <returns>false 表示使用者取消了 UAC 提示或找不到 Worker。</returns>
    public bool Start(int gamePid, bool elevated)
    {
        Stop();

        if (!File.Exists(WorkerPath))
        {
            MessageBox.Show($"找不到 {WorkerPath}", "Nightreign Ping Tracker", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        string pipeName = GameConstants.PipeNamePrefix + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        string args = $"{WorkerProtocol.ArgWorkerMode} " +
                      $"{WorkerProtocol.ArgPipe} {pipeName} " +
                      $"{WorkerProtocol.ArgGamePid} {gamePid} " +
                      $"{WorkerProtocol.ArgParentPid} {Environment.ProcessId}";

        var psi = new ProcessStartInfo(WorkerPath, args)
        {
            UseShellExecute = elevated, // runas 需要 ShellExecute
            Verb = elevated ? "runas" : "",
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(WorkerPath) ?? AppContext.BaseDirectory,
        };

        try
        {
            _worker = Process.Start(psi);
        }
        catch (Win32Exception) // 使用者在 UAC 按了「否」
        {
            server.Dispose();
            return false;
        }
        if (_worker is null)
        {
            server.Dispose();
            return false;
        }

        IsElevated = elevated;
        _cts = new CancellationTokenSource();
        var worker = _worker;
        var token = _cts.Token;
        _ = Task.Run(() => ReadLoop(server, worker, token));
        return true;
    }

    private async Task ReadLoop(NamedPipeServerStream server, Process worker, CancellationToken token)
    {
        bool stoppedByUs = false;
        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(30));
            await server.WaitForConnectionAsync(connectTimeout.Token);

            using var reader = new StreamReader(server);
            while (!token.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(token);
                if (line is null) break; // Worker 結束
                var report = WorkerProtocol.Deserialize(line);
                if (report is not null)
                    _ = Application.Current.Dispatcher.BeginInvoke(() => ReportReceived?.Invoke(report));
            }
        }
        catch (OperationCanceledException)
        {
            stoppedByUs = token.IsCancellationRequested;
        }
        catch (IOException) { }
        finally
        {
            server.Dispose();
            bool byUs = stoppedByUs || token.IsCancellationRequested;
            _ = Application.Current?.Dispatcher.BeginInvoke(() => WorkerExited?.Invoke(byUs));
        }
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        if (_worker is not null)
        {
            try
            {
                if (!_worker.HasExited && !_worker.WaitForExit(1500))
                    _worker.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
            _worker.Dispose();
            _worker = null;
        }
    }

    public void Dispose() => Stop();
}
