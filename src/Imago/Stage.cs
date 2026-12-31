using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Imago.Input;
using Imago.Support.Drawing;

namespace Imago;

/// <summary>
/// Represents the root container that manages layers for rendering.
/// </summary>
/// <remarks>
/// Stage is the top-level container that:
/// <list type="bullet">
/// <item>Owns all layers directly</item>
/// <item>Routes input events to layers</item>
/// <item>Coordinates rendering through the Renderer</item>
/// </list>
/// </remarks>
public class Stage : IInputHandler, IInputStateReader
{
    private readonly List<ILayer> _allLayers = new();
    private readonly List<IRenderLayer> _mainLayers = new();
    private readonly List<IRenderLayer> _guiLayers = new();
    private readonly List<IRenderLayer> _overlayLayers = new();
    private readonly List<IMountListener> _mountListeners = new();
    private readonly HashSet<IMountable> _mountedItems = new();
    private Screen? _screen;

    /// <summary>
    /// Gets the screen shown on this stage, or null if there is none.
    /// </summary>
    /// <remarks>
    /// Show a screen with <see cref="ScreenManager"/>.
    /// </remarks>
    public Screen? Screen
    {
        get => this._screen;
        internal set
        {
            if (this._screen == value) return;

            this._screen?.Unmount();
            this._screen = value;
            this._screen?.Mount(this);
        }
    }

    /// <summary>
    /// Gets all layers sorted by ZOrder. Layers with the same ZOrder keep the order they were added in.
    /// </summary>
    public IReadOnlyList<ILayer> Layers => this._allLayers;

    /// <summary>
    /// Gets the layers that render to the main render texture, sorted by ZOrder.
    /// </summary>
    public IReadOnlyList<IRenderLayer> MainLayers => this._mainLayers;

    /// <summary>
    /// Gets the layers that render to the GUI render texture, sorted by ZOrder.
    /// </summary>
    public IReadOnlyList<IRenderLayer> GuiLayers => this._guiLayers;

    /// <summary>
    /// Gets the layers that render on top of all other content, sorted by ZOrder.
    /// </summary>
    public IReadOnlyList<IRenderLayer> OverlayLayers => this._overlayLayers;

    /// <summary>
    /// Gets the default clear color when no layer provides one.
    /// </summary>
    public Color DefaultClearColor { get; set; } = Color.CoolGray;

    /// <summary>
    /// Gets or sets the scale factor for 2D/GUI layers, used to adjust for high-DPI displays.
    /// </summary>
    public Vector2 GuiScale { get; set; } = Vector2.One;

    /// <summary>
    /// Subscribes to input events to enable input handling.
    /// </summary>
    public void EnableInputHandling()
    {
        InputManager.Instance.InputReceived += this.Input_InputReceived;
    }

    /// <summary>
    /// Unsubscribes from input events to disable input handling.
    /// </summary>
    public void DisableInputHandling()
    {
        InputManager.Instance.InputReceived -= this.Input_InputReceived;
    }

    private void Input_InputReceived(object? sender, InputEventArgs e)
    {
        this.HandleInput(e);
    }

    /// <summary>
    /// Adds a layer to the stage.
    /// </summary>
    /// <param name="layer">The layer to add.</param>
    public void AddLayer(ILayer layer)
    {
        int index = this._allLayers.FindLastIndex(other => other.ZOrder <= layer.ZOrder) + 1;
        this._allLayers.Insert(index, layer);
        layer.Mount(this);
        this.NotifyItemMounted(layer);
        this.RebuildLayerList();

        if (layer is IMountListener listener)
        {
            this.ForEachMountedItem(listener, listener.NotifyItemMounted);
        }
    }

    /// <summary>
    /// Removes a layer from the stage.
    /// </summary>
    /// <param name="layer">The layer to remove.</param>
    public void RemoveLayer(ILayer layer)
    {
        if (!this._allLayers.Remove(layer)) return;
        layer.Unmount();
        this.RebuildLayerList();
        this.NotifyItemUnmounted(layer);

        if (layer is IMountListener listener)
        {
            this.ForEachMountedItem(listener, listener.NotifyItemUnmounted);
        }
    }

    /// <summary>
    /// Finds the first layer of the given type, in ZOrder.
    /// </summary>
    /// <typeparam name="T">The type of layer to find.</typeparam>
    /// <returns>The first layer of type <typeparamref name="T"/>, or null if the stage has none.</returns>
    public T? FindLayer<T>() where T : class, ILayer
    {
        return this._allLayers.FirstOrDefault(layer => layer is T) as T;
    }

    /// <summary>
    /// Finds every layer of the given type, in ZOrder.
    /// </summary>
    /// <typeparam name="T">The type of layer to find.</typeparam>
    /// <returns>The layers of type <typeparamref name="T"/>. Empty if the stage has none.</returns>
    public IEnumerable<T> FindLayers<T>() where T : class, ILayer
    {
        return this._allLayers.OfType<T>();
    }

