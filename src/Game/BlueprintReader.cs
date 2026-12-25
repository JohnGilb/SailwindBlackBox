using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using Component = UnityEngine.Component;

namespace BlackBox
{
    /// <summary>
    /// Copies a boat into a <see cref="BlueprintData"/>, a little in each frame, as only the game's own thread may read her.
    /// It copies and nothing more: paths, text and compression are left to another thread.
    /// Cargo, the player and Virtual Crew's people are left out, as they aren't the boat and would change the hash.
    /// </summary>
    internal sealed class BlueprintReader
    {
        private const int MostObjects = 6000, MostTriangles = 150000, MostFields = 48, MostItems = 16;

        private struct Waiting
        {
            public Transform Object;
            public int Parent;
        }

        /// <summary>What is known of a type of component, so that it is worked out once.</summary>
        private sealed class Kind
        {
            public ulong Hash;
            public FieldInfo[] Fields;
        }

        private static readonly Dictionary<Type, Kind> Kinds = new Dictionary<Type, Kind>();
        private static readonly object LeftOut = new object();

        private readonly Transform _boat;
        private readonly BlueprintData _data;
        private readonly Stopwatch _slice = new Stopwatch();
        private readonly IEnumerator<bool> _steps;
        private readonly List<Component> _components = new List<Component>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly HashSet<int> _wanted = new HashSet<int>();
        private double _allowed;
        private ulong _hash = 14695981039346656037;

        internal BlueprintReader(Transform boat, string reason)
        {
            _boat = boat;
            var saveable = boat.GetComponent<SaveableObject>();
            _data = new BlueprintData
            {
                Boat = Measure.Name(boat), Reason = reason, Game = Application.version, Id = saveable ? saveable.sceneIndex : -1,
                Captured = DateTime.UtcNow, GameHours = Measure.GameHours,
            };
            _steps = Steps().GetEnumerator();
        }

        /// <summary>Reads on for about <paramref name="ms"/> milliseconds; true once it is done.</summary>
        internal bool Step(double ms)
        {
            _allowed = ms;
            _slice.Reset();
            _slice.Start();
            bool more = _steps.MoveNext();
            double took = _slice.Elapsed.TotalMilliseconds;
            _data.Ms += took;
            _data.LongestMs = Math.Max(_data.LongestMs, took);
            _data.Frames++;
            return !more;
        }

        /// <summary>What was read, or null when the boat was gone before the end.</summary>
        internal BlueprintData Result => _boat ? _data : null;

        private bool TimeIsUp => _slice.Elapsed.TotalMilliseconds >= _allowed;

