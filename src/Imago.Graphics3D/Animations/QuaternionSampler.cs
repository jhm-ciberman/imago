using System.Numerics;

namespace Imago.Graphics3D.Animations;

/// <summary>
/// A sampler that interpolates <see cref="Quaternion"/> values over time.
/// </summary>
public class QuaternionSampler : SamplerBase<Quaternion>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="QuaternionSampler"/> class.
    /// </summary>
    /// <param name="times">An array of keyframe times.</param>
    /// <param name="values">An array of quaternion values corresponding to the keyframe times.</param>
    /// <param name="interpolation">The interpolation mode to use between keyframes.</param>
    public QuaternionSampler(float[] times, Quaternion[] values, InterpolationMode interpolation) : base(times, values, interpolation)
    {
    }

    /// <summary>
    /// Performs spherical linear interpolation between two quaternion values.
    /// </summary>
    /// <param name="prevValue">The previous quaternion value.</param>
    /// <param name="nextValue">The next quaternion value.</param>
    /// <param name="t">The interpolation factor.</param>
    /// <returns>The interpolated quaternion.</returns>
    protected override Quaternion Linear(Quaternion prevValue, Quaternion nextValue, float t)
    {
        return Quaternion.Slerp(prevValue, nextValue, t);
    }

    /// <summary>
    /// Performs cubic spline interpolation between two quaternion values.
    /// </summary>
    /// <param name="prevValue">The previous quaternion value.</param>
    /// <param name="prevTangent">The out tangent at the previous keyframe, in units per second.</param>
    /// <param name="nextValue">The next quaternion value.</param>
    /// <param name="nextTangent">The in tangent at the next keyframe, in units per second.</param>
    /// <param name="duration">The seconds between the two keyframes.</param>
    /// <param name="t">The interpolation factor.</param>
    /// <returns>The interpolated quaternion.</returns>
    protected override Quaternion CubicSpline(Quaternion prevValue, Quaternion prevTangent, Quaternion nextValue, Quaternion nextTangent, float duration, float t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        var value = prevValue * (2f * t3 - 3f * t2 + 1f)
                + prevTangent * (duration * (t3 - 2f * t2 + t))
                + nextValue * (-2f * t3 + 3f * t2)
                + nextTangent * (duration * (t3 - t2));

        return Quaternion.Normalize(value);
    }
}
