using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GSdnt.WorldRuntime;

// Canonical frame: +X right, +Y up, +Z forward; metres, degrees.
// Backend adapters must reflect Z and conjugate rotation when crossing handedness.
public readonly struct UserFrame
{
    public Vector3 Origin { get; }
    public Vector3 Forward { get; }
    public UserFrame(Vector3 origin, Vector3 forward)
    {
        WorldRegistry.CheckPosition(origin);
        forward.Y = 0;
        if (!WorldRegistry.Finite(forward) || forward.LengthSquared() < 1e-6f || !WorldRegistry.FiniteScalar(forward.LengthSquared()))
            throw new ArgumentException("A horizontal heading is required.");
        Origin = origin; Forward = Vector3.Normalize(forward);
    }
    public Vector3 Resolve(Vector3 relative)
    {
        WorldRegistry.CheckPosition(relative);
        if (Forward.LengthSquared() < .99f) throw new InvalidOperationException("User frame not initialized.");
        var right = Vector3.Cross(Vector3.UnitY, Forward);
        var result = Origin + right * relative.X + Vector3.UnitY * relative.Y + Forward * relative.Z;
        WorldRegistry.CheckPosition(result); return result;
    }
}

public enum ObjectState { Loading, Ready }

public sealed class WorldObject
{
    public Guid InstanceId { get; }
    public Guid? ContentId { get; }
    public string Name { get; }
    public Vector3 Position { get; }
    public Vector3 RotationDegrees { get; }
    public float Scale { get; }
    public ObjectState State { get; }
    internal WorldObject(Guid id, Guid? content, string name, Vector3 position, Vector3 rotation, float scale, ObjectState state)
    { InstanceId=id; ContentId=content; Name=name; Position=position; RotationDegrees=rotation; Scale=scale; State=state; }
    // Explicit order: local Z, then X, then Y; degrees; positive yaw turns +Z towards +X.
    public Quaternion Orientation => Quaternion.CreateFromYawPitchRoll(RotationDegrees.Y * (MathF.PI/180), RotationDegrees.X * (MathF.PI/180), RotationDegrees.Z * (MathF.PI/180));
}

/// <summary>Thread-safe immutable snapshots. No renderer, transport or LLM dependencies.</summary>
public sealed class WorldRegistry
{
    readonly object gate = new object();
    readonly Dictionary<Guid,WorldObject> objects = new Dictionary<Guid,WorldObject>();
    public int Capacity { get; }
    public WorldRegistry(int capacity=4) { if(capacity<1 || capacity>64) throw new ArgumentOutOfRangeException(nameof(capacity)); Capacity=capacity; }
    internal static bool FiniteScalar(float v) => !float.IsNaN(v)&&!float.IsInfinity(v);
    internal static bool Finite(Vector3 v) => FiniteScalar(v.X)&&FiniteScalar(v.Y)&&FiniteScalar(v.Z);
    internal static void CheckPosition(Vector3 v) { if(!Finite(v)||Math.Abs(v.X)>1000||Math.Abs(v.Y)>1000||Math.Abs(v.Z)>1000) throw new ArgumentOutOfRangeException(nameof(v)); }
    static void CheckRotation(Vector3 v) { if(!Finite(v)||Math.Abs(v.X)>360||Math.Abs(v.Y)>360||Math.Abs(v.Z)>360) throw new ArgumentOutOfRangeException(nameof(v)); }
    static void CheckScale(float v) { if(!FiniteScalar(v)||v<.01f||v>100f) throw new ArgumentOutOfRangeException(nameof(v)); }
    public WorldObject Reserve(Guid? contentId,string name,Vector3 position,float scale=1)
    {
        if(contentId==Guid.Empty) throw new ArgumentException("Empty content UUID.");
        if(string.IsNullOrWhiteSpace(name)||name.Length>160||name.Any(char.IsControl)) throw new ArgumentException("Invalid name.");
        CheckPosition(position); CheckScale(scale);
        lock(gate) {
            if(objects.Count>=Capacity) throw new InvalidOperationException("World capacity reached.");
            var item=new WorldObject(Guid.NewGuid(),contentId,name,position,Vector3.Zero,scale,ObjectState.Loading);
            objects.Add(item.InstanceId,item); return item;
        }
    }
    public bool TryComplete(Guid id,Guid contentId,out WorldObject? result)
    {
        if(contentId==Guid.Empty) throw new ArgumentException("Empty content UUID.");
        lock(gate) {
            if(!objects.TryGetValue(id,out var old)||old.State!=ObjectState.Loading) { result=null; return false; }
            if(old.ContentId.HasValue&&old.ContentId.Value!=contentId) throw new InvalidOperationException("Content identity mismatch.");
            result=new WorldObject(id,contentId,old.Name,old.Position,old.RotationDegrees,old.Scale,ObjectState.Ready);
            objects[id]=result; return true;
        }
    }
    public WorldObject[] List() { lock(gate) return objects.Values.ToArray(); }
    public WorldObject Get(Guid id) { lock(gate) return objects[id]; }
    public WorldObject Move(Guid id,Vector3 absolute) { CheckPosition(absolute); return Change(id,absolute,null,null); }
    public WorldObject Rotate(Guid id,Vector3 degrees) { CheckRotation(degrees); return Change(id,null,degrees,null); }
    public WorldObject Scale(Guid id,float multiplier) { CheckScale(multiplier); return Change(id,null,null,multiplier); }
    WorldObject Change(Guid id,Vector3? position,Vector3? rotation,float? scale)
    {
        lock(gate) {
            var old=objects[id];
            var item=new WorldObject(id,old.ContentId,old.Name,position??old.Position,rotation??old.RotationDegrees,scale??old.Scale,old.State);
            objects[id]=item; return item;
        }
    }
    public bool Remove(Guid id) { lock(gate) return objects.Remove(id); }
    public bool Abandon(Guid id) { lock(gate) return objects.TryGetValue(id,out var item)&&item.State==ObjectState.Loading&&objects.Remove(id); }
}
