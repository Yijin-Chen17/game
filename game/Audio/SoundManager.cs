using Godot;
using System;
using System.Collections.Generic;

namespace Tide.Client.Audio;

public enum SfxKind
{
    UiClick,
    PaperFlip,
    TelegramBeep,
    SealStamp,
    WarningBell,
    DayTick,
    VictoryChord,
    BureauSwitch,
    ProjectBuilt
}

/// <summary>
/// Zero-asset procedural audio engine synthesizing crisp 1936 telegraph/war-room soundscapes
/// directly into in-memory 16-bit PCM AudioStreamWav buffers.
/// Automatically silent in headless mode (--smoke) to guarantee zero errors or audio warnings.
/// </summary>
public sealed partial class SoundManager : Node
{
    private const int SampleRate = 22050;
    private readonly Dictionary<SfxKind, AudioStreamWav> bank = new();
    private readonly List<AudioStreamPlayer> pool = [];
    private int poolCursor;
    private bool headless;

    public bool Muted { get; private set; }
    public float MasterVolumeDb { get; set; } = -6f;

    public override void _Ready()
    {
        headless = DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase);
        if (headless) return;

        bank[SfxKind.UiClick] = SynthUiClick();
        bank[SfxKind.PaperFlip] = SynthPaperFlip();
        bank[SfxKind.TelegramBeep] = SynthTelegramBeep();
        bank[SfxKind.SealStamp] = SynthSealStamp();
        bank[SfxKind.WarningBell] = SynthWarningBell();
        bank[SfxKind.DayTick] = SynthDayTick();
        bank[SfxKind.VictoryChord] = SynthVictoryChord();
        bank[SfxKind.BureauSwitch] = SynthBureauSwitch();
        bank[SfxKind.ProjectBuilt] = SynthProjectBuilt();

        for (int i = 0; i < 6; i++)
        {
            var p = new AudioStreamPlayer { VolumeDb = MasterVolumeDb };
            AddChild(p);
            pool.Add(p);
        }
    }

    public bool ToggleMute()
    {
        Muted = !Muted;
        if (!Muted) Play(SfxKind.UiClick, -2f);
        return Muted;
    }

    public void Play(SfxKind kind, float dbOffset = 0f)
    {
        if (headless || Muted || !bank.TryGetValue(kind, out var stream) || pool.Count == 0) return;
        var player = pool[poolCursor];
        poolCursor = (poolCursor + 1) % pool.Count;
        player.Stream = stream;
        player.VolumeDb = MasterVolumeDb + dbOffset;
        player.Play();
    }

    private static AudioStreamWav BuildWav(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float clamped = Math.Clamp(samples[i], -1f, 1f);
            short val = (short)(clamped * 32767f);
            bytes[i * 2] = (byte)(val & 0xFF);
            bytes[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            Data = bytes
        };
    }

    private static AudioStreamWav SynthUiClick()
    {
        int n = (int)(SampleRate * 0.055);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Exp(-t * 85f);
            buf[i] = env * (0.36f * MathF.Sin(2f * MathF.PI * 1020f * t) + 0.16f * MathF.Sin(2f * MathF.PI * 2040f * t));
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthDayTick()
    {
        int n = (int)(SampleRate * 0.035);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Exp(-t * 140f);
            buf[i] = env * 0.18f * MathF.Sin(2f * MathF.PI * 760f * t);
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthPaperFlip()
    {
        int n = (int)(SampleRate * 0.12);
        var buf = new float[n];
        var rng = new Random(1936);
        float prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float norm = i / (float)n;
            float env = MathF.Sin(norm * MathF.PI) * 0.24f;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float filtered = 0.72f * prev + 0.28f * white;
            prev = filtered;
            buf[i] = env * filtered;
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthTelegramBeep()
    {
        int n = (int)(SampleRate * 0.28);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            bool dit1 = t >= 0.00f && t < 0.055f;
            bool dit2 = t >= 0.085f && t < 0.140f;
            bool dah = t >= 0.175f && t < 0.265f;
            if (!dit1 && !dit2 && !dah) continue;
            float localT = dit1 ? t : dit2 ? t - 0.085f : t - 0.175f;
            float dur = dah ? 0.09f : 0.055f;
            float attack = Math.Clamp(localT / 0.006f, 0f, 1f);
            float release = Math.Clamp((dur - localT) / 0.01f, 0f, 1f);
            buf[i] = 0.22f * attack * release * MathF.Sin(2f * MathF.PI * 880f * t);
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthSealStamp()
    {
        int n = (int)(SampleRate * 0.16);
        var buf = new float[n];
        var rng = new Random(1937);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Exp(-t * 28f);
            float freq = 145f - 70f * Math.Clamp(t / 0.12f, 0f, 1f);
            float thud = 0.65f * MathF.Sin(2f * MathF.PI * freq * t);
            float crack = MathF.Exp(-t * 95f) * 0.28f * (float)(rng.NextDouble() * 2.0 - 1.0);
            buf[i] = env * (thud + crack);
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthWarningBell()
    {
        int n = (int)(SampleRate * 0.42);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env1 = MathF.Exp(-t * 6.5f);
            float bell = MathF.Sin(2f * MathF.PI * 523.25f * t) + 0.45f * MathF.Sin(2f * MathF.PI * 1046.5f * t);
            float chime2 = t >= 0.14f ? MathF.Exp(-(t - 0.14f) * 7f) * MathF.Sin(2f * MathF.PI * 440f * (t - 0.14f)) : 0f;
            buf[i] = 0.22f * (env1 * bell + 0.85f * chime2);
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthVictoryChord()
    {
        int n = (int)(SampleRate * 0.95);
        var buf = new float[n];
        float[] freqs = [261.63f, 329.63f, 392.00f, 523.25f]; // C major warm chord
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float sum = 0f;
            for (int f = 0; f < freqs.Length; f++)
            {
                float start = f * 0.055f;
                if (t < start) continue;
                float lt = t - start;
                float env = Math.Clamp(lt / 0.04f, 0f, 1f) * MathF.Exp(-lt * 2.2f);
                sum += env * 0.16f * MathF.Sin(2f * MathF.PI * freqs[f] * lt);
            }
            buf[i] = sum;
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthBureauSwitch()
    {
        int n = (int)(SampleRate * 0.085);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Exp(-t * 48f);
            buf[i] = env * (0.28f * MathF.Sin(2f * MathF.PI * 392f * t) + 0.18f * MathF.Sin(2f * MathF.PI * 587.33f * t));
        }
        return BuildWav(buf);
    }

    private static AudioStreamWav SynthProjectBuilt()
    {
        int n = (int)(SampleRate * 0.55);
        var buf = new float[n];
        float[] notes = [329.63f, 392.00f, 523.25f];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float s = 0f;
            for (int k = 0; k < notes.Length; k++)
            {
                float start = k * 0.075f;
                if (t < start) continue;
                float lt = t - start;
                float env = Math.Clamp(lt / 0.025f, 0f, 1f) * MathF.Exp(-lt * 3.8f);
                s += env * 0.22f * MathF.Sin(2f * MathF.PI * notes[k] * lt);
            }
            buf[i] = s;
        }
        return BuildWav(buf);
    }
}
