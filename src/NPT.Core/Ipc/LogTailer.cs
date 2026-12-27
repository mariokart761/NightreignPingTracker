using System.Text;

namespace NPT.Core.Ipc;

/// <summary>
/// 以共享讀取方式追蹤一個持續增長的文字檔（Steam 正在寫入它）。
/// 處理檔案被截斷或輪替（長度變小）的情況。
/// </summary>
public sealed class LogTailer
{
    private readonly string _path;
    private long _position = -1;
    private string _partial = "";

    public LogTailer(string path) => _path = path;

    /// <summary>
    /// 第一次讀取時從檔案尾端往前 <paramref name="backlogBytes"/> 處開始，
    /// 讓「工具比對局晚啟動」時仍能找到已在隊伍中的玩家。
    /// </summary>
    public IReadOnlyList<string> ReadNewLines(int backlogBytes = 256 * 1024)
    {
        var lines = new List<string>();
        if (!File.Exists(_path)) return lines;

        using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long length = fs.Length;

        bool skipFirstPartialLine = false;
        if (_position < 0)
        {
            _position = Math.Max(0, length - backlogBytes);
            skipFirstPartialLine = _position > 0;
        }
        else if (length < _position)
        {
            // 檔案被截斷或輪替：從頭讀起。
            _position = 0;
            _partial = "";
        }

        if (length == _position) return lines;

        fs.Seek(_position, SeekOrigin.Begin);
        var buffer = new byte[length - _position];
        int read = 0;
        while (read < buffer.Length)
        {
            int n = fs.Read(buffer, read, buffer.Length - read);
            if (n == 0) break;
            read += n;
        }
        _position += read;

        string text = _partial + Encoding.UTF8.GetString(buffer, 0, read);
        int lastNewline = text.LastIndexOf('\n');
        if (lastNewline < 0)
        {
            _partial = text;
            return lines;
        }

        _partial = text[(lastNewline + 1)..];
        var complete = text[..lastNewline].Split('\n');
        for (int i = skipFirstPartialLine ? 1 : 0; i < complete.Length; i++)
            lines.Add(complete[i].TrimEnd('\r'));

        return lines;
    }
}
