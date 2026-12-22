// Reads a save file in .NET's binary form (the MS-NRBF record stream BinaryFormatter writes) into "path -> value" pairs
// (review C2). It only reads bytes: no type is loaded and no object is made, so a file can't run anything. Pure, so
// DisastersTests covers it without the game.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DisastersSelfTest
{
    internal static class SaveDump
    {
        private const int DepthLimit = 200;

        private sealed class Ref { internal int Id; }

        private sealed class Obj
        {
            internal string Type;
            internal string[] Names;
            internal byte[] Kinds, Prims;
            internal object[] Values;
        }

        private sealed class Arr { internal List<object> Items = new List<object>(); }

        /// <summary>A primitive and where its bytes start in the file.</summary>
        private sealed class Prim { internal string Text; internal int At; }

        private sealed class Nulls { internal int Count; }

        private sealed class End { }

        private sealed class Reader
        {
            private readonly MemoryStream _stream;
            private readonly BinaryReader _in;
            private readonly Dictionary<int, Obj> _classes = new Dictionary<int, Obj>();
            internal readonly Dictionary<int, object> Objects = new Dictionary<int, object>();
            internal int Root;
            private int _depth;

            internal Reader(byte[] bytes)
            {
                _stream = new MemoryStream(bytes, false);
                _in = new BinaryReader(_stream, Encoding.UTF8);
            }

            private int Count()
            {
                int n = _in.ReadInt32();
                if (n < 0 || n > _stream.Length) throw new FormatException("bad count " + n);
                return n;
            }

            internal void Read()
            {
                if (_in.ReadByte() != 0) throw new FormatException("not a binary save");
                Root = _in.ReadInt32();
                _in.ReadInt32();
                if (_in.ReadInt32() != 1 || _in.ReadInt32() != 0) throw new FormatException("unknown version");
                while (!(Record() is End)) { }
                if (_stream.Position != _stream.Length) throw new FormatException("bytes after the end");
            }

            private Obj Header(bool types, bool library)
            {
                if (!types) throw new FormatException("a class without member types");
                var o = new Obj();
                int id = _in.ReadInt32();
                o.Type = _in.ReadString();
                int n = Count();
                o.Names = new string[n];
                for (int i = 0; i < n; i++) o.Names[i] = _in.ReadString();
                o.Kinds = _in.ReadBytes(n);
                o.Prims = new byte[n];
                for (int i = 0; i < n; i++) o.Prims[i] = TypeInfo(o.Kinds[i]);
                if (library) _in.ReadInt32();
                _classes[id] = o;
                return Members(id, o);
            }

            private byte TypeInfo(byte kind)
            {
                switch (kind)
                {
                    case 0:
                    case 7: return _in.ReadByte();
                    case 3: _in.ReadString(); return 0;
                    case 4: _in.ReadString(); _in.ReadInt32(); return 0;
                    case 1:
                    case 2:
                    case 5:
                    case 6: return 0;
                    default: throw new FormatException("unknown member kind " + kind);
                }
            }

            private Obj Members(int id, Obj shape)
            {
                var o = new Obj { Type = shape.Type, Names = shape.Names, Kinds = shape.Kinds, Prims = shape.Prims,
                                  Values = new object[shape.Names.Length] };
                Objects[id] = o;
                for (int i = 0; i < o.Values.Length; i++) o.Values[i] = o.Kinds[i] == 0 ? Primitive(o.Prims[i]) : Value();
                return o;
            }

            private object Value()
            {
                var value = Record();
                if (value is End || value is Nulls) throw new FormatException("a record out of place");
                return value;
            }

            private void Elements(Arr a, int length)
            {
                while (a.Items.Count < length)
                {
                    var item = Record();
                    if (item is End) throw new FormatException("an array cut short");
                    if (item is Nulls nulls)
                    {
                        if (nulls.Count > length - a.Items.Count) throw new FormatException("too many nulls");
                        for (int i = 0; i < nulls.Count; i++) a.Items.Add(null);
                    }
                    else a.Items.Add(item);
                }
            }

            private object Record()
            {
                if (++_depth > DepthLimit) throw new FormatException("nested too deep");
                try
                {
                    byte type = _in.ReadByte();
                    switch (type)
                    {
                        case 1:
                        {
                            int id = _in.ReadInt32();
                            return Members(id, _classes[_in.ReadInt32()]);
                        }
                        case 2:
                        case 3: return Header(false, false);
                        case 4: return Header(true, false);
                        case 5: return Header(true, true);
                        case 6:
                        {
                            int id = _in.ReadInt32();
                            var text = Primitive(18);
                            Objects[id] = text;
                            return text;
                        }
                        case 7: return BinaryArray();
                        case 8: return Primitive(_in.ReadByte());
                        case 9: return new Ref { Id = _in.ReadInt32() };
                        case 10: return null;
                        case 11: return new End();
                        case 12:
                            _in.ReadInt32();
                            _in.ReadString();
                            return Record();
                        case 13: return new Nulls { Count = _in.ReadByte() };
                        case 14: return new Nulls { Count = Count() };
                        case 15:
                        {
                            var a = new Arr();
                            Objects[_in.ReadInt32()] = a;
                            int n = Count();
                            byte prim = _in.ReadByte();
                            for (int i = 0; i < n; i++) a.Items.Add(Primitive(prim));
                            return a;
                        }
                        case 16:
                        case 17:
                        {
                            var a = new Arr();
                            Objects[_in.ReadInt32()] = a;
                            Elements(a, Count());
                            return a;
                        }
                        default: throw new FormatException("unknown record " + type);
                    }
                }
                finally { _depth--; }
            }

            private Arr BinaryArray()
            {
                var a = new Arr();
                Objects[_in.ReadInt32()] = a;
                byte shape = _in.ReadByte();
                int rank = Count();
                long length = 1;
                for (int i = 0; i < rank; i++)
                {
                    length *= Count();
                    if (length > _stream.Length) throw new FormatException("array too long");
                }
                if (shape >= 3)
                    for (int i = 0; i < rank; i++) _in.ReadInt32();
                byte kind = _in.ReadByte();
                byte prim = TypeInfo(kind);
                if (kind == 0)
                    for (int i = 0; i < length; i++) a.Items.Add(Primitive(prim));
                else Elements(a, (int)length);
                return a;
            }

            private Prim Primitive(byte type)
            {
                var p = new Prim { At = (int)_stream.Position };
                var inv = CultureInfo.InvariantCulture;
                switch (type)
                {
                    case 1: p.Text = _in.ReadBoolean() ? "True" : "False"; break;
                    case 2: p.Text = _in.ReadByte().ToString(inv); break;
                    case 3: p.Text = _in.ReadChar().ToString(); break;
                    case 5: p.Text = _in.ReadString(); break;
                    case 6: p.Text = _in.ReadDouble().ToString("R", inv); break;
                    case 7: p.Text = _in.ReadInt16().ToString(inv); break;
                    case 8: p.Text = _in.ReadInt32().ToString(inv); break;
                    case 9:
                    case 12:
                    case 13: p.Text = _in.ReadInt64().ToString(inv); break;
                    case 10: p.Text = _in.ReadSByte().ToString(inv); break;
                    case 11: p.Text = _in.ReadSingle().ToString("R", inv); break;
                    case 14: p.Text = _in.ReadUInt16().ToString(inv); break;
                    case 15: p.Text = _in.ReadUInt32().ToString(inv); break;
                    case 16: p.Text = _in.ReadUInt64().ToString(inv); break;
                    case 17: p.Text = "null"; break;
                    case 18: p.Text = _in.ReadString(); break;
                    default: throw new FormatException("unknown primitive " + type);
                }
                return p;
            }
        }

        private sealed class Walker
        {
            internal Reader Read;
            internal readonly Dictionary<string, string> Into = new Dictionary<string, string>(StringComparer.Ordinal);
            internal Dictionary<string, int> Offsets;
            private readonly HashSet<object> _open = new HashSet<object>();

            private object Follow(object v) => v is Ref r ? Read.Objects[r.Id] : v;

            private static string Join(string path, string name) => path.Length == 0 ? name : path + "." + name;

            private static object Member(Obj o, string name)
            {
                int i = Array.IndexOf(o.Names, name);
                if (i < 0) throw new FormatException(o.Type + " has no " + name);
                return o.Values[i];
            }

            // "<Name>k__BackingField" is the property Name.
            private static string Plain(string name) =>
                name.Length > 0 && name[0] == '<' && name.IndexOf('>') > 1 ? name.Substring(1, name.IndexOf('>') - 1) : name;

            private string GuidText(Obj o)
            {
                int N(string name) => int.Parse(((Prim)Member(o, name)).Text, CultureInfo.InvariantCulture);
                return new Guid(N("_a"), (short)N("_b"), (short)N("_c"), (byte)N("_d"), (byte)N("_e"), (byte)N("_f"),
                                (byte)N("_g"), (byte)N("_h"), (byte)N("_i"), (byte)N("_j"), (byte)N("_k")).ToString();
            }

            private void List(List<object> items, int count, string path)
            {
                if (count < 0 || count > items.Count) throw new FormatException("bad list size");
                var used = items.Take(count).Select(Follow).ToList();
                // An emptied list has to show up too.
                Into[path + "[count]"] = count.ToString(CultureInfo.InvariantCulture);
                if (count > 0 && used.All(i => i is Obj o && o.Type == "System.Guid"))
                {
                    var sorted = used.Select(i => GuidText((Obj)i)).OrderBy(g => g, StringComparer.Ordinal).ToList();
                    for (int i = 0; i < count; i++) Into[path + "[" + i + "]"] = sorted[i];
                    return;
                }
                for (int i = 0; i < count; i++) Value(used[i], path + "[" + i + "]");
            }

            internal void Value(object v, string path)
            {
                v = Follow(v);
                if (v == null) Into[path] = "null";
                else if (v is Prim p)
                {
                    // Active missions keep their state as a JSON text inside the binary file.
                    var json = p.Text.Length > 1 && (p.Text[0] == '{' || p.Text[0] == '[') ? SaveDiff.Flatten(p.Text) : null;
                    if (json != null && !json.ContainsKey("(whole file)"))
                        foreach (var one in json) Into[path + (one.Key.StartsWith("[") || one.Key.StartsWith("{") ? "" : ".") + one.Key] = one.Value;
                    else Into[path] = p.Text;
                    if (Offsets != null) Offsets[path] = p.At;
                }
                else
                {
                    if (!_open.Add(v)) { Into[path] = "(loop)"; return; }
                    if (v is Arr a) List(a.Items, a.Items.Count, path);
                    else Object((Obj)v, path);
                    _open.Remove(v);
                }
            }

            private void Object(Obj o, string path)
            {
                if (o.Type == "System.Guid")
                {
                    Into[path] = GuidText(o);
                    if (Offsets != null) Offsets[path] = ((Prim)Member(o, "_a")).At;
                }
                else if (o.Type.StartsWith("System.Collections.Generic.List`1", StringComparison.Ordinal))
                    List(((Arr)Follow(Member(o, "_items"))).Items, int.Parse(((Prim)Member(o, "_size")).Text, CultureInfo.InvariantCulture), path);
                else if (o.Type.StartsWith("System.Collections.Generic.Dictionary`2", StringComparison.Ordinal))
                {
                    // Entries by key, so that their order doesn't count.
                    var pairs = o.Names.Contains("KeyValuePairs") ? ((Arr)Follow(Member(o, "KeyValuePairs"))).Items : new List<object>();
                    Into[path + "[count]"] = pairs.Count.ToString(CultureInfo.InvariantCulture);
                    foreach (var pair in pairs.Select(x => (Obj)Follow(x)))
                    {
                        var key = Follow(Member(pair, "key"));
                        var name = key is Prim k ? k.Text : key is Obj g && g.Type == "System.Guid" ? GuidText(g)
                            : throw new FormatException("a dictionary key that is no plain value");
                        Value(Member(pair, "value"), path + "{" + name + "}");
                    }
                }
                else
                {
                    // A class of the game's own that is a list: its entries, then its own fields.
                    bool list = o.Names.Contains("List`1+_items");
                    if (list)
                        List(((Arr)Follow(Member(o, "List`1+_items"))).Items,
                             int.Parse(((Prim)Member(o, "List`1+_size")).Text, CultureInfo.InvariantCulture), path);
                    for (int i = 0; i < o.Names.Length; i++)
                        if (!list || !o.Names[i].StartsWith("List`1+", StringComparison.Ordinal))
                            Value(o.Values[i], Join(path, Plain(o.Names[i])));
                }
            }
        }

        /// <summary>Every value in a binary save by its path. Throws for anything it can't read whole.</summary>
        /// <param name="offsets">If given, filled with where each plain value's bytes start (the tests edit them).</param>
        internal static Dictionary<string, string> Read(byte[] bytes, Dictionary<string, int> offsets = null)
        {
            var reader = new Reader(bytes);
            reader.Read();
            var walker = new Walker { Read = reader, Offsets = offsets };
            walker.Value(reader.Objects[reader.Root], "");
            return walker.Into;
        }
    }
}
