using Godot;
using System;
using System.Collections.Generic;

namespace Tide.Client.UI;

public enum FeedbackTone
{
    Success,
    Info,
    Warning,
    Error
}

/// <summary>
/// Global non-blocking floating toast notification stack and lightweight procedural
/// mechanical-brass UI audio synthesizer for 《潮汐 1936》.
/// </summary>
public sealed partial class ActionFeedbackHub : Control
{
    private const int MaxToasts = 3;
    private const float ToastLifetime = 2.8f;
    private const float SlideInDuration = 0.20f;
    private const float FadeOutDuration = 0.40f;
    private const float ToastX = 510f;
    private const float BaseY = 108f;
    private const float ToastWidth = 580f;
    private const float ToastGap = 10f;
    private const float MixRate = 22050f;

    private sealed class ActiveToast
    {
        public required Panel Root;
        public required ColorRect ProgressBar;
        public float Age;
        public float Height;
        public float CurrentY;
        public float TargetY;
        public float ProgressWidth;
    }

    private readonly Font font;
    private readonly List<ActiveToast> activeToasts = [];

    private AudioStreamPlayer? audioPlayer;
    private AudioStreamGenerator? audioGenerator;
    private bool audioUnavailable;

    public bool SoundEnabled { get; set; } = true;

    public ActionFeedbackHub(Font font)
    {
        this.font = font;
        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 95;
        MouseFilter = MouseFilterEnum.Ignore;
        InitAudioSafely();
    }

    public void Push(string message, FeedbackTone tone = FeedbackTone.Success, bool playSound = true)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        // Enforce max concurrent toasts by evicting the oldest entry.
        while (activeToasts.Count >= MaxToasts)
        {
            var oldest = activeToasts[0];
            activeToasts.RemoveAt(0);
            if (IsInstanceValid(oldest.Root))
                oldest.Root.QueueFree();
        }

        string clean = message.Trim();
        int estimatedLines = Math.Clamp((int)Math.Ceiling(clean.Length / 32.0), 1, 3);
        float toastHeight = estimatedLines switch
        {
            1 => 46f,
            2 => 60f,
            _ => 76f
        };

        (Color accent, Color bgTint, string badge) = tone switch
        {
            FeedbackTone.Success => (ThemeTokens.Mint, new Color("0c272bf4"), "✓"),
            FeedbackTone.Info => (ThemeTokens.Gold, new Color("0d252af4"), "◆"),
            FeedbackTone.Warning => (ThemeTokens.Amber, new Color("22231bf4"), "!"),
            FeedbackTone.Error => (ThemeTokens.Alert, new Color("291819f4"), "✕"),
            _ => (ThemeTokens.Gold, new Color("0d252af4"), "◆")
        };

