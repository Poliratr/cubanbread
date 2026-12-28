using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LodAudit
{
    public sealed class ModInfo
    {
        public string Id;
        public int Version;
        public string Name;
        public string Author = "";
        public bool Active; // in the active playset and switched on
        public bool Removed; // unsubscribed; its folder can still be there
        public long TextureBytes; // unpacked size of all its texture files
        public readonly List<AssetInfo> Assets = new List<AssetInfo>();
    }

    public sealed class AssetInfo
    {
        public ModInfo Mod;
        public string Name;
        public string Kind;
        public int[] Lods = new int[0]; // triangles per level, 0 = closest; empty when it only uses base-game meshes
        public int Parts;
        public int Effects;
        public int Meshes;      // own meshes counted
        public int GameMeshes;  // base-game meshes it also uses; their triangles are not in these files
        public int Missing;     // meshes that no installed mod provides
        public int Close { get { return Lods.Length == 0 ? 0 : Lods[0]; } }
        public int Far { get { return Lods.Length == 0 ? 0 : Lods[Lods.Length - 1]; } }
    }

    public sealed class ScanResult
    {
        public List<ModInfo> Mods = new List<ModInfo>();
        public List<AssetInfo> Assets = new List<AssetInfo>();
        public List<string> Errors = new List<string>();
        public double Seconds;
        public string Playset = "";
    }

    /// <summary>
    /// Reads the triangle, part, light and texture counts out of every subscribed mod folder (.cache/Mods/pdx_mods/ID_VERSION).
    /// Read-only: it never writes to or locks a mod file.
    /// </summary>
    public sealed class Scanner
    {
        private readonly string _modsDir;
        private int _done;
        private int _total;

        private readonly PlaysetTracker _playset;

        public Scanner(string cacheModsDir, PlaysetTracker playset = null)
        {
            _modsDir = cacheModsDir;
            _playset = playset ?? new PlaysetTracker(cacheModsDir);
        }

        public int Done { get { return Volatile.Read(ref _done); } }
        public int Total { get { return Volatile.Read(ref _total); } }

        private sealed class Package
        {
            public ModInfo Mod;
            public string Dir;
            public readonly Dictionary<string, PrefabInfo> ByCid = new Dictionary<string, PrefabInfo>();
            public readonly List<PrefabInfo> Prefabs = new List<PrefabInfo>();
            public readonly List<string> Errors = new List<string>();
        }

        public ScanResult Run(int threads)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var result = new ScanResult();
            List<Package> packages = FindPackages();
            Volatile.Write(ref _total, packages.Count);

            int next = -1;
            var workers = new List<Thread>();
            for (int t = 0; t < threads; t++)
            {
                var worker = new Thread(() =>
                {
                    int i;
                    while ((i = Interlocked.Increment(ref next)) < packages.Count)
                    {
                        ReadPackage(packages[i]);
                        Interlocked.Increment(ref _done);
                    }
                });
                worker.IsBackground = true;
                worker.Priority = ThreadPriority.BelowNormal;
                worker.Start();
                workers.Add(worker);
            }
            foreach (Thread w in workers) w.Join();

            var all = new Dictionary<string, PrefabInfo>();
            foreach (Package p in packages)
                foreach (KeyValuePair<string, PrefabInfo> e in p.ByCid) all[e.Key] = e.Value;

            foreach (Package p in packages)
            {
                foreach (PrefabInfo prefab in p.Prefabs)
                {
                    AssetInfo asset = Measure(prefab, p, all);
                    if (asset == null) continue;
                    p.Mod.Assets.Add(asset);
                    result.Assets.Add(asset);
                }
                result.Mods.Add(p.Mod);
                result.Errors.AddRange(p.Errors);
            }
            try { AddNames(result); }
            catch (Exception x) { result.Errors.Add("mod names: " + x.Message); }
            try { _playset.Apply(result); }
            catch (Exception x) { result.Errors.Add("playset: " + x.Message); }
            result.Seconds = clock.Elapsed.TotalSeconds;
            return result;
        }

        /// <summary>One package per mod id: the highest version when an old folder was left behind.</summary>
        private List<Package> FindPackages()
        {
            var best = new Dictionary<string, Package>();
            foreach (string dir in Directory.GetDirectories(Path.Combine(_modsDir, "pdx_mods")))
            {
                string[] parts = Path.GetFileName(dir).Split(new[] { '_' });
                int id, version;
                if (parts.Length != 2 || !int.TryParse(parts[0], out id) || !int.TryParse(parts[1], out version)) continue;
                Package old;
                if (best.TryGetValue(parts[0], out old) && old.Mod.Version > version) continue;
                best[parts[0]] = new Package { Dir = dir, Mod = new ModInfo { Id = parts[0], Version = version, Name = "Mod " + parts[0] } };
            }
            return best.Values.ToList();
        }

        private static bool IsTexture(string file)
        {
            string x = Path.GetExtension(file).ToLowerInvariant();
            return x == ".texture" || x == ".vttexture" || x == ".vtsurface" || x == ".midmips";
        }

        private static void ReadPackage(Package p)
        {
            string[] files;
            try { files = Directory.GetFiles(p.Dir, "*", SearchOption.AllDirectories); }
            catch (Exception x) { p.Errors.Add(p.Dir + ": " + x.Message); return; }
            foreach (string file in files)
            {
                try
                {
                    if (file.EndsWith(".cok", StringComparison.OrdinalIgnoreCase)) ReadCok(p, file);
                    else if (file.EndsWith(".Prefab", StringComparison.OrdinalIgnoreCase))
                        Add(p, File.ReadAllBytes(file), File.Exists(file + ".cid") ? File.ReadAllText(file + ".cid") : null, file);
                    else if (IsTexture(file)) p.Mod.TextureBytes += new FileInfo(file).Length;
                }
                catch (Exception x) { p.Errors.Add(file + ": " + x.Message); }
            }
        }

        private static void ReadCok(Package p, string file)
        {
            // Share everything: the game keeps packages open while it runs.
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, false, Encoding.UTF8))
            {
                var ids = new Dictionary<string, ZipArchiveEntry>();
                foreach (ZipArchiveEntry e in zip.Entries)
                    if (e.FullName.EndsWith(".Prefab.cid", StringComparison.OrdinalIgnoreCase)) ids[e.FullName] = e;
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (IsTexture(e.FullName)) p.Mod.TextureBytes += e.Length;
                    if (!e.FullName.EndsWith(".Prefab", StringComparison.OrdinalIgnoreCase)) continue;
                    ZipArchiveEntry cid;
                    ids.TryGetValue(e.FullName + ".cid", out cid);
                    Add(p, ReadEntry(e), cid == null ? null : Encoding.UTF8.GetString(ReadEntry(cid)), file + "|" + e.FullName);
                }
            }
        }

        private static byte[] ReadEntry(ZipArchiveEntry e)
        {
            var data = new byte[checked((int)e.Length)];
            using (Stream s = e.Open())
            {
                int at = 0;
                while (at < data.Length)
                {
                    int n = s.Read(data, at, data.Length - at);
                    if (n <= 0) throw new EndOfStreamException(e.FullName);
                    at += n;
                }
            }
            return data;
        }

        private static void Add(Package p, byte[] data, string cid, string where)
        {
            PrefabInfo info;
            try { info = PrefabReader.Read(data); }
            catch (Exception x) { p.Errors.Add(where + ": " + x.Message); return; }
            if (cid != null)
            {
                // Some mods ship the same prefab twice, inside the package and loose beside it.
                string key = "CID:" + cid.Trim();
                if (p.ByCid.ContainsKey(key)) return;
                p.ByCid[key] = info;
            }
            p.Prefabs.Add(info);
        }

        private static PrefabInfo Find(string reference, Package p, Dictionary<string, PrefabInfo> all)
        {
            PrefabInfo info;
            if (!p.ByCid.TryGetValue(reference, out info) && !all.TryGetValue(reference, out info)) return null;
            return info.HasOwnMesh ? info : null;
        }

        /// <summary>Triangles of one mesh, closest first. The game itself orders LODs by size, largest first.</summary>
        private static List<long> Levels(PrefabInfo mesh, Package p, Dictionary<string, PrefabInfo> all)
        {
            var lods = new List<long>();
            foreach (string r in mesh.LodRefs)
            {
                PrefabInfo lod = Find(r, p, all);
                if (lod != null) lods.Add(lod.IndexCount / 3);
            }
            lods.Sort((a, b) => b.CompareTo(a));
            lods.Insert(0, mesh.IndexCount / 3);
            return lods;
        }

        private static AssetInfo Measure(PrefabInfo prefab, Package p, Dictionary<string, PrefabInfo> all)
        {
            if (prefab.Type == "Game.Prefabs.RenderPrefab") return null; // a mesh; counted through the assets that use it
            var asset = new AssetInfo { Mod = p.Mod, Name = CleanName(prefab.Name), Kind = KindOf(prefab.Type), Parts = prefab.Parts, Effects = prefab.Effects };
            var used = new List<KeyValuePair<long, List<long>>>();
            if (prefab.HasOwnMesh) used.Add(new KeyValuePair<long, List<long>>(0, Levels(prefab, p, all)));
            else
            {
                foreach (MeshUse use in prefab.Meshes)
                {
                    if (use.Placeholder) continue;
                    PrefabInfo mesh = Find(use.Ref, p, all);
                    if (mesh != null) used.Add(new KeyValuePair<long, List<long>>(use.State, Levels(mesh, p, all)));
                    else if (use.Ref.StartsWith("UnityGUID:", StringComparison.Ordinal)) asset.GameMeshes++;
                    else asset.Missing++;
                }
            }
            if (used.Count == 0) return asset.Parts + asset.Effects > 0 ? asset : null;
            asset.Meshes = used.Count;

            // Meshes tied to a state (cold / warm, left / right traffic) replace each other,
            // so count the always-on meshes plus the heaviest single state.
            foreach (long state in used.Select(u => u.Key).Distinct().ToList())
            {
                List<List<long>> together = used.Where(u => u.Key == 0 || u.Key == state).Select(u => u.Value).ToList();
                var sum = new int[together.Max(l => l.Count)];
                for (int i = 0; i < sum.Length; i++) sum[i] = checked((int)together.Sum(l => l[Math.Min(i, l.Count - 1)]));
                if (asset.Lods.Length == 0 || sum[0] > asset.Close || (sum[0] == asset.Close && sum[sum.Length - 1] > asset.Far)) asset.Lods = sum;
            }
            return asset;
        }

        private static string CleanName(string s) { return string.Join(" ", s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)); }

        private static string KindOf(string type)
        {
            string s = type.Substring(type.LastIndexOf('.') + 1);
            if (s.EndsWith("Prefab", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 6);
            if (s == "StaticObject") return "Prop";
            if (s == "BuildingExtension") return "Extension";
            return s;
        }

        private void AddNames(ScanResult result)
        {
            Dictionary<string, ModInfo> byId = result.Mods.ToDictionary(m => m.Id);
            var exact = new HashSet<string>();
            using (var reader = new JsonTextReader(OpenText("pdx_mods_cache.json")))
            {
                while (reader.Read())
                {
                    if (reader.TokenType != JsonToken.StartObject || reader.Path.Length == 0) continue;
                    JObject o = JObject.Load(reader);
                    ModInfo mod;
                    string id = (string)o["id"];
                    if (id == null || !byId.TryGetValue(id, out mod) || exact.Contains(id)) continue;
                    mod.Name = CleanName((string)o["displayName"] ?? mod.Name);
                    mod.Author = (string)o["author"] ?? "";
                    if ((string)o["version"] == mod.Version.ToString()) exact.Add(id);
                }
            }
        }

        private StreamReader OpenText(string name)
        {
            return new StreamReader(new FileStream(Path.Combine(_modsDir, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        }
    }
}
