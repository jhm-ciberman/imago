using System;
using System.Diagnostics;
using System.Numerics;
using Imago.Input;
using Imago.Rendering;
using Imago.Rendering.Sprites;
using Imago.Support.Numerics;
using Imago.Templates;

namespace Imago.Gui;

/// <summary>
/// Represents the root of a 2D user interface, managing the layout, rendering, and input for a tree of <see cref="Control"/> objects.
/// </summary>
[ContentProperty(nameof(Content))]
public class GuiLayer : IRenderLayer, IOffscreenLayer, IInputHandler, IInputStateReader
{
    /// <inheritdoc />
    public int ZOrder { get; init; } = 100;

    /// <inheritdoc />
    public bool IsVisible { get; set; } = true;

    /// <inheritdoc />
    public bool IsInputBlocked { get; set; }

    /// <inheritdoc />
    public bool IsReceivingInput => this.IsVisible && !this.IsInputBlocked;

    /// <summary>
    /// Gets or sets a value indicating whether this layer blocks input from reaching layers below it.
    /// </summary>
    public bool BlocksInputBelow { get; set; } = false;

    private Stage? _stage;

    /// <inheritdoc />
    public Stage? Stage => this._stage;

    /// <summary>
    /// Occurs when this layer has been mounted to a <see cref="Stage"/>.
    /// </summary>
    public event EventHandler? Mounted;

    /// <summary>
    /// Occurs when this layer is being unmounted from its <see cref="Stage"/>.
    /// </summary>
    public event EventHandler? Unmounting;