    /// <summary>
    /// Finds every visible layer of the given type, in ZOrder.
    /// </summary>
    /// <typeparam name="T">The type of layer to find.</typeparam>
    /// <returns>The visible layers of type <typeparamref name="T"/>. Empty if the stage has none.</returns>
    public IEnumerable<T> FindVisibleLayers<T>() where T : class, ILayer
    {
        return this._allLayers.OfType<T>().Where(layer => layer.IsVisible);
    }

    /// <summary>
    /// Tells the stage that the given item was mounted on it, so its mount listeners are notified.
    /// </summary>
    /// <param name="item">The item that was mounted.</param>
    public void NotifyItemMounted(IMountable item)
    {
        if (!this._mountedItems.Add(item)) return;

        for (int i = 0; i < this._mountListeners.Count; i++)
        {
            this._mountListeners[i].NotifyItemMounted(item);
        }
    }

    /// <summary>
    /// Tells the stage that the given item was unmounted from it, so its mount listeners are notified.
    /// </summary>
    /// <param name="item">The item that was unmounted.</param>
    public void NotifyItemUnmounted(IMountable item)
    {
        if (!this._mountedItems.Remove(item)) return;

        for (int i = 0; i < this._mountListeners.Count; i++)
        {
            this._mountListeners[i].NotifyItemUnmounted(item);
        }
    }

    private void ForEachMountedItem(IMountListener listener, Action<IMountable> action)
    {
        foreach (var item in this._mountedItems)
        {
            if (item != listener)
            {
                action(item);
            }
        }
    }

    private void RebuildLayerList()
    {
        this._mountListeners.Clear();
        this._mainLayers.Clear();
        this._guiLayers.Clear();
        this._overlayLayers.Clear();

        foreach (var layer in this._allLayers)
        {
            if (layer is IMountListener listener)
            {
                this._mountListeners.Add(listener);
            }

            if (layer is IRenderLayer renderLayer)
            {
                var layers = renderLayer.RenderTarget switch
                {
                    LayerRenderTarget.Main => this._mainLayers,
                    LayerRenderTarget.Gui => this._guiLayers,
                    LayerRenderTarget.Overlay => this._overlayLayers,
                    _ => throw new ArgumentOutOfRangeException(nameof(layer), renderLayer.RenderTarget, null),
                };

                layers.Add(renderLayer);
            }
        }
    }

    /// <summary>
    /// Gives an input event to the visible layers, from the highest ZOrder to the lowest, and then to the screen.
    /// </summary>
    /// <remarks>
    /// The event stops at the first layer that handles it, or at a layer that blocks input below it.
    /// The release of a key or button is not blocked, so the handler that took the press still receives it.
    /// </remarks>
    /// <param name="e">The input event.</param>
    public void HandleInput(InputEventArgs e)
    {
        bool isRelease = e is ButtonEventArgs button && !button.IsDown;
        for (int i = this._allLayers.Count - 1; i >= 0; i--)
        {
            var layer = this._allLayers[i];
            if (!layer.IsVisible) continue;

            (layer as IInputHandler)?.HandleInput(e);

            if (e.Handled) return;
            if (layer.BlocksInputBelow && !isRelease) return;
        }

        (this._screen as IInputHandler)?.HandleInput(e);
        if (e.Handled) return;

        (this._screen as IInputBindingsOwner)?.Input.HandleInput(e);
    }

    /// <summary>
    /// Lets the visible layers, from the highest ZOrder to the lowest, and then the screen read the input state.
    /// </summary>
    /// <remarks>
    /// The layers below a layer that blocks input, and the screen, do not read it.
    /// </remarks>
    /// <param name="input">The input manager to read the state from.</param>
    public void ReadInputState(InputManager input)
    {
        for (int i = this._allLayers.Count - 1; i >= 0; i--)
        {
            var layer = this._allLayers[i];
            if (!layer.IsVisible) continue;

            (layer as IInputStateReader)?.ReadInputState(input);

            if (layer.BlocksInputBelow) return;
        }

        (this._screen as IInputStateReader)?.ReadInputState(input);
        (this._screen as IInputBindingsOwner)?.Input.ReadInputState(input);
    }

    /// <summary>
    /// Updates the screen and all layers.
    /// </summary>
    /// <param name="deltaTime">The time elapsed since the last update, in seconds.</param>
    public virtual void Update(float deltaTime)
    {
        this.UpdateInputBlocking();

        this._screen?.Update(deltaTime);

        foreach (var layer in this._allLayers)
        {
            layer.Update(deltaTime);
        }
    }

    private void UpdateInputBlocking()
    {
        bool blocked = false;
        for (int i = this._allLayers.Count - 1; i >= 0; i--)
        {
            var layer = this._allLayers[i];
            layer.IsInputBlocked = blocked;

            if (layer.IsVisible && layer.BlocksInputBelow)
            {
                blocked = true;
            }
        }
    }

    /// <summary>
    /// Determines if the cursor is over any element in any visible layer that handles input.
    /// </summary>
    public bool IsCursorOverGui()
    {
        foreach (var layer in this._allLayers)
        {
            if (layer.IsVisible && layer.IsCursorOverElement)
            {
                return true;
            }
        }
        return false;
    }
}
