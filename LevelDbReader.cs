using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GameDock;

/// <summary>
/// Lettore LevelDB minimale e in sola lettura (tabelle .ldb/.sst con compressione Snappy e file .log).
/// Apre i file in condivisione, quindi funziona anche mentre l'app proprietaria del database è aperta.
/// Restituisce per ogni chiave il valore più recente; le chiavi cancellate vengono escluse.
/// </summary>
internal static class LevelDbReader
{
    private readonly record struct Entry(ulong Sequence, bool Deleted, byte[] Value);

    public static Dictionary<string, byte[]> ReadAll(string folder)
    {
        var latest = new Dictionary<string, Entry>();

        void Put(byte[] key, ulong seq, bool deleted, byte[] value)
        {
            string k = Encoding.UTF8.GetString(key);
            if (!latest.TryGetValue(k, out var old) || seq >= old.Sequence)
                latest[k] = new Entry(seq, deleted, value);
        }

        foreach (var file in Directory.EnumerateFiles(folder))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is not (".ldb" or ".sst" or ".log")) continue;
            byte[] data;
            try { data = ReadShared(file); } catch { continue; }
            try
            {
                if (ext == ".log") ReadLog(data, Put);
                else ReadTable(data, Put);
            }
            catch { /* file parziale o in scrittura: si usa quello che si è letto */ }
        }

        var result = new Dictionary<string, byte[]>();
        foreach (var (k, e) in latest)
            if (!e.Deleted) result[k] = e.Value;
        return result;
    }

    private static byte[] ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[fs.Length];
        int read = 0;
        while (read < buffer.Length)
        {
            int n = fs.Read(buffer, read, buffer.Length - read);
            if (n == 0) break;
            read += n;
        }
        return read == buffer.Length ? buffer : buffer[..read];
    }

    // ------------------------------------------------------------------ tabelle (.ldb)

    private static void ReadTable(byte[] file, Action<byte[], ulong, bool, byte[]> put)
    {
        if (file.Length < 48) return;
        int pos = file.Length - 48;
        ReadVarint(file, ref pos); ReadVarint(file, ref pos);          // metaindex (non serve)
        long indexOffset = (long)ReadVarint(file, ref pos);
        long indexSize = (long)ReadVarint(file, ref pos);

        var index = ReadBlock(file, indexOffset, indexSize);
        foreach (var (_, handle) in BlockEntries(index))
        {
            int hp = 0;
            long offset = (long)ReadVarint(handle, ref hp);
            long size = (long)ReadVarint(handle, ref hp);
            foreach (var (internalKey, value) in BlockEntries(ReadBlock(file, offset, size)))
            {
                if (internalKey.Length < 8) continue;
                ulong tag = BitConverter.ToUInt64(internalKey, internalKey.Length - 8);
                put(internalKey[..^8], tag >> 8, (tag & 0xFF) == 0, value);
            }
        }
    }

    private static byte[] ReadBlock(byte[] file, long offset, long size)
    {
        var raw = new byte[size];
        Array.Copy(file, offset, raw, 0, size);
        byte type = file[offset + size]; // trailer: 1 byte di tipo + 4 di CRC
        return type == 1 ? Snappy(raw) : raw;
    }

    private static IEnumerable<(byte[] Key, byte[] Value)> BlockEntries(byte[] block)
    {
        if (block.Length < 4) yield break;
        int restarts = BitConverter.ToInt32(block, block.Length - 4);
        int end = block.Length - 4 - 4 * restarts;
        int pos = 0;
        byte[] prev = Array.Empty<byte>();
        while (pos < end)
        {
            int shared = (int)ReadVarint(block, ref pos);
            int unshared = (int)ReadVarint(block, ref pos);
            int valueLen = (int)ReadVarint(block, ref pos);
            var key = new byte[shared + unshared];
            Array.Copy(prev, 0, key, 0, shared);
            Array.Copy(block, pos, key, shared, unshared);
            pos += unshared;
            var value = new byte[valueLen];
            Array.Copy(block, pos, value, 0, valueLen);
            pos += valueLen;
            prev = key;
            yield return (key, value);
        }
    }

    // ------------------------------------------------------------------ log (.log)

    private static void ReadLog(byte[] file, Action<byte[], ulong, bool, byte[]> put)
    {
        const int blockSize = 32768;
        var record = new List<byte>();
        for (int blockStart = 0; blockStart < file.Length; blockStart += blockSize)
        {
            int pos = blockStart;
            int blockEnd = Math.Min(blockStart + blockSize, file.Length);
            while (pos + 7 <= blockEnd)
            {
                int length = file[pos + 4] | (file[pos + 5] << 8);
                byte type = file[pos + 6];
                pos += 7;
                if (type == 0 && length == 0) break; // riempimento a fine blocco
                if (pos + length > blockEnd) return;
                var chunk = new ArraySegment<byte>(file, pos, length);
                pos += length;
                switch (type)
                {
                    case 1: ReadBatch(chunk.ToArray(), put); record.Clear(); break; // record intero
                    case 2: record.Clear(); record.AddRange(chunk); break;          // primo pezzo
                    case 3: record.AddRange(chunk); break;                           // pezzo intermedio
                    case 4: record.AddRange(chunk); ReadBatch(record.ToArray(), put); record.Clear(); break;
                }
            }
        }
    }

    private static void ReadBatch(byte[] batch, Action<byte[], ulong, bool, byte[]> put)
    {
        if (batch.Length < 12) return;
        ulong seq = BitConverter.ToUInt64(batch, 0);
        int count = BitConverter.ToInt32(batch, 8);
        int pos = 12;
        for (int i = 0; i < count && pos < batch.Length; i++, seq++)
        {
            byte kind = batch[pos++];
            byte[] key = ReadSlice(batch, ref pos);
            if (kind == 1) put(key, seq, false, ReadSlice(batch, ref pos));
            else put(key, seq, true, Array.Empty<byte>());
        }
    }

    private static byte[] ReadSlice(byte[] data, ref int pos)
    {
        int len = (int)ReadVarint(data, ref pos);
        var slice = new byte[len];
        Array.Copy(data, pos, slice, 0, len);
        pos += len;
        return slice;
    }

    // ------------------------------------------------------------------ utilità

    private static ulong ReadVarint(byte[] data, ref int pos)
    {
        ulong result = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            byte b = data[pos++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
        }
        return result;
    }

    /// <summary>Decompressione Snappy (formato "raw", quello usato da LevelDB).</summary>
    private static byte[] Snappy(byte[] input)
    {
        int pos = 0;
        int length = (int)ReadVarint(input, ref pos);
        var output = new byte[length];
        int op = 0;
        while (pos < input.Length && op < length)
        {
            byte tag = input[pos++];
            int len, offset;
            switch (tag & 3)
            {
                case 0: // letterale
                    len = tag >> 2;
                    if (len >= 60)
                    {
                        int bytes = len - 59;
                        len = 0;
                        for (int i = 0; i < bytes; i++) len |= input[pos++] << (8 * i);
                    }
                    len += 1;
                    Array.Copy(input, pos, output, op, len);
                    pos += len;
                    op += len;
                    continue;
                case 1:
                    len = ((tag >> 2) & 7) + 4;
                    offset = ((tag >> 5) << 8) | input[pos++];
                    break;
                case 2:
                    len = (tag >> 2) + 1;
                    offset = input[pos] | (input[pos + 1] << 8);
                    pos += 2;
                    break;
                default:
                    len = (tag >> 2) + 1;
                    offset = BitConverter.ToInt32(input, pos);
                    pos += 4;
                    break;
            }
            // le copie possono sovrapporsi: byte per byte
            for (int i = 0; i < len; i++, op++) output[op] = output[op - offset];
        }
        return output;
    }
}
