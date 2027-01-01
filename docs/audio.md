# Audio

- [Introduction](#introduction)
- [Setup](#setup)
- [Loading Sounds](#loading-sounds)
    - [Music](#music)
- [Playing a Sound](#playing-a-sound)
    - [Sound Options](#sound-options)
- [Sounds in the World](#sounds-in-the-world)
    - [2D Games](#2d-games)
- [Controlling a Sound](#controlling-a-sound)
- [Groups](#groups)
    - [Pausing the Game](#pausing-the-game)
    - [Effects](#effects)
- [Cuts in the Sound](#cuts-in-the-sound)
- [Scenarios](#scenarios)


## Introduction

The `Imago.Audio` module plays sounds and music. It has sounds with a position in the world, groups with their own volume, pause, and a few effects.

There are two ways to play a sound:

- **Play and forget:** call `Play` or `PlayAt`. Use it for short sounds, like a click or a hammer.
- **Control it later:** call `CreateSource`. Use it for music, and for sounds that loop or move, like a fire or a cart.


## Setup

Add the module to your application:

```csharp
Application.Configure<MyGame>()
    .WithModules([new Graphics3DModule(), new AudioModule()])
    .Run();
```

The `AudioManager` is a service, so your game can take it as a constructor parameter. You can also get it from `Application.Audio`.


## Loading Sounds

Load a sound like any other [asset](assets.md):

```csharp
var hammerSound = assets.Load<Sound>("sounds/hammer.ogg");
```

OGG, WAV, MP3, FLAC and Opus files work. These are the options:

| Option | What it does |
|---|---|
| `stream=true` | Reads the file from disk while it plays |
| `mono=true` | Mixes all the channels into one. Use it when a stereo file plays at a position in the world. It does not work with `stream=true`. |

You can also make a sound in code, with an array of samples:

```csharp
var beepSound = new Sound(samples, sampleRate: 48000);
```

### Music

A normal sound is fully in memory, and one minute of stereo music takes about 22 MB. Use `stream=true` for music, so only a small part is in memory:

```csharp
var song = assets.Load<Sound>("music/town.ogg?stream=true");
```


## Playing a Sound

```csharp
audio.Play(clickSound);
```

You can play the same sound many times, even at the same time.

### Sound Options

Use `SoundOptions` to change the volume, the pitch, the group and more. You can keep the options in a field and use them for many sounds:

```csharp
private readonly SoundOptions _footstepOptions = new SoundOptions
{
    Volume = 0.5f,
    MaxDistance = 10f,
};

audio.PlayAt(footstepSound, character.Position, this._footstepOptions);
```

A sound that repeats a lot can be boring. To avoid that, change the pitch a little each time:

```csharp
using Imago.Support.Numerics;

float pitch = Random.Shared.NextSingle(0.9f, 1.1f);
audio.PlayAt(footstepSound, character.Position, this._footstepOptions with { Pitch = pitch });
```


## Sounds in the World

`PlayAt` plays a sound at a position. It is louder when it is near, and it moves between the left and right speakers:

```csharp
audio.PlayAt(hammerSound, anvil.WorldPosition);
```

For this to work, move the listener with your camera on every frame:

```csharp
audio.Listener.Position = camera.Position;
audio.Listener.Right = camera.Right;
```

The sound has its full volume until `MinDistance`, and it is silent from `MaxDistance`.

> [!NOTE]
> There is no difference between a sound in front of the listener and a sound behind it.

If your camera looks at the world from far away, like in a strategy game, put the listener on the point of the ground that the camera looks at. If not, all the sounds are quiet.

### 2D Games

Use zero for the Z of every position. The distances use the same unit as your positions, so they are usually in pixels:

```csharp
audio.Listener.Position = new Vector3(cameraCenter, 0f);

audio.PlayAt(hitSound, new Vector3(enemy.Position, 0f), new SoundOptions
{
    MinDistance = 100f,
    MaxDistance = 800f,
});
```

You don't have to change `Listener.Right`, because it is already +X.


## Controlling a Sound

To change a sound while it plays, create a `SoundSource` for it:

```csharp
var fireSound = assets.Load<Sound>("sounds/fire.ogg?mono=true");

SoundSource fireSource = audio.CreateSource(fireSound);
fireSource.IsLooping = true;
fireSource.Position = fireplace.WorldPosition;
fireSource.Play();

fireSource.Volume = 0.5f;
fireSource.Stop(fadeOut: 1f);
```

The `Sound` is only the data of the file. You can create many sources of the same sound, and each one has its own position and volume.

All the times are in seconds. To change from one song to another, fade both at the same time:

```csharp
oldMusicSource.Stop(fadeOut: 2f);
newMusicSource.Play(fadeIn: 2f);
```

`Pause` and `Resume` keep the position of the sound, and `CurrentTime` moves to another one. The `Ended` event tells you when the sound reaches its end, for example to play the next song of a list.

A source keeps playing until you stop it, even if you lose the reference to it. Stop or dispose the sources of a screen when you close the screen.


## Groups

A group changes many sounds together. Most games have one group for each volume slider of the settings. Create them when the game starts:

```csharp
SoundGroup musicGroup = audio.CreateGroup();
SoundGroup worldGroup = audio.CreateGroup();
SoundGroup voicesGroup = audio.CreateGroup(parent: worldGroup);

musicGroup.Volume = 0.5f;

audio.PlayAt(hammerSound, anvil.WorldPosition, new SoundOptions { Group = worldGroup });
var musicSource = audio.CreateSource(song, new SoundOptions { Group = musicGroup });
```

Every group is inside `audio.Master`, so `audio.Master.Volume` changes everything.

### Pausing the Game

Put the sounds of the world in a group, and pause that group. The music and the sounds of the menu continue:

```csharp
worldGroup.Pause();
worldGroup.Resume();
```

### Effects

```csharp
// Everything sounds like it is behind a wall.
worldGroup.LowPass = 800f;

// The echo of a big stone room.
worldGroup.Reverb = new Reverb { RoomSize = 0.9f, Duration = 3f };

// The music gets quieter while someone talks.
musicGroup.Ducking = new Ducking(voicesGroup);
```

Set an effect to `null` to remove it. `LowPass` also works for a single sound, in `SoundOptions` and `SoundSource`.


## Cuts in the Sound

Imago mixes the sounds in C#, so a long garbage collection can cut the sound for a moment. To avoid this, the module always keeps 30 milliseconds of sound ready. If you still hear cuts, use a higher value. Sounds start a bit later then:

```csharp
new AudioModule().WithLatency(100)
```

The `Sound gaps` line of the metrics overlay shows how often the sound is cut.


## Scenarios

When a scenario runs with a hidden window, the sounds are not sent to the speakers. The rest works the same: sounds move forward with the time of the scenario, and `Ended` occurs at the right moment. Run the scenario with `--show` to hear it.