        private IEnumerable<bool> Steps()
        {
            foreach (var info in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
                if (!(info.Instance is null))
                    _data.Plugins[info.Instance.GetType().Assembly] = info.Metadata.Name + " " + info.Metadata.Version;

            foreach (bool _ in Read(_boat, _data.Hull, false))
                yield return true;
            var walk = _boat ? WalkCollider(_boat) : null;
            if (walk)
                foreach (bool _ in Read(walk, _data.Walk, true))
                    yield return true;

            int triangles = 0;
            for (int i = 0; i < _meshes.Count; i++)
            {
                if (TimeIsUp)
                    yield return true;
                var mesh = _meshes[i];
                var shape = new BlueprintData.Shape();
                _data.Meshes.Add(shape);
                if (!mesh)
                    continue;
                shape.Name = mesh.name;
                shape.VertexCount = mesh.vertexCount;
                if (!mesh.isReadable || !_wanted.Contains(i) || triangles >= MostTriangles)
                    continue;
                shape.Triangles = mesh.triangles;
                shape.Vertices = mesh.vertices;
                triangles += shape.Triangles.Length / 3;
            }
            _data.Hash = _hash.ToString("x16");
        }

        /// <summary>Where the player walks when aboard, or null.</summary>
        private static Transform WalkCollider(Transform boat)
        {
            var refs = boat.GetComponent<BoatRefs>();
            if (refs && refs.walkCol)
                return refs.walkCol;
            var embark = boat.GetComponentInChildren<BoatEmbarkCollider>(true);
            return embark ? embark.walkCollider : null;
        }

        private IEnumerable<bool> Read(Transform top, BlueprintData.Tree tree, bool walk)
        {
            var stack = new Stack<Waiting>();
            stack.Push(new Waiting { Object = top, Parent = -1 });
            while (stack.Count > 0)
            {
                if (TimeIsUp)
                    yield return true;
                var next = stack.Pop();
                var t = next.Object;
                if (!t)
                    continue;
                string name = t.name;
                t.GetComponents(_components);
                if (t != top && LeaveOut(name, tree))
                    continue;
                if (tree.Nodes.Count >= MostObjects)
                {
                    tree.Truncated = true;
                    yield break;
                }
                var node = new BlueprintData.Node
                {
                    Name = name, Parent = next.Parent, Off = !t.gameObject.activeSelf, Layer = t.gameObject.layer,
                    Tag = t.CompareTag("Untagged") ? null : t.tag,
                    Position = t.localPosition, Rotation = t.localRotation, Scale = t.localScale,
                };
                Mix(name);
                Mix((ulong)(next.Parent + 2));
                // Boat parts that aren't fitted are switched off, which shows in the walk colliders. In the hull, so are
                // lamps and the like, which come and go.
                if (walk)
                    Mix(node.Off ? 1UL : 0UL);
                foreach (var component in _components)
                    if (!(component is Transform) || component is null)
                        node.Components.Add(Read(component, t));
                int index = tree.Nodes.Count;
                tree.Nodes.Add(node);
                for (int i = t.childCount - 1; i >= 0; i--)
                    stack.Push(new Waiting { Object = t.GetChild(i), Parent = index });
            }
        }

        private bool LeaveOut(string name, BlueprintData.Tree tree)
        {
            if (name.StartsWith("VC_", StringComparison.Ordinal) || name.StartsWith("OVRPlayerController", StringComparison.Ordinal))
                return true;
            foreach (var c in _components)
                switch (c)
                {
                    case Camera _:
                    case CharacterController _:
                        return true;
                    case ShipItem _:
                    case ItemRigidbody _:
                        tree.CargoLeftOut++;
                        return true;
                }
            return false;
        }

        private BlueprintData.Component Read(Component c, Transform t)
        {
            var read = new BlueprintData.Component();
            if (!c) // Its script is missing, which is worth knowing.
            {
                Mix(3UL);
                return read;
            }
            read.Type = c.GetType();
            var kind = KindOf(read.Type);
            Mix(kind.Hash);
            read.Off = c is Behaviour behaviour ? !behaviour.enabled : c is Collider col && !col.enabled;
            try
            {
                switch (c)
                {
                    case Collider collider: read.Figures = Shape(collider, t); break;
                    case Rigidbody body: read.Figures = Figures(body); break;
                    case Joint joint: read.Figures = Figures(joint); break;
                }
            }
            catch (Exception e)
            {
                read.Figures = new BlueprintData.Fields().With("failed", e.GetType().Name + ": " + e.Message);
            }
            if (kind.Fields.Length > 0)
                read.Own = Fields(c, kind.Fields);
            return read;
        }

        private BlueprintData.Fields Shape(Collider collider, Transform t)
        {
            var figures = new BlueprintData.Fields();
            if (collider.isTrigger)
                figures.With("trigger", true);
            switch (collider)
            {
                case BoxCollider box: return figures.With("c", box.center).With("size", box.size);
                case SphereCollider sphere: return figures.With("c", sphere.center).With("r", sphere.radius);
                case CapsuleCollider capsule:
                    return figures.With("c", capsule.center).With("r", capsule.radius).With("h", capsule.height).With("dir", capsule.direction);
                case MeshCollider meshed:
                    figures.With("convex", meshed.convex);
                    var mesh = meshed.sharedMesh;
                    if (!mesh)
                        return figures;
                    int number = _meshes.IndexOf(mesh);
                    if (number < 0)
                    {
                        number = _meshes.Count;
                        _meshes.Add(mesh);
                    }
                    if (collider.enabled && t.gameObject.activeInHierarchy)
                        _wanted.Add(number);
                    return figures.With("mesh", number);
            }
            return figures.Count > 0 ? figures : null;
        }

        private static BlueprintData.Fields Figures(Rigidbody body) => new BlueprintData.Fields()
            .With("mass", body.mass).With("com", body.centerOfMass).With("inertia", body.inertiaTensor).With("inertiaRot", body.inertiaTensorRotation)
            .With("drag", body.drag).With("angularDrag", body.angularDrag).With("maxAngularVelocity", body.maxAngularVelocity)
            .With("kinematic", body.isKinematic).With("gravity", body.useGravity).With("interp", body.interpolation).With("constraints", body.constraints);

        private static BlueprintData.Fields Figures(Joint joint)
        {
            var figures = new BlueprintData.Fields().With("connected", joint.connectedBody ? joint.connectedBody.name : null)
                .With("anchor", joint.anchor).With("axis", joint.axis).With("breakForce", joint.breakForce);
            switch (joint)
            {
                case HingeJoint hinge:
                    var limits = hinge.limits;
                    var spring = hinge.spring;
                    var motor = hinge.motor;
                    figures.With("useLimits", hinge.useLimits).With("min", limits.min).With("max", limits.max)
                        .With("useSpring", hinge.useSpring).With("spring", spring.spring).With("damper", spring.damper).With("target", spring.targetPosition)
                        .With("useMotor", hinge.useMotor).With("motorForce", motor.force).With("motorVelocity", motor.targetVelocity);
                    break;
                case ConfigurableJoint free:
                    figures.With("motion", new BlueprintData.Items { Count = 3, First = new object[] { free.xMotion, free.yMotion, free.zMotion } })
                        .With("angular", new BlueprintData.Items { Count = 3, First = new object[] { free.angularXMotion, free.angularYMotion, free.angularZMotion } })
                        .With("lowX", free.lowAngularXLimit.limit).With("highX", free.highAngularXLimit.limit)
                        .With("y", free.angularYLimit.limit).With("z", free.angularZLimit.limit);
                    break;
            }
            return figures;
        }

        // ---------- the plain fields of the game's and mods' components ----------

        private static Kind KindOf(Type type)
        {
            if (Kinds.TryGetValue(type, out var kind))
                return kind;
            ulong hash = 14695981039346656037;
            foreach (char c in type.FullName)
                hash = (hash ^ c) * 1099511628211;
            var fields = new List<FieldInfo>();
            var seen = new HashSet<string>();
            // What Unity saves: public fields and those marked for it, up to the first class of its own.
            for (var t = type; t != null && !BlueprintData.IsUnity(t.Assembly); t = t.BaseType)
                foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.IsNotSerialized && (field.IsPublic || field.IsDefined(typeof(SerializeField), false)) && seen.Add(field.Name))
                        fields.Add(field);
            return Kinds[type] = new Kind { Hash = hash, Fields = fields.ToArray() };
        }

