using System;
using System.IO;
using System.Threading.Tasks;

namespace Fidibo_UWP.Services.Player
{
    /// <summary>Checks MP3 framing without the platform's optional music-property handler.</summary>
    internal static class Mp3FileValidator
    {
        internal static async Task ValidateAsync(Stream stream)
        {
            var header = new byte[10];
            stream.Position = 0;
            if (!await ReadAsync(stream, header, 10)) throw InvalidFile();
            long start = 0;
            if (header[0] == 'I' && header[1] == 'D' && header[2] == '3')
            {
                if (header[3] < 2 || header[3] > 4 ||
                    (header[6] | header[7] | header[8] | header[9]) >= 128) throw InvalidFile();
                start = 10L + (header[6] << 21) + (header[7] << 14) + (header[8] << 7) + header[9];
                if (header[3] == 4 && (header[5] & 0x10) != 0) start += 10; // ID3v2.4 footer
            }
            // A tag alone is not audio. Require two complete MPEG Layer III frames.
            stream.Position = start;
            if (!await ReadAsync(stream, header, 4)) throw InvalidFile();
            var first = FrameLength(header);
            if (first == 0 || start + first + 4 > stream.Length) throw InvalidFile();
            var format = header[1] & 0x1e;
            var sampleRate = header[2] & 0x0c;
            stream.Position = start + first;
            if (!await ReadAsync(stream, header, 4)) throw InvalidFile();
            var second = FrameLength(header);
            if (second == 0 || (header[1] & 0x1e) != format || (header[2] & 0x0c) != sampleRate ||
                start + first + second > stream.Length) throw InvalidFile();
        }

        private static int FrameLength(byte[] header)
        {
            if (header[0] != 0xff || (header[1] & 0xe0) != 0xe0) return 0;
            var version = (header[1] >> 3) & 3;
            var layer = (header[1] >> 1) & 3;
            var bitrateIndex = header[2] >> 4;
            var rateIndex = (header[2] >> 2) & 3;
            if (version == 1 || layer != 1 || bitrateIndex == 0 || bitrateIndex == 15 || rateIndex == 3) return 0;
            var rates = new[] { 44100, 48000, 32000 };
            var bitrates = version == 3
                ? new[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 }
                : new[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };
            var rate = rates[rateIndex] / (version == 3 ? 1 : version == 2 ? 2 : 4);
            return (version == 3 ? 144000 : 72000) * bitrates[bitrateIndex] / rate + ((header[2] >> 1) & 1);
        }

        private static async Task<bool> ReadAsync(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = await stream.ReadAsync(buffer, offset, count - offset);
                if (read == 0) return false;
                offset += read;
            }
            return true;
        }

        private static InvalidDataException InvalidFile()
        {
            return new InvalidDataException("فایل MP3 کامل و معتبر نیست. دوباره تلاش کنید.");
        }
    }
}
