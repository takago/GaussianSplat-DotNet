using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Rigid transform for a live subset whose centers are relative to reference.Position.
/// All matrices use System.Numerics row-vector convention.</summary>
public static class LiveViewTransform
{
    public static Matrix4x4 Align(ReferenceCamera reference, Vector3 headPosition, Quaternion headOrientation)
    {
        var source = reference.CameraToWorld;
        source.Translation = Vector3.Zero;
        if (!Matrix4x4.Invert(source, out var inverse))
            throw new InvalidDataException("Invalid reference camera basis.");
        return inverse * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(headOrientation)) *
            Matrix4x4.CreateTranslation(headPosition);
    }

    /// <summary>Align a normalized model with a captured camera at one world metre per source unit.
    /// The headset stays tracked normally; only the model is transformed.</summary>
    public static (Vector3 Position, Quaternion Rotation, float Scale) AlignNormalized(
        ReferenceCamera reference, ModelNormalization normalization, Vector3 headPosition, Quaternion headOrientation)
    {
        if (normalization.FlipY)
            throw new NotSupportedException("Reference alignment requires an unmirrored model (no --flip-y).");
        float scale = 1f / normalization.Scale;
        if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid reference scale.");
        var rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Align(reference, Vector3.Zero, headOrientation)));
        var position = headPosition - Vector3.Transform(normalization.Point(reference.Position) * scale, rotation);
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new InvalidDataException("Invalid reference position.");
        return (position, rotation, scale);
    }

    /// <summary>Rotate a scene around the current eye position without translating the eye in source space.</summary>
    public static (Vector3 Position, Quaternion Rotation) RollAroundEye(Vector3 position, Quaternion rotation,
        Vector3 eye, Vector3 forward, float degrees)
    {
        var delta=Quaternion.CreateFromAxisAngle(Vector3.Normalize(forward),degrees*MathF.PI/180f);
        return (eye+Vector3.Transform(position-eye,delta),Quaternion.Normalize(delta*rotation));
    }

    public static ReferenceCamera Camera(ReferenceCamera reference, Matrix4x4 worldToModel,
        Vector3 headPosition, Vector3 headRight, Vector3 headDown, Vector3 headForward)
    {
        Vector3 Direction(Vector3 v) => Vector3.Normalize(Vector3.TransformNormal(v, worldToModel));
        return reference with {
            Position = reference.Position + Vector3.Transform(headPosition, worldToModel),
            Right = Direction(headRight), Down = Direction(headDown), Forward = Direction(headForward)
        };
    }

    public static float AngleDegrees(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * 180f / MathF.PI;
}
