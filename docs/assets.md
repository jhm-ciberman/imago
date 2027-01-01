# Assets

- [Introduction](#introduction)
- [Loading Assets](#loading-assets)
    - [Asset Types](#asset-types)
- [Asset URIs](#asset-uris)
    - [Parts of a File](#parts-of-a-file)
    - [Options](#options)
    - [The Assets Folder](#the-assets-folder)
- [Loading Screens](#loading-screens)
    - [Showing the Progress](#showing-the-progress)
- [Reading Loaded Assets](#reading-loaded-assets)
- [Assets Made in Code](#assets-made-in-code)
- [Writing a Loader](#writing-a-loader)
    - [Building on Other Assets](#building-on-other-assets)
- [Asset Lifetime](#asset-lifetime)
- [Loading Files Directly](#loading-files-directly)


## Introduction

Most games need textures, models and animations from files. The asset manager loads them for you. You give it a type and a path, and it returns the asset. If you ask for the same asset again, you get the same object, so each file is read only once.

Every application has an asset manager in `Application.Assets`. You can use it from any thread.


## Loading Assets

To load an asset, call `Load` with the type you want:

```csharp
public sealed class MyGame : Game
{
    private static void Main()
    {
        Application.Configure<MyGame>()
            .WithModules([new Graphics3DModule(), new GltfModule()])
            .Run();
    }

    public MyGame()
    {
        var assets = this.Application.Assets;

        var texture = assets.Load<Texture>("models/fox.png");
        var fox = assets.Load<ModelPrefab>("models/fox.gltf");
        var run = assets.Load<Animation>("models/fox.gltf#Run");
    }
}
```

If the asset can't be loaded, `Load` throws an `AssetLoadException` with the URI and the type of the asset.

### Asset Types

Each module adds the types it can load. Images and textures work in every application:

| Type | Files | Module |
|---|---|---|
| `Image` | Image files, like PNG and JPG | None |
| `Texture` | Image files, like PNG and JPG | None |
| `ModelPrefab` | glTF and OBJ models | `Graphics3DModule`, and the module of the format |
| `Mesh` | glTF models | `Graphics3DModule` and `GltfModule` |
| `Animation` | glTF models | `GltfModule` |
| `NodeData` | glTF and OBJ models | The module of the format |
| `MeshData` | glTF models | `GltfModule` |
| `GltfFile` | glTF files | `GltfModule` |
| `ObjFile` | OBJ files | `WavefrontModule` |
| `Sound` | OGG, WAV, MP3, FLAC and Opus files | `AudioModule` |

`Image` has the pixels in memory, and `Texture` is on the GPU. In the same way, `NodeData` and `MeshData` are in memory, and `ModelPrefab` and `Mesh` are on the GPU.

If you see the error "No loader supports...", check that your application has the module of that format.


## Asset URIs

The path of an asset is an `AssetUri`. You can write it as a string, and it can have options and a part of the file:

```text
models/fox.gltf?scale=2,2,2#Run
```

### Parts of a File

A model file can have many models and animations. Write the name after `#` to load only one:

```csharp
var walk = assets.Load<Animation>("models/fox.gltf#Walk");
var helmet = assets.Load<ModelPrefab>("models/knight.glb#helmet");
```

For an animation, it is the name of the animation. For a model or a mesh, it is the name of the node, or the name of the group in an OBJ file. If the model has a skeleton, pick a node that has the bones inside it too.

### Options

Options go after `?`, and `&` separates them:

| Option | Types | What it does |
|---|---|---|
| `srgb=false` | `Texture` | Uses the colors of the image without the sRGB conversion. Use it for GUI textures, and for images that have data instead of colors. |
| `scale=2,2,2` | `ModelPrefab` | Changes the size of the model |
| `origin=0,0,1` | `ModelPrefab` | Moves the model, so this point becomes its origin. With `scale`, it is the point of the scaled model. |
| `scene=Forest` | glTF models and meshes | Picks a scene of the file |
| `stream=true` | `Sound` | Reads the sound from disk while it plays. Use it for music. |
| `mono=true` | `Sound` | Mixes all the channels of the sound into one. Use it for stereo files that play at a position in the world. |

The same file with other options is another asset. For example, `fox.png` and `fox.png?srgb=false` are two textures.

### The Assets Folder

Relative paths start at the working directory. If your assets are next to the executable, set that folder when you configure the application:

```csharp
Application.Configure<MyGame>()
    .WithAssetsRoot(Path.Combine(AppContext.BaseDirectory, "Assets"))
    .Run();
```

> [!NOTE]
> A full Windows path, like `C:/art/fox.png`, is not a valid URI. Use `WithAssetsRoot` and a relative path.


## Loading Screens

`Load` waits until the asset is ready, so a big model can freeze the game for a moment. To avoid that, load everything in a loading screen, with a batch that runs on another thread:

```csharp
var batch = this.Application.Assets.CreateBatch();
batch.Add<Texture>("models/fox.png");
batch.Add<ModelPrefab>("models/fox.gltf");

Task loading = Task.Run(() => batch.Load());
```

After that, `Load` returns those assets without reading the files again.

If an asset of the batch has no loader, the batch throws before it loads anything. A missing file throws when its turn comes.

### Showing the Progress

Give the batch an `IProgress<AssetBatchProgress>` to know what it is doing. This screen shows a text like `Loading 8/32: fox.gltf`:

```csharp
public sealed class LoadingScreen : Screen, IProgress<AssetBatchProgress>
{
    private readonly TextBlock _label = new TextBlock();

    private readonly Task _loading;

    private volatile AssetBatchProgress? _progress;

    public LoadingScreen(AssetBatch batch)
    {
        this.AddLayer(new GuiLayer { Content = this._label });
        this._loading = Task.Run(() => batch.Load(this));
    }

    // This runs on the loading thread, so it only saves the progress.
    void IProgress<AssetBatchProgress>.Report(AssetBatchProgress value)
    {
        this._progress = value;
    }

    public override void Update(float deltaTime)
    {
        if (this._progress is { Current: AssetUri uri } progress)
        {
            string fileName = Path.GetFileName(uri.Path);
            this._label.Text = $"Loading {progress.Loaded}/{progress.Total}: {fileName}";
        }

        if (this._loading.IsCompleted)
        {
            this._loading.GetAwaiter().GetResult(); // Throws if an asset failed to load.
            Application.Instance.Screens.Show(new MainMenuScreen());
        }
    }
}
```

For a progress bar, use `progress.Fraction`, which goes from 0 to 1.


## Reading Loaded Assets

Once the loading screen is done, the rest of the game should not read files. Give that code an `IAssetProvider` instead of the asset manager. It only has a `Get` method, which returns assets that are already loaded:

```csharp
public sealed class EnemyFactory
{
    private readonly IAssetProvider _assets;

    public EnemyFactory(IAssetProvider assets)
    {
        this._assets = assets;
    }

    public Node3D CreateFox()
    {
        return this._assets.Get<ModelPrefab>("models/fox.gltf").Instantiate();
    }
}
```

`Get` throws if the asset is not loaded. This way, you find an asset that is missing from your loading screen right away.

`IAssetProvider` and `AssetManager` are services, so your game and your own services can take them as constructor parameters.


## Assets Made in Code

You can also add an asset that does not come from a file. Give it a URI with your own scheme, and call `Register`:

```csharp
assets.Register("generated:noise", noiseTexture);

var noise = assets.Get<Texture>("generated:noise");
```

Each URI can be registered only once.

Loaders can use registered assets too. For example, register the `NodeData` of a model, and load its prefab:

```csharp
assets.Register("generated:table", tableNodeData);

var table = assets.Load<ModelPrefab>("generated:table");
```


## Writing a Loader

To load your own type of file, write a class that implements `IAssetLoader<T>`. This one loads the levels of a game from text files:

```csharp
public sealed class LevelLoader : IAssetLoader<Level>
{
    private readonly AssetManager _assets;

    public LevelLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".level");
    }

    public Level Load(AssetUri uri)
    {
        string text = File.ReadAllText(this._assets.GetFilePath(uri));
        return Level.Parse(text);
    }
}
```

Then add it to the services of your application:

```csharp
Application.Configure<MyGame>()
    .WithServices(services => services.AddSingleton<IAssetLoader<Level>, LevelLoader>())
    .Run();
```

Now your levels are like any other asset:

```csharp
var level = assets.Load<Level>("levels/forest.level");
```

You don't need to cache anything in the loader, because the asset manager calls it only once for each asset. But it can load different assets from many threads at the same time, so don't change the fields of the loader in `Load`.

If two loaders support the same asset, the last one you add is used. You can use this to replace a loader of Imago with your own.

### Building on Other Assets

A loader can load other assets. This one makes a color palette from an image, so it works with every image format:

```csharp
public sealed class PaletteLoader : IAssetLoader<Palette>
{
    private readonly AssetManager _assets;

    public PaletteLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return this._assets.CanLoad<Image>(uri);
    }

    public Palette Load(AssetUri uri)
    {
        return new Palette(this._assets.Load<Image>(uri));
    }
}
```


## Asset Lifetime

Assets stay in memory until the application closes, and then the asset manager disposes them. Don't dispose an asset yourself, because other code can be using the same object.

If an asset fails to load, it fails again each time you ask for it, even if you fix the file. Restart the application to try again.


## Loading Files Directly

You don't have to use the asset manager. In a small tool, or when you want to dispose a file as soon as you are done, use the classes that read the files:

```csharp
using var texture = ImageTexture.Load("fox.png");

using var file = new GltfFile("fox.gltf");
using var fox = new ModelPrefab(file.ReadModel());
```

These objects are yours, so you must dispose them.
