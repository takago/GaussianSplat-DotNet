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

    /// <summary>Approximate source up from captured camera axes, not a measured ground normal.
    /// Use the first camera if the mean is too incoherent to define a reliable direction.</summary>
    public static Vector3 EstimateUp(IReadOnlyList<ReferenceCamera> references)
    {
        if (references.Count == 0) throw new ArgumentException("No reference cameras.", nameof(references));
        var sum = Vector3.Zero;
        foreach (var reference in references) sum += reference.Up;
        return Vector3.Normalize(sum.Length() >= .25f * references.Count ? sum : references[0].Up);
    }

    /// <summary>Map the captured camera position to the eye, the estimated source up to world +Y,
    /// and the horizontal camera heading to the horizontal head heading. Ignore head pitch/roll.
    /// One world metre per source unit; row-vector convention.</summary>
    public static (Vector3 Position, Quaternion Rotation, float Scale) AlignNormalizedLevel(
        ReferenceCamera reference, ModelNormalization normalization, Vector3 sourceUp,
        Vector3 headPosition, Quaternion headOrientation)
    {
        if (normalization.FlipY)
            throw new NotSupportedException("Reference alignment requires an unmirrored model (no --flip-y).");
        float scale = 1f / normalization.Scale;
        if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid reference scale.");
        sourceUp = Vector3.Normalize(sourceUp);
        headOrientation = Quaternion.Normalize(headOrientation);
        static Matrix4x4 HeadingBasis(Vector3 forward, Vector3 right, Vector3 up)
        {
            var horizontal = forward - up * Vector3.Dot(forward, up);
            // When looking almost straight up/down, the right axis still defines a heading.
            if (horizontal.LengthSquared() < .01f) horizontal = Vector3.Cross(up, right);
            horizontal = Vector3.Normalize(horizontal);
            right = Vector3.Normalize(Vector3.Cross(horizontal, up));
            return new Matrix4x4(right.X,right.Y,right.Z,0,up.X,up.Y,up.Z,0,
                -horizontal.X,-horizontal.Y,-horizontal.Z,0,0,0,0,1);
        }
        var source = HeadingBasis(reference.Forward, reference.Right, sourceUp);
        var target = HeadingBasis(Vector3.Transform(-Vector3.UnitZ, headOrientation),
            Vector3.Transform(Vector3.UnitX, headOrientation), Vector3.UnitY);
        var rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(source) * target));
        var position = headPosition - Vector3.Transform(normalization.Point(reference.Position) * scale, rotation);
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new InvalidDataException("Invalid reference position or heading.");
        return (position, rotation, scale);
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
