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
