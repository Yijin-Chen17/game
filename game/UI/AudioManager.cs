using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Tide.Client.UI;

public enum SfxKind
{
    Click,
    Stamp,
    Telegraph,
    Alert,
    WarHorn,
    Victory,
    Paper,
    Error
}

public sealed record UserSettings(
    bool SoundEnabled = true,
    float MasterVolume = 0.85f,
    float MusicVolume = 0.40f,
    float SfxVolume = 0.80f,
    bool AutoPauseOnEvent = true,
    bool AutoPauseOnBattle = true,
    bool MapAnimations = true,
    bool Fullscreen = false)
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static UserSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(path), JsonOpts);
                if (loaded != null) return loaded;
            }
        }
        catch { /* fallback to defaults on corrupt file */ }
        return new UserSettings();
    }

    public void Save(string path)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOpts));
        }
        catch { /* ignore read-only environments */ }
    }
}

/// <summary>
/// Multi-track procedural PCM audio engine:
/// - Warm looping historical ambient soundscape (peace vs tension mood)
/// - 8 distinct foley/mechanical SFX (brass click, stamp, Morse telegraph, war horn, alert, victory, paper, error)
/// Zero external copyrighted assets; safe no-op in headless/Dummy audio environments.
/// </summary>
public sealed partial class AudioManager : Node
{
    private const int SampleRate = 22050;
    private readonly Dictionary<SfxKind, AudioStreamWav> sfxBank = new();
    private AudioStreamPlayer? musicPlayer;
    private AudioStreamPlayer? sfxPlayerA;
    private AudioStreamPlayer? sfxPlayerB;
    private bool useSlotB;
    private bool unavailable;
    private UserSettings settings = new();

    public UserSettings Settings => settings;

    public override void _Ready()
    {
        InitIfAvailable();
    }

    public void ApplySettings(UserSettings next)
    {
        settings = next;
        ApplyVolumes();
    }

    public void SetWarMood(bool atWar)
    {
        if (unavailable || musicPlayer == null) return;
        musicPlayer.PitchScale = atWar ? 0.94f : 1.0f;
    }

    public void Play(SfxKind kind)
    {
        if (unavailable || !settings.SoundEnabled || settings.MasterVolume <= 0.01f || settings.SfxVolume <= 0.01f)
            return;
        if (!sfxBank.TryGetValue(kind, out var clip)) return;
        var player = useSlotB ? sfxPlayerB : sfxPlayerA;
        useSlotB = !useSlotB;
        if (player == null || !player.IsInsideTree()) return;
        player.Stream = clip;
        player.VolumeDb = LinearToDb(settings.MasterVolume * settings.SfxVolume);
        player.Play();
    }

    private void InitIfAvailable()
    {
        try
        {
            string driver = AudioServer.GetDriverName();
            if (string.IsNullOrEmpty(driver) || driver.Equals("Dummy", StringComparison.OrdinalIgnoreCase))
            {
                unavailable = true;
                return;
            }

            sfxBank[SfxKind.Click] = BuildClick();
            sfxBank[SfxKind.Stamp] = BuildStamp();
            sfxBank[SfxKind.Telegraph] = BuildTelegraph();
            sfxBank[SfxKind.Alert] = BuildAlert();
            sfxBank[SfxKind.WarHorn] = BuildWarHorn();
            sfxBank[SfxKind.Victory] = BuildVictory();
            sfxBank[SfxKind.Paper] = BuildPaper();
            sfxBank[SfxKind.Error] = BuildError();

            musicPlayer = new AudioStreamPlayer { Stream = BuildAmbientLoop(), Autoplay = false };
            sfxPlayerA = new AudioStreamPlayer();
            sfxPlayerB = new AudioStreamPlayer();
            AddChild(musicPlayer);
            AddChild(sfxPlayerA);
            AddChild(sfxPlayerB);
            ApplyVolumes();
        }
        catch
        {
            unavailable = true;
        }
    }

    private void ApplyVolumes()
    {
        if (unavailable || musicPlayer == null) return;
        float effMusic = settings.SoundEnabled ? settings.MasterVolume * settings.MusicVolume : 0f;
        if (effMusic <= 0.01f)
        {
            if (musicPlayer.Playing) musicPlayer.Stop();
        }
        else
        {
            musicPlayer.VolumeDb = LinearToDb(effMusic * 0.45f);
            if (!musicPlayer.Playing) musicPlayer.Play();
        }
    }

    private static float LinearToDb(float linear) =>
        linear <= 0.0001f ? -80f : 20f * MathF.Log10(Math.Clamp(linear, 0.0001f, 1.0f));

