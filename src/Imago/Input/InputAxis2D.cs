using System.Collections.Generic;
using System.Numerics;
using NeoVeldrid;

namespace Imago.Input;

/// <summary>
/// A name for a direction that the player gives with keys or with the mouse.
/// </summary>
public sealed class InputAxis2D
{
    private readonly record struct DirectionKeys(Key Up, Key Down, Key Left, Key Right);

    private readonly List<DirectionKeys> _keys = new();

    private float _mouseDeltaScale;

    /// <summary>
    /// Gets the name of the axis.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="InputAxis2D"/> class.
    /// </summary>
    /// <param name="name">The name of the axis.</param>
    public InputAxis2D(string name)
    {
        this.Name = name;
    }

    /// <summary>
    /// Adds four keyboard keys to the axis.
    /// </summary>
    /// <param name="up">The key for up.</param>
    /// <param name="down">The key for down.</param>
    /// <param name="left">The key for left.</param>
    /// <param name="right">The key for right.</param>
    /// <returns>This instance for method chaining.</returns>
    public InputAxis2D Keys(Key up, Key down, Key left, Key right)
    {
        this._keys.Add(new DirectionKeys(up, down, left, right));
        return this;
    }

    /// <summary>
    /// Adds the movement of the mouse to the axis.
    /// </summary>
    /// <remarks>
    /// The mouse gives a value only while it is in relative mode.
    /// </remarks>
    /// <param name="scale">The value that one pixel of mouse movement gives.</param>
    /// <returns>This instance for method chaining.</returns>
    public InputAxis2D MouseDelta(float scale = 1f)
    {
        this._mouseDeltaScale = scale;
        return this;
    }

    internal Vector2 Read(InputManager input)
    {
        bool isUp = false;
        bool isDown = false;
        bool isLeft = false;
        bool isRight = false;

        foreach (var keys in this._keys)
        {
            isUp |= input.IsKeyDown(keys.Up);
            isDown |= input.IsKeyDown(keys.Down);
            isLeft |= input.IsKeyDown(keys.Left);
            isRight |= input.IsKeyDown(keys.Right);
        }

        var direction = Vector2.Zero;

        if (isUp)
        {
            direction -= Vector2.UnitY;
        }

        if (isDown)
        {
            direction += Vector2.UnitY;
        }

        if (isLeft)
        {
            direction -= Vector2.UnitX;
        }

        if (isRight)
        {
            direction += Vector2.UnitX;
        }

        if (direction != Vector2.Zero)
        {
            direction = Vector2.Normalize(direction);
        }

        if (this._mouseDeltaScale != 0f && input.IsRelativeMouseMode)
        {
            direction += input.MouseDelta * this._mouseDeltaScale;
        }

        return direction;
    }
}
