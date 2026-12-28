using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LodAudit
{
    public struct MeshUse
    {
        public string Ref;
        public long State;
        public bool Placeholder;
    }

    /// <summary>The few fields of one .Prefab file that matter for the audit.</summary>
    public sealed class PrefabInfo
    {
        public string Type = "";
        public string Name = "";
        public long IndexCount = -1; // -1 = this prefab is not a mesh
        public int Parts;   // objects placed on it (props, trees, ...)
        public int Effects; // lights, sounds, smoke
        public readonly List<string> LodRefs = new List<string>();
        public readonly List<MeshUse> Meshes = new List<MeshUse>();
        public bool HasOwnMesh { get { return IndexCount >= 0; } }
    }

    /// <summary>Reads a prefab saved in either of the game's two formats: JSON-like text or Odin binary.</summary>
    public static class PrefabReader
    {
        public static PrefabInfo Read(byte[] data)
        {
            var sink = new Sink();
            int start = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            int first = start;
            while (first < data.Length && data[first] <= 32) first++;
            if (first < data.Length && data[first] == (byte)'{') new TextWalker(data, first, sink).Run();
            else new BinaryWalker(data, sink).Run();
            return sink.Info;
        }

        /// <summary>Receives the walk events from both formats, so the rules exist only once.</summary>
        private sealed class Sink
        {
            public readonly PrefabInfo Info = new PrefabInfo();
            private readonly List<string> _path = new List<string>();

            public int Depth { get { return _path.Count; } }

            public void Enter(string name) { _path.Add(name); }

            public void Leave()
            {
                if (_path.Count == 0) throw new InvalidDataException("unbalanced prefab data");
                _path.RemoveAt(_path.Count - 1);
            }

            public void RootType(string type)
            {
                if (Info.Type.Length > 0) return;
                int bar = type.IndexOf('|');
                int comma = type.IndexOf(',');
                Info.Type = type.Substring(bar + 1, (comma < 0 ? type.Length : comma) - bar - 1);
            }

            public void Text(string name, string value)
            {
                if (Depth != 1) return;
                if (name == "$type") RootType(value);
                else if (name == "name") Info.Name = value;
            }

            public bool WantsNumber(string name)
            {
                return name == "m_IndexCount" || name == "m_RequireState" || name == "m_IsPlaceholder";
            }

            public void Number(string name, long value)
            {
                if (name == "m_IndexCount")
                {
                    if (Depth == 1) Info.IndexCount = value;
                    return;
                }
                int last = Info.Meshes.Count - 1;
                if (last < 0 || !_path.Contains("m_Meshes")) return;
                MeshUse use = Info.Meshes[last];
                if (name == "m_RequireState") use.State = value;
                else if (name == "m_IsPlaceholder") use.Placeholder = value != 0;
                Info.Meshes[last] = use;
            }

            public void Reference(string name, string value)
            {
                if (name == "m_Mesh" && _path.Contains("m_Meshes")) Info.Meshes.Add(new MeshUse { Ref = value });
                else if (name == "m_Object" && _path.Contains("m_SubObjects")) Info.Parts++;
                else if (name == "m_Effect" && _path.Contains("m_Effects")) Info.Effects++;
                else if (_path.Contains("m_LodMeshes")) Info.LodRefs.Add(value);
            }
        }

        private sealed class TextWalker
        {
            private readonly byte[] _d;
            private readonly Sink _sink;
            private int _p;

            public TextWalker(byte[] data, int start, Sink sink) { _d = data; _p = start; _sink = sink; }

            public void Run()
            {
                string key = null;
                while (_p < _d.Length)
                {
                    byte c = _d[_p];
                    if (c <= 32 || c == ',') { _p++; continue; }
                    if (c == '{' || c == '[') { _sink.Enter(key); key = null; _p++; continue; }
                    if (c == '}' || c == ']') { _sink.Leave(); key = null; _p++; continue; }
                    if (c == '"')
                    {
                        string s = ReadString();
                        SkipSpace();
                        if (_p < _d.Length && _d[_p] == ':') { key = s; _p++; }
                        else { _sink.Text(key, s); key = null; }
                        continue;
                    }
                    int from = _p;
                    while (_p < _d.Length && _d[_p] > 32 && _d[_p] != ',' && _d[_p] != '}' && _d[_p] != ']' && _d[_p] != '"') _p++;
                    if (_p < _d.Length && _d[_p] == '"')
                    {
                        // $fstrref:"CID:..." and the like
                        string r = ReadString();
                        _sink.Reference(key, r);
                    }
                    else if (key != null && _sink.WantsNumber(key)) _sink.Number(key, ToNumber(Encoding.ASCII.GetString(_d, from, _p - from)));
                    key = null;
                }
                if (_sink.Depth != 0) throw new InvalidDataException("prefab text ended early");
            }

            private static long ToNumber(string s)
            {
                if (s == "true") return 1;
                if (s == "false" || s == "null") return 0;
                return long.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            }

            private void SkipSpace() { while (_p < _d.Length && _d[_p] <= 32) _p++; }

            private string ReadString()
            {
                int from = ++_p;
                bool escaped = false;
                while (_d[_p] != '"')
                {
                    if (_d[_p] == '\\') { escaped = true; _p++; }
                    _p++;
                }
                string s = Encoding.UTF8.GetString(_d, from, _p - from);
                _p++;
                return escaped ? Unescape(s) : s;
            }

            private static string Unescape(string s)
            {
                var b = new StringBuilder(s.Length);
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] != '\\' || i + 1 >= s.Length) { b.Append(s[i]); continue; }
                    char c = s[++i];
                    if (c == 'n') b.Append('\n');
                    else if (c == 'r') b.Append('\r');
                    else if (c == 't') b.Append('\t');
                    else if (c == 'b') b.Append('\b');
                    else if (c == 'f') b.Append('\f');
                    else if (c == 'u' && i + 4 < s.Length) { b.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                    else b.Append(c);
                }
                return b.ToString();
            }
        }

        private sealed class BinaryWalker
        {
            private readonly byte[] _d;
            private readonly Sink _sink;
            private int _p;

            public BinaryWalker(byte[] data, Sink sink) { _d = data; _sink = sink; }

            public void Run()
            {
                while (_p < _d.Length)
                {
                    byte tag = _d[_p++];
                    switch (tag)
                    {
                        case 0x01: Node(Str(), true); break;
                        case 0x02: Node(null, true); break;
                        case 0x03: Node(Str(), false); break;
                        case 0x04: Node(null, false); break;
                        case 0x05: _sink.Leave(); break;
                        case 0x06: Skip(8); _sink.Enter(null); break;
                        case 0x07: _sink.Leave(); break;
                        case 0x08: { int n = Int(); int size = Int(); Skip(checked(n * size)); break; }
                        case 0x09: Str(); Skip(4); break;
                        case 0x0A: Skip(4); break;
                        case 0x0B: Str(); Skip(4); break;
                        case 0x0C: Skip(4); break;
                        case 0x0D: Str(); Skip(16); break;
                        case 0x0E: Skip(16); break;
                        case 0x0F: case 0x11: case 0x2B: Num(Str(), 1); break;
                        case 0x13: case 0x15: case 0x25: Num(Str(), 2); break;
                        case 0x17: case 0x19: Num(Str(), 4); break;
                        case 0x1B: case 0x1D: Num(Str(), 8); break;
                        case 0x10: case 0x12: case 0x2C: Skip(1); break;
                        case 0x14: case 0x16: case 0x26: Skip(2); break;
                        case 0x18: case 0x1A: case 0x20: Skip(4); break;
                        case 0x1C: case 0x1E: case 0x22: Skip(8); break;
                        case 0x1F: Str(); Skip(4); break;
                        case 0x21: Str(); Skip(8); break;
                        case 0x23: Str(); Skip(16); break;
                        case 0x24: Skip(16); break;
                        case 0x27: { string n = Str(); _sink.Text(n, Str()); break; }
                        case 0x28: Str(); break;
                        case 0x29: Str(); Skip(16); break;
                        case 0x2A: Skip(16); break;
                        case 0x2D: Str(); break;
                        case 0x2E: break;
                        case 0x31: _p = _d.Length; break;
                        case 0x32: { string n = Str(); _sink.Reference(n, Str()); break; }
                        case 0x33: _sink.Reference(null, Str()); break;
                        default: throw new InvalidDataException("unknown entry 0x" + tag.ToString("X2") + " at " + (_p - 1));
                    }
                }
                if (_sink.Depth != 0) throw new InvalidDataException("binary prefab ended early");
            }

            private void Node(string name, bool isReference)
            {
                byte tag = _d[_p++];
                if (tag == 0x2F) { Skip(4); string type = Str(); if (_sink.Depth == 0) _sink.RootType(type); }
                else if (tag == 0x30) Skip(4);
                else if (tag != 0x2E) throw new InvalidDataException("bad type entry 0x" + tag.ToString("X2") + " at " + (_p - 1));
                if (isReference) Skip(4);
                _sink.Enter(name);
            }

            private void Num(string name, int size)
            {
                if (_sink.WantsNumber(name))
                {
                    long v = size == 1 ? _d[_p] : size == 2 ? BitConverter.ToInt16(_d, _p) : size == 4 ? BitConverter.ToInt32(_d, _p) : BitConverter.ToInt64(_d, _p);
                    _sink.Number(name, v);
                }
                Skip(size);
            }

            private int Int() { int v = BitConverter.ToInt32(_d, _p); _p += 4; return v; }

            private void Skip(int n)
            {
                if (n < 0 || _p + n > _d.Length) throw new InvalidDataException("binary prefab ended early");
                _p += n;
            }

            private string Str()
            {
                bool wide = _d[_p++] == 1;
                int chars = Int();
                int bytes = wide ? checked(chars * 2) : chars;
                int from = _p;
                Skip(bytes);
                return wide ? Encoding.Unicode.GetString(_d, from, bytes) : Encoding.GetEncoding(28591).GetString(_d, from, bytes);
            }
        }
    }
}
