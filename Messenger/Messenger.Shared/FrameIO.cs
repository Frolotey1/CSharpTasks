using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared;

public class FrameIO
{
    private const int MaxFrameSize = 64 * 1024;

    public static async Task WriteFrameAsync(Stream stream, string text, CancellationToken ct = default)
    {
        Memory<byte> body = Encoding.UTF8.GetBytes(text);

        if (body.Length > MaxFrameSize)
            throw new InvalidOperationException($"Кадр очень большой: {body.Length}");

        Memory<byte> header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header.Span, body.Length);

        await stream.WriteAsync(header,ct);
        await stream.WriteAsync(body,ct);
        await stream.FlushAsync(ct);
    }
    public static async Task<string?> ReadFrameAsync(Stream stream, CancellationToken ct = default)
    {
        Memory<byte> header = new byte[4];
        if (!await ReadExactAsync(stream, header, ct))
            return null;

        int length = BinaryPrimitives.ReadInt32BigEndian(header.Span);

        if (length < 0 || length > MaxFrameSize)
            throw new InvalidOperationException($"Не валидный размер кадра: {length}");

        Memory<byte> body = new byte[length];

        if (!await ReadExactAsync(stream, body, ct)) return null;

        return Encoding.UTF8.GetString(body.Span);
    }
    private static async Task<bool> ReadExactAsync(Stream stream, Memory<byte> buffer, CancellationToken ct = default)
    {
        int total = 0;
        bool fail = false;

        while(total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.Slice(total),ct);
            if (read == 0)
            {
                fail = true;
                break;
            }

            total += read;
        }

        if (fail) return false;
        return true;
    }
}