    private static AudioStreamWav ToWav(float[] samples, bool loop = false)
    {
        byte[] pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)Math.Clamp((int)(samples[i] * 32767f), -32767, 32767);
            pcm[i * 2] = (byte)(v & 0xFF);
            pcm[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Data = pcm,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = 0,
            LoopEnd = samples.Length
        };
    }

    private static AudioStreamWav BuildAmbientLoop()
    {
        // 12-second seamless dark-orchestral D-minor/Dorian warm harmonic bed
        const float dur = 12.0f;
        int n = (int)(SampleRate * dur);
        var buf = new float[n];
        // Frequencies chosen with integer cycle counts over 12s for click-free looping
        float[] freqs = [73.5f, 110.25f, 147.0f, 174.5f, 220.5f];
        float[] amps = [0.24f, 0.16f, 0.14f, 0.08f, 0.07f];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float breath = 0.72f + 0.28f * MathF.Sin(2f * MathF.PI * t / dur);
            float slow2 = 0.80f + 0.20f * MathF.Cos(4f * MathF.PI * t / dur);
            float s = 0f;
            for (int k = 0; k < freqs.Length; k++)
            {
                float mod = k % 2 == 0 ? breath : slow2;
                s += MathF.Sin(2f * MathF.PI * freqs[k] * t) * amps[k] * mod;
            }
            buf[i] = MathF.Tanh(s * 0.75f) * 0.55f;
        }
        return ToWav(buf, loop: true);
    }

    private static AudioStreamWav BuildClick()
    {
        int n = (int)(SampleRate * 0.038f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Exp(-t * 95f);
            float s = MathF.Sin(2f * MathF.PI * 460f * t) * 0.55f + MathF.Sin(2f * MathF.PI * 1120f * t) * 0.30f;
            buf[i] = s * env * 0.35f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildStamp()
    {
        int n = (int)(SampleRate * 0.17f);
        var buf = new float[n];
        uint rng = 193601u;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float thud = MathF.Sin(2f * MathF.PI * (140f - 70f * t / 0.17f) * t) * MathF.Exp(-t * 24f);
            rng = rng * 1664525u + 1013904223u;
            float noise = ((rng >> 16) / 32768f - 1f) * MathF.Exp(-t * 65f) * 0.22f;
            buf[i] = (thud * 0.72f + noise) * 0.52f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildTelegraph()
    {
        // Classic 3-pulse Morse cadence (dit - dit - dah)
        int n = (int)(SampleRate * 0.28f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float gate = (t is >= 0.00f and < 0.045f) || (t is >= 0.075f and < 0.120f) || (t is >= 0.155f and < 0.255f) ? 1f : 0f;
            float env = gate * (1f - MathF.Exp(-t * 140f));
            float tone = MathF.Sin(2f * MathF.PI * 740f * t) * 0.7f + MathF.Sin(2f * MathF.PI * 1480f * t) * 0.15f;
            buf[i] = tone * env * 0.26f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildAlert()
    {
        int n = (int)(SampleRate * 0.32f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float f = t < 0.14f ? 523.25f : 440f;
            float lt = t < 0.14f ? t : t - 0.14f;
            float env = MathF.Exp(-lt * 11f) * MathF.Min(1f, lt / 0.008f);
            buf[i] = (MathF.Sin(2f * MathF.PI * f * t) * 0.65f + MathF.Sin(2f * MathF.PI * f * 1.5f * t) * 0.25f) * env * 0.36f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildWarHorn()
    {
        int n = (int)(SampleRate * 0.46f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Min(1f, t / 0.06f) * MathF.Exp(-MathF.Max(0f, t - 0.18f) * 6.5f);
            float s = MathF.Sin(2f * MathF.PI * 110f * t) * 0.55f
                    + MathF.Sin(2f * MathF.PI * 165f * t) * 0.32f
                    + MathF.Sin(2f * MathF.PI * 220f * t) * 0.18f;
            buf[i] = MathF.Tanh(s * 1.3f) * env * 0.45f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildVictory()
    {
        int n = (int)(SampleRate * 0.44f);
        var buf = new float[n];
        float[] notes = [392f, 493.88f, 587.33f];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int idx = Math.Min(2, (int)(t / 0.12f));
            float lt = t - idx * 0.12f;
            float env = MathF.Min(1f, lt / 0.012f) * MathF.Exp(-lt * 7.5f);
            float f = notes[idx];
            buf[i] = (MathF.Sin(2f * MathF.PI * f * t) * 0.65f + MathF.Sin(2f * MathF.PI * f * 2f * t) * 0.22f) * env * 0.36f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildPaper()
    {
        int n = (int)(SampleRate * 0.085f);
        var buf = new float[n];
        uint rng = 77319u;
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            rng = rng * 1664525u + 1013904223u;
            float w = (rng >> 16) / 32768f - 1f;
            lp = lp * 0.72f + w * 0.28f;
            float env = MathF.Sin(MathF.PI * t / 0.085f);
            buf[i] = lp * env * 0.22f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav BuildError()
    {
        int n = (int)(SampleRate * 0.15f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Exp(-t * 22f);
            buf[i] = MathF.Sin(2f * MathF.PI * 195f * t) * env * 0.35f;
        }
        return ToWav(buf);
    }
}