        float targetY = ComputeNextTargetY();
        var panel = new Panel
        {
            Position = new Vector2(ToastX, targetY - 18f),
            Size = new Vector2(ToastWidth, toastHeight),
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f)
        };
        panel.AddThemeStyleboxOverride(
            "panel",
            ThemeTokens.MakePanel(
                bgTint,
                new Color(accent.R, accent.G, accent.B, 0.72f),
                radius: 6,
                borderWidth: 1,
                shadowSize: 12,
                shadowOffset: new Vector2(0, 4)));
        AddChild(panel);

        // Left colored accent bar
        panel.AddChild(new ColorRect
        {
            Position = new Vector2(1, 2),
            Size = new Vector2(5, toastHeight - 4),
            Color = accent,
            MouseFilter = MouseFilterEnum.Ignore
        });

        // Badge pill
        var badgePanel = new Panel
        {
            Position = new Vector2(16, (toastHeight - 26f) * 0.5f),
            Size = new Vector2(26, 26),
            MouseFilter = MouseFilterEnum.Ignore
        };
        badgePanel.AddThemeStyleboxOverride(
            "panel",
            ThemeTokens.MakeFlat(
                new Color(accent.R, accent.G, accent.B, 0.20f),
                new Color(accent.R, accent.G, accent.B, 0.78f),
                radius: 13,
                borderWidth: 1));
        panel.AddChild(badgePanel);

        ThemeTokens.MakeLabel(
            badgePanel,
            badge,
            0,
            -1,
            26,
            26,
            14,
            accent,
            font,
            HorizontalAlignment.Center,
            VerticalAlignment.Center);

        // Message body
        ThemeTokens.MakeLabel(
            panel,
            clean,
            52,
            6,
            (int)(ToastWidth - 68),
            (int)(toastHeight - 14),
            13,
            ThemeTokens.PaperLight,
            font,
            HorizontalAlignment.Left,
            VerticalAlignment.Center,
            wrap: true);

        // Subtle lifetime progress bar along bottom edge
        float progressWidth = ToastWidth - 12f;
        var progress = new ColorRect
        {
            Position = new Vector2(6, toastHeight - 3),
            Size = new Vector2(progressWidth, 2),
            Color = new Color(accent.R, accent.G, accent.B, 0.55f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        panel.AddChild(progress);

        activeToasts.Add(new ActiveToast
        {
            Root = panel,
            ProgressBar = progress,
            Age = 0f,
            Height = toastHeight,
            CurrentY = targetY - 18f,
            TargetY = targetY,
            ProgressWidth = progressWidth
        });

        ReflowTargets();

        if (playSound && SoundEnabled)
            PlayTone(tone);
    }

    public void PlayTone(FeedbackTone tone)
    {
        if (!SoundEnabled || audioUnavailable) return;

        try
        {
            string driver = AudioServer.GetDriverName();
            if (string.IsNullOrEmpty(driver)
                || driver.Equals("Dummy", StringComparison.OrdinalIgnoreCase))
            {
                audioUnavailable = true;
                return;
            }

            if (audioPlayer == null || audioGenerator == null)
                InitAudioSafely();
            if (audioPlayer == null || audioGenerator == null || audioUnavailable)
                return;

            if (!audioPlayer.IsInsideTree())
                return;

            audioPlayer.Stop();
            audioPlayer.Play();

            if (audioPlayer.GetStreamPlayback() is not AudioStreamGeneratorPlayback playback)
                return;

            int available = playback.GetFramesAvailable();
            if (available <= 0)
                return;

            Vector2[] buffer = SynthesizeTone(tone, available);
            if (buffer.Length > 0)
                playback.PushBuffer(buffer);
        }
        catch
        {
            // Headless or dummy-audio environments must never fail or spam warnings.
            audioUnavailable = true;
        }
    }

    public override void _Process(double delta)
    {
        if (activeToasts.Count == 0) return;

        float dt = (float)delta;
        bool removedAny = false;

        for (int i = activeToasts.Count - 1; i >= 0; i--)
        {
            var toast = activeToasts[i];
            toast.Age += dt;

            if (toast.Age >= ToastLifetime || !IsInstanceValid(toast.Root))
            {
                if (IsInstanceValid(toast.Root))
                    toast.Root.QueueFree();
                activeToasts.RemoveAt(i);
                removedAny = true;
                continue;
            }

            float alpha;
            float slideOffset = 0f;

            if (toast.Age < SlideInDuration)
            {
                float t = toast.Age / SlideInDuration;
                float easeOut = 1f - MathF.Pow(1f - t, 3f);
                alpha = easeOut;
                slideOffset = (1f - easeOut) * -14f;
            }
            else if (toast.Age > ToastLifetime - FadeOutDuration)
            {
                float t = (toast.Age - (ToastLifetime - FadeOutDuration)) / FadeOutDuration;
                alpha = MathF.Max(0f, 1f - t);
                slideOffset = -t * 10f;
            }
            else
            {
                alpha = 1f;
            }

            toast.CurrentY = Mathf.Lerp(toast.CurrentY, toast.TargetY, MathF.Min(1f, dt * 14f));
            toast.Root.Position = new Vector2(ToastX, toast.CurrentY + slideOffset);
            toast.Root.Modulate = new Color(1f, 1f, 1f, alpha);

            float remaining = MathF.Max(0f, 1f - toast.Age / ToastLifetime);
            toast.ProgressBar.Size = new Vector2(toast.ProgressWidth * remaining, 2f);
        }

        if (removedAny)
            ReflowTargets();
    }

    private float ComputeNextTargetY()
    {
        float y = BaseY;
        for (int i = 0; i < activeToasts.Count; i++)
            y += activeToasts[i].Height + ToastGap;
        return y;
    }

    private void ReflowTargets()
    {
        float y = BaseY;
        for (int i = 0; i < activeToasts.Count; i++)
        {
            activeToasts[i].TargetY = y;
            y += activeToasts[i].Height + ToastGap;
        }
    }

    private void InitAudioSafely()
    {
        try
        {
            string driver = AudioServer.GetDriverName();
            if (string.IsNullOrEmpty(driver)
                || driver.Equals("Dummy", StringComparison.OrdinalIgnoreCase))
            {
                audioUnavailable = true;
                return;
            }

            audioGenerator = new AudioStreamGenerator
            {
                MixRate = MixRate,
                BufferLength = 0.30f
            };
            audioPlayer = new AudioStreamPlayer
            {
                Stream = audioGenerator,
                VolumeDb = -8f
            };
            AddChild(audioPlayer);
        }
        catch
        {
            audioUnavailable = true;
        }
    }

    private static Vector2[] SynthesizeTone(FeedbackTone tone, int maxFrames)
    {
        float duration = tone switch
        {
            FeedbackTone.Success => 0.19f,
            FeedbackTone.Info => 0.10f,
            FeedbackTone.Warning => 0.18f,
            FeedbackTone.Error => 0.19f,
            _ => 0.12f
        };

        int count = Math.Min(maxFrames, (int)(duration * MixRate));
        var frames = new Vector2[count];

        for (int i = 0; i < count; i++)
        {
            float t = i / MixRate;
            float sample = tone switch
            {
                FeedbackTone.Success => SampleBrassChime(t),
                FeedbackTone.Info => SampleMechanicalClick(t),
                FeedbackTone.Warning => SampleWarningBell(t),
                FeedbackTone.Error => SampleErrorDoubleBlip(t),
                _ => SampleMechanicalClick(t)
            };

            // Gentle master safety limiter to guarantee soft pleasant output
            sample = Math.Clamp(sample * 0.22f, -0.35f, 0.35f);
            frames[i] = new Vector2(sample, sample);
        }

        return frames;
    }

    private static float Envelope(float localT, float attack, float decayRate)
    {
        if (localT < 0f) return 0f;
        float att = attack > 0f ? MathF.Min(1f, localT / attack) : 1f;
        return att * MathF.Exp(-localT * decayRate);
    }

    private static float SampleBrassChime(float t)
    {
        // Pleasant upward C5 -> E5 warm mechanical-brass chime
        float n1 = Envelope(t, 0.004f, 22f)
            * (MathF.Sin(MathF.Tau * 523.25f * t) + 0.24f * MathF.Sin(MathF.Tau * 1046.50f * t));
        float t2 = t - 0.055f;
        float n2 = Envelope(t2, 0.004f, 18f)
            * (MathF.Sin(MathF.Tau * 659.25f * MathF.Max(0f, t2))
               + 0.20f * MathF.Sin(MathF.Tau * 1318.50f * MathF.Max(0f, t2)));
        return 0.65f * n1 + 0.72f * n2;
    }

    private static float SampleMechanicalClick(float t)
    {
        // Crisp brass detent click followed by a gentle short bell tap
        float click = Envelope(t, 0.001f, 180f) * MathF.Sin(MathF.Tau * 1380f * t) * 0.55f;
        float ping = Envelope(t, 0.003f, 34f)
            * (MathF.Sin(MathF.Tau * 698.46f * t) + 0.18f * MathF.Sin(MathF.Tau * 1396.92f * t)) * 0.75f;
        return click + ping;
    }

    private static float SampleWarningBell(float t)
    {
        // Muted downward Bb4 -> G4 brass caution chime
        float n1 = Envelope(t, 0.004f, 24f) * MathF.Sin(MathF.Tau * 466.16f * t);
        float t2 = t - 0.068f;
        float n2 = Envelope(t2, 0.005f, 19f) * MathF.Sin(MathF.Tau * 392.00f * MathF.Max(0f, t2));
        return 0.65f * n1 + 0.70f * n2;
    }

    private static float SampleErrorDoubleBlip(float t)
    {
        // Soft damped double-blip without harsh buzzing
        float p1 = t < 0.072f
            ? Envelope(t, 0.004f, 32f) * (MathF.Sin(MathF.Tau * 293.66f * t) + 0.22f * MathF.Sin(MathF.Tau * 220f * t))
            : 0f;
        float t2 = t - 0.095f;
        float p2 = t2 >= 0f
            ? Envelope(t2, 0.004f, 28f) * (MathF.Sin(MathF.Tau * 246.94f * t2) + 0.20f * MathF.Sin(MathF.Tau * 196f * t2))
            : 0f;
        return 0.75f * (p1 + p2);
    }
}
