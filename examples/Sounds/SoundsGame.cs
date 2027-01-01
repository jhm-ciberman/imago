using System;
using System.Numerics;
using Imago;
using Imago.Audio;
using Imago.Graphics3D;
using Imago.Graphics3D.Materials;
using Imago.Graphics3D.Meshes;
using Imago.Graphics3D.SceneGraph;
using Imago.Graphics3D.SceneGraph.Cameras;
using Imago.Graphics3D.SceneGraph.Nodes;
using Imago.Input;
using Imago.Support.Drawing;
using Imago.Support.Numerics;
using NeoVeldrid;
using Texture = Imago.Textures.Texture;

namespace Sounds;

internal sealed class SoundsGame : Game, IDisposable
{
    private static void Main()
    {
        Application.Configure<SoundsGame>()
            .WithTitle("Imago Sounds - Space: bell, M: music, W: wall, R: echo, P: pause")
            .WithModules([new Graphics3DModule(), new AudioModule()])
            .Run();
    }

    private const int _sampleRate = 48000;

    private const float _orbitRadius = 6f;

    private readonly AudioManager _audio;

    private readonly SoundGroup _musicGroup;

    private readonly SoundGroup _worldGroup;

    private readonly Sound _bell;

    private readonly SoundOptions _bellOptions;

    private readonly SoundSource _music;

    private readonly SoundSource _hum;

    private readonly RenderNode3D _cube;

    private float _angle;

    public SoundsGame(AudioManager audio)
    {
        this._audio = audio;

        this._musicGroup = audio.CreateGroup();
        this._worldGroup = audio.CreateGroup();
        this._musicGroup.Ducking = new Ducking(this._worldGroup) { Threshold = 0.15f };

        this._bell = CreateBell();
        this._bellOptions = new SoundOptions { Group = this._worldGroup };

        this._music = audio.CreateSource(CreateMusic(), new SoundOptions { Group = this._musicGroup, Volume = 0.3f });
        this._music.IsLooping = true;

        this._hum = audio.CreateSource(CreateHum(), new SoundOptions { Group = this._worldGroup, Volume = 0.3f });
        this._hum.IsLooping = true;
        this._hum.Position = Vector3.Zero;

        var scene = new Scene3DLayer
        {
            Root = new Node3D { Name = "Root" },
        };

        var camera = new PerspectiveCamera
        {
            Position = new Vector3(0f, 3f, -5f),
        };
        camera.LookAt(new Vector3(0f, 0.5f, 3f));
        scene.Camera = camera;

        audio.Listener.Position = camera.Position;
        audio.Listener.Right = camera.Right;

        var material = Material.Create<StandardMaterial>();
        material.Texture = Texture.White;

        var floor = new RenderNode3D(new PrimitiveMeshBuilder().AddPlane(30f, 30f).BuildMesh())
        {
            Name = "Floor",
            Material = material,
            AlbedoColor = new ColorF(0.40f, 0.50f, 0.35f, 1f),
        };
        scene.Root.AddChild(floor);

        this._cube = new RenderNode3D(new PrimitiveMeshBuilder().AddBox(1f, 1f, 1f).BuildMesh())
        {
            Name = "Cube",
            Material = material,
            AlbedoColor = new ColorF(0.90f, 0.40f, 0.20f, 1f),
        };
        scene.Root.AddChild(this._cube);

        this.Application.Stage.AddLayer(scene);
        this.Application.Input.KeyPressed += this.Input_KeyPressed;

        this._hum.Play();
        this._music.Play(fadeIn: 2f);
    }

    protected override void Update(float deltaTime)
    {
        if (this._worldGroup.IsPaused) return;

        this._angle += deltaTime;
        this._cube.Position = new Vector3(
            MathF.Cos(this._angle) * _orbitRadius,
            0.5f,
            MathF.Sin(this._angle) * _orbitRadius + 3f
        );
        this._hum.Position = this._cube.Position;
    }

    private void Input_KeyPressed(object? sender, KeyboardEventArgs e)
    {
        if (e.IsRepeat) return;

        switch (e.Key)
        {
            case Key.Space:
                float pitch = Random.Shared.NextSingle(0.8f, 1.2f);
                this._audio.PlayAt(this._bell, this._cube.Position, this._bellOptions with { Pitch = pitch });
                break;

            case Key.M when this._music.IsPaused:
                this._music.Resume();
                break;

            case Key.M:
                this._music.Pause();
                break;

            case Key.W:
                this._worldGroup.LowPass = this._worldGroup.LowPass == null ? 600f : null;
                break;

            case Key.R:
                this._worldGroup.Reverb = this._worldGroup.Reverb == null ? new Reverb { Duration = 3f } : null;
                break;

            case Key.P when this._worldGroup.IsPaused:
                this._worldGroup.Resume();
                break;

            case Key.P:
                this._worldGroup.Pause();
                break;
        }
    }

    public void Dispose()
    {
        this._music.Dispose();
        this._hum.Dispose();
        this._cube.Dispose();
    }

    private static Sound CreateBell()
    {
        return CreateSound(1.5f, time =>
        {
            float tone = Sine(880f, time) + 0.5f * Sine(1760f, time) + 0.25f * Sine(2640f, time);
            return 0.5f * tone * MathF.Exp(-4f * time);
        });
    }

    private static Sound CreateHum()
    {
        return CreateSound(1f, time =>
        {
            float tremolo = 0.75f + 0.25f * Sine(4f, time);
            return 0.3f * tremolo * (Sine(110f, time) + Sine(220f, time) + 0.5f * Sine(440f, time));
        });
    }

    private static Sound CreateMusic()
    {
        float[] notes = [261.63f, 329.63f, 392f, 523.25f, 392f, 329.63f, 293.66f, 392f];
        const float noteDuration = 0.4f;

        return CreateSound(notes.Length * noteDuration, time =>
        {
            int index = Math.Min((int)(time / noteDuration), notes.Length - 1);
            float noteTime = time - index * noteDuration;
            float volume = MathF.Min(1f, noteTime * 100f) * MathF.Exp(-6f * noteTime);
            return volume * (Sine(notes[index], noteTime) + 0.3f * Sine(notes[index] * 2f, noteTime));
        });
    }

    private static Sound CreateSound(float duration, Func<float, float> getSample)
    {
        float[] samples = new float[(int)(duration * _sampleRate)];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = getSample((float)i / _sampleRate);
        }

        return new Sound(samples, _sampleRate);
    }

    private static float Sine(float frequency, float time)
    {
        return MathF.Sin(time * frequency * MathF.Tau);
    }
}
