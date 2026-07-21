using System.IO;
using System.Media;

namespace QuickWheel.Services;

public static class WheelSoundService
{
    private const int SampleRate = 44100;
    private static readonly byte[] OpenSound = CreateSound(isOpening: true);
    private static readonly byte[] CloseSound = CreateSound(isOpening: false);
    private static readonly byte[] HoverSound = CreateHoverSound();
    private static SoundPlayer? _player;
    private static MemoryStream? _stream;
    private static SoundPlayer? _hoverPlayer;
    private static MemoryStream? _hoverStream;

    public static void PlayOpen() => Play(OpenSound);

    public static void PlayClose() => Play(CloseSound);

    public static void PlayHover()
    {
        try
        {
            _hoverPlayer?.Stop();
            _hoverPlayer?.Dispose();
            _hoverStream?.Dispose();
            _hoverStream = new MemoryStream(HoverSound, writable: false);
            _hoverPlayer = new SoundPlayer(_hoverStream);
            _hoverPlayer.Load();
            _hoverPlayer.Play();
        }
        catch
        {
            // Hover feedback is optional and must never interrupt navigation.
        }
    }

    private static void Play(byte[] sound)
    {
        try
        {
            _player?.Stop();
            _player?.Dispose();
            _stream?.Dispose();
            _stream = new MemoryStream(sound, writable: false);
            _player = new SoundPlayer(_stream);
            _player.Load();
            _player.Play();
        }
        catch
        {
            // UI audio must never prevent the wheel from opening or closing.
        }
    }

    private static byte[] CreateSound(bool isOpening)
    {
        var duration = isOpening ? 0.78 : 0.58;
        var sampleCount = (int)(SampleRate * duration);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + sampleCount * 2);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(sampleCount * 2);

        var random = new Random(7351);
        var phase = 0d;
        var secondPhase = 0d;
        var filteredNoise = 0d;
        for (var index = 0; index < sampleCount; index++)
        {
            var t = index / (double)SampleRate;
            var progress = t / duration;
            double sample;

            if (isOpening)
            {
                // A punchy game-menu impact: the upper bass makes it audible
                // on laptop speakers while the lower layer supplies weight.
                var frequency = 138 * Math.Pow(0.38, progress);
                phase += 2 * Math.PI * frequency / SampleRate;
                secondPhase += 2 * Math.PI * (frequency * 0.52) / SampleRate;
                var attack = Math.Min(1, progress / 0.012);
                var envelope = attack * Math.Pow(1 - progress, 2.15);
                var transient = (random.NextDouble() * 2 - 1) * Math.Exp(-progress * 45);
                sample = (0.64 * Math.Sin(phase) +
                          0.40 * Math.Sin(secondPhase) +
                          0.20 * Math.Sin(phase * 2) +
                          0.28 * transient) * envelope;
            }
            else
            {
                // Fast downward air sweep with a tonal tail.
                var frequency = 1250 * Math.Pow(0.045, progress);
                phase += 2 * Math.PI * frequency / SampleRate;
                var noise = random.NextDouble() * 2 - 1;
                filteredNoise += 0.16 * (noise - filteredNoise);
                var attack = Math.Min(1, progress / 0.018);
                var envelope = attack * Math.Pow(1 - progress, 1.18);
                sample = (0.46 * Math.Sin(phase) +
                          0.58 * filteredNoise * (1 - 0.35 * progress)) * envelope;
            }

            sample = Math.Tanh(sample * 1.35) * 0.88;
            writer.Write((short)Math.Clamp(sample * short.MaxValue, short.MinValue, short.MaxValue));
        }

        return stream.ToArray();
    }

    private static byte[] CreateHoverSound()
    {
        const double duration = 0.065;
        var sampleCount = (int)(SampleRate * duration);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + sampleCount * 2);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(sampleCount * 2);

        var phase = 0d;
        for (var index = 0; index < sampleCount; index++)
        {
            var progress = index / (double)sampleCount;
            var frequency = 920 - 390 * progress;
            phase += 2 * Math.PI * frequency / SampleRate;
            var envelope = Math.Min(1, progress / 0.06) * Math.Pow(1 - progress, 2.7);
            var sample = (Math.Sin(phase) + 0.22 * Math.Sin(phase * 2)) * envelope * 0.23;
            writer.Write((short)(sample * short.MaxValue));
        }

        return stream.ToArray();
    }
}
