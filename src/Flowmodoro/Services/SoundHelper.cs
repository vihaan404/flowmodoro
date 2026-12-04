using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Application = System.Windows.Application;

namespace Flowmodoro.Services;

public static class SoundHelper
{
    private static string _soundsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Flowmodoro",
        "Sounds"
    );

    public static string SoundsDirectory => _soundsDirectory;

    public const string WindowsSystemSound = "Windows System Sound";
    public const string CustomSoundOption = "Custom Audio File...";

    public static readonly string[] PresetNames = new[]
    {
        "Clock Tick",
        "Bell Ding",
        "Gentle Chime",
        "Zen Bell",
        "Warm Marimba",
        "Modern Ping",
        "Digital Blip",
        "Alert Pulse",
        WindowsSystemSound,
        CustomSoundOption
    };

    private static MediaPlayer? _mediaPlayer;

    static SoundHelper()
    {
        EnsureInitialized();
    }

    public static void Initialize(string? customDataDir = null)
    {
        if (!string.IsNullOrWhiteSpace(customDataDir))
        {
            _soundsDirectory = Path.Combine(customDataDir, "Sounds");
        }
        else
        {
            _soundsDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Flowmodoro",
                "Sounds"
            );
        }
        EnsureInitialized();
    }

    public static void EnsureInitialized()
    {
        try
        {
            Directory.CreateDirectory(_soundsDirectory);
            EnsurePresetsGenerated();
        }
        catch { }
    }

    public static void Play(string soundName, string? customFilePath, double volume = 0.8)
    {
        if (volume <= 0.001) return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished || !dispatcher.Thread.IsAlive)
            return;

        dispatcher.Invoke(() =>
        {
            try
            {
                // 1. Check if user selected Custom File
                if (soundName == CustomSoundOption && !string.IsNullOrWhiteSpace(customFilePath) && File.Exists(customFilePath))
                {
                    PlayFile(customFilePath, volume);
                    return;
                }

                // 2. Windows System Sound fallback
                if (soundName == WindowsSystemSound)
                {
                    SystemSounds.Asterisk.Play();
                    return;
                }

                // 3. Built-in Preset WAV
                string presetPath = Path.Combine(SoundsDirectory, $"{soundName}.wav");
                if (File.Exists(presetPath))
                {
                    PlayFile(presetPath, volume);
                    return;
                }

                // Fallback default
                SystemSounds.Asterisk.Play();
            }
            catch
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
        });
    }

    private static void PlayFile(string filePath, double volume)
    {
        try
        {
            _mediaPlayer ??= new MediaPlayer();
            _mediaPlayer.Stop();
            _mediaPlayer.Close();
            _mediaPlayer.Open(new Uri(filePath, UriKind.Absolute));
            _mediaPlayer.Volume = Math.Clamp(volume, 0.0, 1.0);
            _mediaPlayer.Play();
        }
        catch
        {
            try
            {
                using var sp = new SoundPlayer(filePath);
                sp.Play();
            }
            catch { }
        }
    }

    private static void EnsurePresetsGenerated()
    {
        // 1. Copy bundled original YAPA sounds from loose Resources folder or embedded resources (single-file exe)
        try
        {
            ExtractBundledSound("tick.wav", Path.Combine(SoundsDirectory, "Clock Tick.wav"));
            ExtractBundledSound("ding.wav", Path.Combine(SoundsDirectory, "Bell Ding.wav"));
        }
        catch { }

        // 2. Synthesize other built-in presets
        GeneratePresetWav("Gentle Chime", GenerateGentleChime());
        GeneratePresetWav("Zen Bell", GenerateZenBell());
        GeneratePresetWav("Warm Marimba", GenerateWarmMarimba());
        GeneratePresetWav("Modern Ping", GenerateModernPing());
        GeneratePresetWav("Digital Blip", GenerateDigitalBlip());
        GeneratePresetWav("Alert Pulse", GenerateAlertPulse());
    }

    private static void ExtractBundledSound(string resourceFileName, string targetPath)
    {
        if (File.Exists(targetPath)) return;

        string bundledPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", resourceFileName);
        if (File.Exists(bundledPath))
        {
            File.Copy(bundledPath, targetPath, true);
            return;
        }

        var assembly = typeof(SoundHelper).Assembly;
        string? resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("." + resourceFileName, StringComparison.OrdinalIgnoreCase));
        if (resourceName == null) return;

        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null) return;

        using var fs = File.Create(targetPath);
        stream.CopyTo(fs);
    }

    private static void GeneratePresetWav(string name, short[] samples)
    {
        string path = Path.Combine(SoundsDirectory, $"{name}.wav");
        if (File.Exists(path)) return;

        byte[] wavBytes = CreatePcmWav(44100, samples);
        File.WriteAllBytes(path, wavBytes);
    }

    // --- PROCEDURAL AUDIO SYNTHESIZERS (44.1 kHz, 16-bit Mono) ---

    // Gentle Chime: Ascending triad (C5 -> E5 -> G5)
    private static short[] GenerateGentleChime()
    {
        int sampleRate = 44100;
        double duration = 0.9;
        int totalSamples = (int)(sampleRate * duration);
        var samples = new short[totalSamples];

        double[] freqs = { 523.25, 659.25, 783.99 }; // C5, E5, G5
        double noteDuration = 0.22;
        int noteSamples = (int)(sampleRate * noteDuration);

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double sampleValue = 0;

            for (int n = 0; n < freqs.Length; n++)
            {
                int noteStart = n * (int)(sampleRate * 0.16);
                if (i >= noteStart)
                {
                    double noteTime = (double)(i - noteStart) / sampleRate;
                    double decay = Math.Exp(-noteTime * 4.5);
                    sampleValue += Math.Sin(2 * Math.PI * freqs[n] * noteTime) * decay * 0.45;
                }
            }

            samples[i] = (short)Math.Clamp((int)(sampleValue * 32767), -32767, 32767);
        }
        return samples;
    }

    // Zen Bell: 432 Hz fundamental with warm harmonic overtone and long resonance
    private static short[] GenerateZenBell()
    {
        int sampleRate = 44100;
        double duration = 1.6;
        int totalSamples = (int)(sampleRate * duration);
        var samples = new short[totalSamples];

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double decay1 = Math.Exp(-t * 2.8);
            double decay2 = Math.Exp(-t * 4.2);

            double fundamental = Math.Sin(2 * Math.PI * 432.0 * t) * decay1 * 0.65;
            double overtone = Math.Sin(2 * Math.PI * 864.0 * t) * decay2 * 0.25;
            double shimmer = Math.Sin(2 * Math.PI * 1296.0 * t) * Math.Exp(-t * 7.0) * 0.1;

            double sampleValue = fundamental + overtone + shimmer;
            samples[i] = (short)Math.Clamp((int)(sampleValue * 32767), -32767, 32767);
        }
        return samples;
    }

    // Warm Marimba: Fast percussive strike with wooden warm chord
    private static short[] GenerateWarmMarimba()
    {
        int sampleRate = 44100;
        double duration = 0.75;
        int totalSamples = (int)(sampleRate * duration);
        var samples = new short[totalSamples];

        double[] freqs = { 392.00, 493.88, 587.33 }; // G4, B4, D5

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double sampleValue = 0;

            for (int n = 0; n < freqs.Length; n++)
            {
                double decay = Math.Exp(-t * 8.0);
                double freq = freqs[n];
                sampleValue += (Math.Sin(2 * Math.PI * freq * t) + 0.3 * Math.Sin(2 * Math.PI * freq * 2.5 * t)) * decay * 0.35;
            }

            samples[i] = (short)Math.Clamp((int)(sampleValue * 32767), -32767, 32767);
        }
        return samples;
    }

    // Modern Ping: Clean crisp droplet
    private static short[] GenerateModernPing()
    {
        int sampleRate = 44100;
        double duration = 0.5;
        int totalSamples = (int)(sampleRate * duration);
        var samples = new short[totalSamples];

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double decay = Math.Exp(-t * 12.0);
            double freq = 987.77 + 200 * Math.Exp(-t * 30.0); // B5 dropping slightly
            double sampleValue = Math.Sin(2 * Math.PI * freq * t) * decay * 0.85;

            samples[i] = (short)Math.Clamp((int)(sampleValue * 32767), -32767, 32767);
        }
        return samples;
    }

    // Digital Blip: 8-bit retro double-chirp
    private static short[] GenerateDigitalBlip()
    {
        int sampleRate = 44100;
        double duration = 0.3;
        int totalSamples = (int)(sampleRate * duration);
        var samples = new short[totalSamples];

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double freq = t < 0.12 ? 659.25 : 880.0; // E5 then A5
            double wave = Math.Sin(2 * Math.PI * freq * t) > 0 ? 0.5 : -0.5; // Square wave style
            double decay = Math.Exp(-(t % 0.12) * 14.0);

            double sampleValue = wave * decay * 0.6;
            samples[i] = (short)Math.Clamp((int)(sampleValue * 32767), -32767, 32767);
        }
        return samples;
    }

    // Alert Pulse: Double warning pulse for Overtime / Drift
    private static short[] GenerateAlertPulse()
    {
        int sampleRate = 44100;
        double duration = 0.65;
        int totalSamples = (int)(sampleRate * duration);
        var samples = new short[totalSamples];

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double sampleValue = 0;

            // Pulse 1: 0.0s to 0.25s at 587 Hz (D5)
            if (t < 0.25)
            {
                double decay = Math.Exp(-t * 9.0);
                sampleValue = Math.Sin(2 * Math.PI * 587.33 * t) * decay * 0.85;
            }
            // Pulse 2: 0.28s to 0.65s at 440 Hz (A4)
            else if (t >= 0.28)
            {
                double t2 = t - 0.28;
                double decay = Math.Exp(-t2 * 8.0);
                sampleValue = Math.Sin(2 * Math.PI * 440.0 * t2) * decay * 0.85;
            }

            samples[i] = (short)Math.Clamp((int)(sampleValue * 32767), -32767, 32767);
        }
        return samples;
    }

    private static byte[] CreatePcmWav(int sampleRate, short[] samples)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        int byteRate = sampleRate * 2;
        int dataSize = samples.Length * 2;

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataSize);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16); // Subchunk1Size for PCM
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write((short)2); // BlockAlign
        bw.Write((short)16); // BitsPerSample
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataSize);

        foreach (var sample in samples)
        {
            bw.Write(sample);
        }

        return ms.ToArray();
    }
}
