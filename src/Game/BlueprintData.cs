using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// What <see cref="BlueprintReader"/> copied from one boat: plain values, nothing of Unity's own, so that all the
    /// slow work of writing it out happens on another thread.
    ///
    /// One JSON object, with each boat object and mesh on a line of its own:
    ///  - v, boat, id (the game's sceneIndex), hash (the same through a session
    ///    for as long as she is made of the same things; boarding her adds some), reason, captured
    ///    (UTC), g (game hours), game, ms (what reading it cost the game: total, longest in one frame, frames);
    ///  - origin: which assemblies, and so which mods, her components come from;
    ///  - hull: her objects. walk: the copy of her decks the player walks on, which the game keeps apart from the hull.
    ///    Both: objects (how many), items (cargo left out), truncated, list. In the list: p (path from the top one), off, l
    ///    (layer), tag, x (local [position, rotation, scale]), c (components: t type, off, asm for a mod's, their figures,
    ///    and in f the plain fields of the game's and mods' own);
    ///  - meshes: what colliders' "mesh" numbers count from 0: n, vc and tc (vertices and triangles), v (x, y, z of each),
    ///    t (three vertices a triangle). No v and t when the mesh can't be read or only switched-off parts use it.
    /// Colliders have their shape (c centre, size, r, h, dir); never the look of the boat.
    /// </summary>
    internal sealed class BlueprintData
    {
        internal const int Version = 1;
        private const int LongestString = 96;

        internal sealed class Node
        {
            public string Name, Tag;
            public int Parent; // in its list; -1 for the top one
            public bool Off;
            public int Layer;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
            public readonly List<Component> Components = new List<Component>();
        }

        internal sealed class Component
        {
            public Type Type; // null when its script is missing
            public bool Off;
            public Fields Figures, Own;
        }

        internal sealed class Fields : List<KeyValuePair<string, object>>
        {
            internal Fields With(string name, object value)
            {
                Add(new KeyValuePair<string, object>(name, value));
                return this;
            }
        }

        /// <summary>The first items of a list, and how many there are.</summary>
        internal sealed class Items
        {
            public int Count;
            public object[] First;
        }

        internal sealed class Tree
        {
            public readonly List<Node> Nodes = new List<Node>();
            public int CargoLeftOut;
            public bool Truncated;
        }

        internal sealed class Shape
        {
            public string Name;
            public int VertexCount;
            public Vector3[] Vertices;
            public int[] Triangles;
        }

        internal string Boat, Reason, Game, Hash;
        internal int Id = -1;
        internal DateTime Captured;
        internal double GameHours, Ms, LongestMs;
        internal int Frames;
        internal readonly Tree Hull = new Tree(), Walk = new Tree();
        internal readonly List<Shape> Meshes = new List<Shape>();
        internal Dictionary<Assembly, string> Plugins = new Dictionary<Assembly, string>();

        // ---------- writing, on any thread ----------

        internal byte[] Gzip()
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionMode.Compress))
                using (var writer = new StreamWriter(gzip, new UTF8Encoding(false)))
                    Write(writer);
                return output.ToArray();
            }
        }

        internal void Write(TextWriter writer)
        {
            var sb = new StringBuilder(64 * 1024);
            var chars = new char[8 * 1024];
            void Flush(int over)
            {
                if (sb.Length <= over)
                    return;
                for (int at = 0; at < sb.Length; at += chars.Length)
                {
                    int count = Math.Min(chars.Length, sb.Length - at);
                    sb.CopyTo(at, chars, 0, count);
                    writer.Write(chars, 0, count);
                }
                sb.Length = 0;
            }

            string head = Json.Object().Int("v", Version).Str("boat", Boat).Int("id", Id).Str("hash", Hash).Str("reason", Reason)
                .Str("captured", Captured.ToString("yyyy-MM-ddTHH:mm:ssZ")).Num("g", GameHours, 4).Str("game", Game)
                .Raw("ms", Json.Object().Num("total", Ms, 1).Num("longest", LongestMs, 2).Int("frames", Frames).ToString())
                .Raw("origin", Origin()).ToString();
            sb.Append(head, 0, head.Length - 1);
            foreach (var tree in new[] { new { Name = "hull", Of = Hull }, new { Name = "walk", Of = Walk } })
            {
                string about = Json.Object().Int("objects", tree.Of.Nodes.Count).Int("items", tree.Of.CargoLeftOut).Bool("truncated", tree.Of.Truncated).ToString();
                sb.Append(",\n\"").Append(tree.Name).Append("\":").Append(about, 0, about.Length - 1).Append(",\"list\":[");
                var paths = new string[tree.Of.Nodes.Count];
                for (int i = 0; i < paths.Length; i++)
                {
                    var node = tree.Of.Nodes[i];
                    paths[i] = node.Parent < 0 ? "" : paths[node.Parent].Length == 0 ? node.Name : paths[node.Parent] + "/" + node.Name;
                    sb.Append(i == 0 ? "\n" : ",\n");
                    Append(sb, node, paths[i]);
                    Flush(32 * 1024);
                }
                sb.Append("]}");
            }
            sb.Append(",\n\"meshes\":[");
            for (int i = 0; i < Meshes.Count; i++)
            {
                var mesh = Meshes[i];
                string about = Json.Object().Str("n", mesh.Name).Int("vc", mesh.VertexCount).ToString();
                sb.Append(i == 0 ? "\n" : ",\n").Append(about, 0, about.Length - 1);
                if (mesh.Vertices != null)
                {
                    sb.Append(",\"tc\":").Append(mesh.Triangles.Length / 3).Append(",\"v\":[");
                    for (int n = 0; n < mesh.Vertices.Length; n++)
                    {
                        if (n > 0) sb.Append(',');
                        Triple(sb, mesh.Vertices[n]);
                        Flush(32 * 1024);
                    }
                    sb.Append("],\"t\":[");
                    for (int n = 0; n < mesh.Triangles.Length; n++)
                    {
                        if (n > 0) sb.Append(',');
                        Number(sb, mesh.Triangles[n], 0);
                        Flush(32 * 1024);
                    }
                    sb.Append(']');
                }
                sb.Append('}');
            }
            sb.Append("]}\n");
            Flush(0);
        }

        private string Origin()
        {
            var counts = Hull.Nodes.Concat(Walk.Nodes).SelectMany(n => n.Components).Where(c => c.Type != null && !IsUnity(c.Type.Assembly))
                .GroupBy(c => c.Type.Assembly).OrderByDescending(g => g.Count());
            return "[" + string.Join(",", counts.Select(g =>
            {
                var json = Json.Object().Str("asm", g.Key.GetName().Name).Str("ver", g.Key.GetName().Version?.ToString()).Int("components", g.Count());
                if (Plugins.TryGetValue(g.Key, out string plugin))
                    json.Str("plugin", plugin);
                return json.ToString();
            }).ToArray()) + "]";
        }

        private static void Append(StringBuilder sb, Node node, string path)
        {
            sb.Append("{\"p\":");
            Json.AppendString(sb, path);
            if (node.Off)
                sb.Append(",\"off\":true");
            sb.Append(",\"l\":").Append(node.Layer);
            if (node.Tag != null)
            {
                sb.Append(",\"tag\":");
                Json.AppendString(sb, node.Tag);
            }
            sb.Append(",\"x\":[");
            Value(sb, node.Position);
            sb.Append(',');
            Value(sb, node.Rotation);
            sb.Append(',');
            Value(sb, node.Scale);
            sb.Append("],\"c\":[");
            for (int i = 0; i < node.Components.Count; i++)
            {
                var c = node.Components[i];
                sb.Append(i == 0 ? "{\"t\":" : ",{\"t\":");
                bool mod = c.Type != null && !IsUnity(c.Type.Assembly) && !IsGame(c.Type.Assembly);
                Json.AppendString(sb, c.Type == null ? "(missing script)" : mod ? c.Type.FullName : c.Type.Name);
                if (c.Off)
                    sb.Append(",\"off\":true");
                if (mod)
                {
                    sb.Append(",\"asm\":");
                    Json.AppendString(sb, c.Type.Assembly.GetName().Name);
                }
                if (c.Figures != null)
                    Append(sb.Append(','), c.Figures);
                if (c.Own != null && c.Own.Count > 0)
                {
                    Append(sb.Append(",\"f\":{"), c.Own);
                    sb.Append('}');
                }
                sb.Append('}');
            }
            sb.Append("]}");
        }

        private static void Append(StringBuilder sb, Fields fields)
        {
            for (int i = 0; i < fields.Count; i++)
            {
                if (i > 0) sb.Append(',');
                Json.AppendString(sb, fields[i].Key);
                Value(sb.Append(':'), fields[i].Value);
            }
        }

        private static void Value(StringBuilder sb, object value)
        {
            switch (value)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case float f: Number(sb, f, 4); break;
                case double d: Number(sb, d, 4); break;
                case string s:
                    // The file goes in as it is, so this is where text is scrubbed.
                    s = Scrubber.Clean(s, Scrubber.UserProfile());
                    Json.AppendString(sb, s.Length > LongestString ? s.Substring(0, LongestString) + "…" : s);
                    break;
                case Enum e: Json.AppendString(sb, e.ToString()); break;
                case Vector3 v: Triple(sb.Append('['), v); sb.Append(']'); break;
                case Vector2 v:
                    Number(sb.Append('['), v.x, 3);
                    Number(sb.Append(','), v.y, 3);
                    sb.Append(']');
                    break;
                case Quaternion q:
                    Number(sb.Append('['), q.x, 4);
                    Number(sb.Append(','), q.y, 4);
                    Number(sb.Append(','), q.z, 4);
                    Number(sb.Append(','), q.w, 4);
                    sb.Append(']');
                    break;
                case Items items:
                    sb.Append("{\"n\":").Append(items.Count).Append(",\"items\":[");
                    for (int i = 0; i < items.First.Length; i++)
                    {
                        if (i > 0) sb.Append(',');
                        Value(sb, items.First[i]);
                    }
                    sb.Append("]}");
                    break;
                default: sb.Append(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)); break; // whole numbers
            }
        }

        private static void Triple(StringBuilder sb, Vector3 v)
        {
            Number(sb, v.x, 3);
            Number(sb.Append(','), v.y, 3);
            Number(sb.Append(','), v.z, 3);
        }

        /// <summary>As <see cref="Json.AppendNumber"/>, without making a string: a boat has a hundred thousand of them.</summary>
        internal static void Number(StringBuilder sb, double value, int decimals)
        {
            if (!(Math.Abs(value) < 1e12)) // or not a number
            {
                Json.AppendNumber(sb, value, decimals);
                return;
            }
            long unit = 1;
            for (int i = 0; i < decimals; i++)
                unit *= 10;
            long all = (long)Math.Round(Math.Abs(value) * unit);
            if (value < 0 && all > 0)
                sb.Append('-');
            long whole = all / unit, rest = all % unit, digit = 1;
            while (whole / digit >= 10)
                digit *= 10;
            for (; digit > 0; digit /= 10)
                sb.Append((char)('0' + whole / digit % 10));
            if (rest == 0)
                return;
            sb.Append('.');
            for (unit /= 10; rest > 0; rest %= unit, unit /= 10)
            {
                sb.Append((char)('0' + rest / unit));
                if (unit == 1)
                    break;
            }
        }

        internal static bool IsGame(Assembly assembly) => assembly.GetName().Name == "Assembly-CSharp";

        internal static bool IsUnity(Assembly assembly)
        {
            string name = assembly.GetName().Name;
            return name.StartsWith("UnityEngine", StringComparison.Ordinal) || name.StartsWith("Unity.", StringComparison.Ordinal)
                || name == "mscorlib" || name == "System" || name.StartsWith("System.", StringComparison.Ordinal);
        }
    }
}