    /// <inheritdoc />
    public void Mount(Stage stage)
    {
        this._stage = stage;
        this._content?.Mount(this);
        this.Mounted?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Unmount()
    {
        this.Unmounting?.Invoke(this, EventArgs.Empty);
        this._content?.Unmount();
        this._stage = null;
    }

    /// <summary>
    /// Gets the viewport that this GUI layer is rendered to.
    /// </summary>
    public Viewport Viewport { get; }

    private float _zoom = 1f;

    /// <summary>
    /// Gets or sets the global zoom factor for the GUI layer.
    /// </summary>
    public float Zoom
    {
        get => this._zoom;
        set
        {
            if (this._zoom == value) return;
            this._zoom = value;
            this.Content?.InvalidateMeasure();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether control positions and sizes should be snapped to the nearest pixel.
    /// </summary>
    public bool SnapToPixels { get; set; } = true;

    /// <summary>
    /// Gets the <see cref="InputManager"/> instance used by this layer.
    /// </summary>
    public InputManager Input { get; }

    /// <summary>
    /// Gets the time it took to measure and arrange the content in the last frame.
    /// </summary>
    public TimeSpan MeasureArrangeTime { get; private set; }

    private readonly Stopwatch _measureArrangeStopwatch = new Stopwatch();

    private readonly GuiMetrics? _metrics;

    private readonly InputHandlerList _inputHandlers = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="GuiLayer"/> class.
    /// </summary>
    /// <param name="viewport">The viewport to render the GUI to. If null, the default GUI viewport is used.</param>
    public GuiLayer(Viewport? viewport = null)
    {
        this._metrics = Application.Instance.Metrics.Find<GuiMetrics>();
        this.Input = InputManager.Instance;
        this.Viewport = viewport ?? Renderer.Instance.GuiViewport;
        this.Viewport.SizeChanged += this.Viewport_SizeChanged;
    }

    private void Viewport_SizeChanged(object? sender, EventArgs e)
    {
        this.Content?.InvalidateMeasure();
    }

    private Control? _content;

    /// <summary>
    /// Gets or sets the root control of the GUI layer.
    /// </summary>
    public Control? Content
    {
        get => this._content;
        set
        {
            if (this._content != value)
            {
                if (this._stage != null)
                {
                    this._content?.Unmount();
                }

                this._content = value;

                if (this._stage != null)
                {
                    this._content?.Mount(this);
                }
            }
        }
    }

    /// <inheritdoc />
    public void Render(RenderContext ctx)
    {
        this.Draw(ctx.SpriteBatch, new Vector2(ctx.Target.Width, ctx.Target.Height));
    }

    private void Draw(SpriteBatch batch, Vector2 targetSize)
    {
        if (this._content is null) return;

        this._measureArrangeStopwatch.Restart();
        Vector2 size = this.Viewport.Size / this.Zoom;

        this._content.Measure(size);
        this._content.Arrange(new Rect(Vector2.Zero, size));

        this.MeasureArrangeTime = this._measureArrangeStopwatch.Elapsed;

        batch.Begin(Matrix3x2.CreateScale(targetSize / size));
        this._content.Draw(batch);
        batch.End();
    }

    /// <summary>
    /// Gets the control that is currently under the mouse cursor.
    /// </summary>
    public Control? ControlUnderCursor { get; private set; } = null;

    /// <summary>
    /// Updates the state of the GUI layer and its controls.
    /// </summary>
    /// <param name="deltaTime">The time elapsed since the last update, in seconds.</param>
    public virtual void Update(float deltaTime)
    {
        if (this._content is null) return;

        if (this._metrics is GuiMetrics metrics)
        {
            using var timer = metrics.UpdateTime.StartTimer();
            this.UpdateContent(this._content, deltaTime);
        }
        else
        {
            this.UpdateContent(this._content, deltaTime);
        }
    }

    private void UpdateContent(Control content, float deltaTime)
    {
        content.Update(deltaTime);

        if (this.IsInputBlocked)
        {
            this.ControlUnderCursor = null;
            this.IsCursorOverElement = false;
        }
        else
        {
            var position = this.WindowToViewport(this.Input.CursorPosition);
            this.ControlUnderCursor = content.HitTest(position);
            this.IsCursorOverElement = this.ControlUnderCursor != null;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the mouse cursor is currently over any element in this layer.
    /// </summary>
    public bool IsCursorOverElement { get; private set; } = false;

    /// <inheritdoc />
    public void HandleInput(InputEventArgs e)
    {
        bool isMouseEvent = e is MouseButtonEventArgs || e is MouseWheelEventArgs;
        bool isRelease = e is ButtonEventArgs button && !button.IsDown;
        var control = isMouseEvent ? this.ControlUnderCursor : null;

        // The handler that took a press gets its release first, even when the mouse is now over a control.
        if (control == null || isRelease)
        {
            this._inputHandlers.HandleInput(e);
        }

        if (control != null && !e.Handled)
        {
            HandleMouseInput(control, e);
        }
    }

    /// <inheritdoc />
    public void ReadInputState(InputManager input)
    {
        this._inputHandlers.ReadInputState(input);
    }

    private static void HandleMouseInput(Control control, InputEventArgs e)
    {
        if (e is MouseWheelEventArgs wheel)
        {
            control.HandleMouseWheel(wheel);
        }
        else if (e is MouseButtonEventArgs button)
        {
            if (button.IsDown)
            {
                control.HandleMousePressed(button);
            }
            else
            {
                control.HandleMouseReleased(button);
            }
        }
    }

    /// <summary>
    /// Notifies the layer that the specified control was mounted on it.
    /// </summary>
    /// <param name="visual">The control.</param>
    internal void NotifyMounted(Visual visual)
    {
        if (visual is IInputBindingsOwner owner)
        {
            this._inputHandlers.Add(owner.Input);
            this._inputHandlers.AddStateReader(owner.Input);
        }

        if (visual is IInputHandler handler)
        {
            this._inputHandlers.Add(handler);
        }

        if (visual is IInputStateReader reader)
        {
            this._inputHandlers.AddStateReader(reader);
        }
    }

    /// <summary>
    /// Notifies the layer that the specified control was unmounted from it.
    /// </summary>
    /// <param name="visual">The control.</param>
    internal void NotifyUnmounted(Visual visual)
    {
        if (visual is IInputBindingsOwner owner)
        {
            this._inputHandlers.Remove(owner.Input);
            this._inputHandlers.RemoveStateReader(owner.Input);
        }

        if (visual is IInputHandler handler)
        {
            this._inputHandlers.Remove(handler);
        }

        if (visual is IInputStateReader reader)
        {
            this._inputHandlers.RemoveStateReader(reader);
        }
    }

    /// <summary>
    /// Finds a control of the specified type by its name within the GUI layer.
    /// </summary>
    /// <typeparam name="T">The type of the control to find.</typeparam>
    /// <param name="name">The name of the control to find.</param>
    /// <returns>The control if found; otherwise, null.</returns>
    public T? Find<T>(string name) where T : Visual
    {
        if (this.Content == null) return null;
        return this.Content.Find<T>(name);
    }

    /// <summary>
    /// Finds a control of the specified type by its name within the GUI layer, throwing an exception if not found.
    /// </summary>
    /// <typeparam name="T">The type of the control to find.</typeparam>
    /// <param name="name">The name of the control to find.</param>
    /// <returns>The found control.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the content is null or the control is not found.</exception>
    public T FindOrFail<T>(string name) where T : Visual
    {
        if (this.Content == null) throw new InvalidOperationException("Content is null");
        return this.Content.FindOrFail<T>(name);
    }

    /// <summary>
    /// Converts a point from window client space to this layer's viewport space.
    /// </summary>
    /// <param name="mousePosition">The point in window space.</param>
    /// <returns>The point in viewport space.</returns>
    public Vector2 WindowToViewport(Vector2 mousePosition)
    {
        var guiScale = this.Stage?.GuiScale ?? Vector2.One;
        return mousePosition / guiScale;
    }

    /// <summary>
    /// Converts a point from this layer's viewport space to window client space.
    /// </summary>
    /// <param name="position">The point in viewport space.</param>
    /// <returns>The point in window space.</returns>
    public Vector2 ViewportToWindow(Vector2 position)
    {
        var guiScale = this.Stage?.GuiScale ?? Vector2.One;
        return position * guiScale;
    }
}
