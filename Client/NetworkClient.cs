using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Client;

/// <summary>
/// Egyszerű TCP kliens: sorvéges (\n) JSON üzenetek küldése/fogadása.
/// </summary>
public class NetworkClient
{
    private TcpClient? _tcp;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    /// <summary>
    /// Esemény minden beolvasott JSON-sorral (nyers string).
    /// A MainViewModel feliratkozik rá, és ott dolgozzuk fel.
    /// </summary>
    public event Action<string>? OnLine;

    public async Task ConnectAsync(string ip, int port)
    {
        _tcp = new TcpClient();
        await _tcp.ConnectAsync(ip, port);

        var ns = _tcp.GetStream();
        _reader = new StreamReader(ns, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 8 * 1024, leaveOpen: false);
        _writer = new StreamWriter(ns, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true,
            NewLine = "\n"
        };

        _ = ReadLoopAsync(); // háttérben olvasás
    }

    public async Task SendAsync<T>(T obj, JsonSerializerOptions json)
    {
        if (_writer is null) return;
        var line = JsonSerializer.Serialize(obj, json);
        await _writer.WriteLineAsync(line);
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (true)
            {
                var line = await _reader!.ReadLineAsync();
                if (line == null) break; // kapcsolat lezárult
                OnLine?.Invoke(line);
            }
        }
        catch
        {
            // kapcsolat megszakadt – oktatási céllal csendben lenyeljük
        }
    }
}