        private static BlueprintData.Fields Fields(Component c, FieldInfo[] fields)
        {
            var read = new BlueprintData.Fields();
            foreach (var field in fields)
            {
                if (read.Count >= MostFields)
                    break;
                object value;
                try { value = Plain(field.GetValue(c), field.FieldType, false); }
                catch { continue; }
                if (value != LeftOut)
                    read.With(field.Name, value);
            }
            return read;
        }

        /// <summary>A value that another thread can write out, or <see cref="LeftOut"/>.</summary>
        private static object Plain(object value, Type type, bool inList)
        {
            if (typeof(UnityEngine.Object).IsAssignableFrom(type))
                return value is UnityEngine.Object o && o ? o.name + " (" + o.GetType().Name + ")" : null;
            switch (value)
            {
                case null: return null;
                case bool _: case float _: case double _: case int _: case long _: case short _: case byte _:
                case string _: case Enum _: case Vector3 _: case Vector2 _: case Quaternion _:
                    return value;
                case AnimationCurve curve when !inList:
                    var keys = curve.keys;
                    return List(keys.Length, i => new Vector2(keys[i].time, keys[i].value));
                case IList list when !inList:
                    var element = type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : typeof(object);
                    var items = List(list.Count, i => Plain(list[i], element, true));
                    return Array.IndexOf(items.First, LeftOut) < 0 ? items : LeftOut;
                default: return LeftOut;
            }
        }

        private static BlueprintData.Items List(int count, Func<int, object> item)
        {
            var items = new BlueprintData.Items { Count = count, First = new object[Math.Min(count, MostItems)] };
            for (int i = 0; i < items.First.Length; i++)
                items.First[i] = item(i);
            return items;
        }

        private void Mix(ulong value) => _hash = (_hash ^ value) * 1099511628211;

        private void Mix(string text)
        {
            foreach (char c in text)
                _hash = (_hash ^ c) * 1099511628211;
        }
    }
}
