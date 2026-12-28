using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LodAudit
{
    /// <summary>What the panel asks for. Field names are the JSON names the UI sends.</summary>
    public sealed class Query
    {
        public string view = "assets"; // assets | mods
        public string sort = "far";    // far | lod0 | lod1 | lod2 | lod3 | parts | effects | textures | name | kind | id | mod | problem | count | bad
        public bool desc = true;
        public string search = "";
        public bool flagged;
        public bool active;
        public int page;
    }

    public sealed class Row
    {
        public string name;
        public string kind;
        public string mod;
        public string id;
        public bool on;
        public int[] lods;
        public int parts;
        public int effects;
        public int textures; // MB, always the whole mod
        public string[] flags;
        public int count;   // mods view: number of assets
        public int bad;     // mods view: number of flagged assets
        public string note;
    }

    public sealed class Page
    {
        public string view;
        public int page;
        public int pages;
        public int total;
        public List<Row> rows;
    }

    /// <summary>Turns a scan plus a query into the one page of rows the panel shows.</summary>
    public static class ListView
    {
        public const int PageSize = 100;

        // Measured 2026-12-27 on the 4,438 buildings of the eight official region packs (99th percentile):
        // 1,024 triangles at the last LOD, 118,967 at LOD0, 278 sub objects, 82 effects.
        public const int FarLimit = 1024;
        public const int CloseLimit = 118967;
        public const int PartsLimit = 278;
        public const int EffectsLimit = 82;

        public static string[] Flags(AssetInfo a)
        {
            var flags = new List<string>();
            if (a.Far > FarLimit) flags.Add(a.Lods.Length == 1 ? "NO LODS" : "LAST LOD");
            else if (a.Close > CloseLimit) flags.Add("LOD0");
            if (a.Parts > PartsLimit) flags.Add("SUB OBJECTS");
            if (a.Effects > EffectsLimit) flags.Add("EFFECTS");
            return flags.ToArray();
        }

        private static int Megabytes(ModInfo m) { return (int)(m.TextureBytes / 1000000); }

        private static int Level(int[] lods, int level) { return lods.Length == 0 ? 0 : lods[Math.Min(level, lods.Length - 1)]; }

        public static string Build(ScanResult scan, Query q)
        {
            IEnumerable<Row> rows = q.view == "mods" ? ModRows(scan, q) : AssetRows(scan, q);
            List<Row> list = Sort(rows, q).ToList();
            int pages = Math.Max(1, (list.Count + PageSize - 1) / PageSize);
            int page = Math.Max(0, Math.Min(q.page, pages - 1));
            return JsonConvert.SerializeObject(new Page
            {
                view = q.view, page = page, pages = pages, total = list.Count,
                rows = list.Skip(page * PageSize).Take(PageSize).ToList()
            });
        }

        private static bool Has(string text, string word) { return text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0; }

        private static string[] Words(Query q) { return (q.search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries); }

        private static IEnumerable<Row> AssetRows(ScanResult scan, Query q)
        {
            string[] words = Words(q);
            foreach (AssetInfo a in scan.Assets)
            {
                if (a.Mod.Removed || (q.active && !a.Mod.Active)) continue;
                string[] flags = Flags(a);
                if (q.flagged && flags.Length == 0) continue;
                if (!words.All(w => a.Mod.Id == w || Has(a.Name, w) || Has(a.Mod.Name, w) || Has(a.Mod.Author, w) || Has(a.Kind, w))) continue;
                string note = "";
                if (a.GameMeshes > 0) note = "+" + a.GameMeshes + " base-game";
                if (a.Missing > 0) note += (note.Length > 0 ? ", " : "") + a.Missing + " missing";
                yield return new Row { name = a.Name, kind = a.Kind, mod = a.Mod.Name, id = a.Mod.Id, on = a.Mod.Active, lods = a.Lods, parts = a.Parts, effects = a.Effects, textures = Megabytes(a.Mod), flags = flags, note = note };
            }
        }

        private static IEnumerable<Row> ModRows(ScanResult scan, Query q)
        {
            string[] words = Words(q);
            foreach (ModInfo m in scan.Mods)
            {
                if (m.Removed || m.Assets.Count == 0 || (q.active && !m.Active)) continue;
                int bad = m.Assets.Count(a => Flags(a).Length > 0);
                if (q.flagged && bad == 0) continue;
                if (!words.All(w => m.Id == w || Has(m.Name, w) || Has(m.Author, w))) continue;
                // Per level, the heaviest asset of the mod at that distance.
                var top = new int[m.Assets.Max(a => a.Lods.Length)];
                for (int i = 0; i < top.Length; i++) top[i] = m.Assets.Max(a => Level(a.Lods, i));
                yield return new Row { name = m.Name, kind = m.Author, mod = m.Name, id = m.Id, on = m.Active, lods = top, parts = m.Assets.Max(a => a.Parts), effects = m.Assets.Max(a => a.Effects), textures = Megabytes(m), flags = new string[0], count = m.Assets.Count, bad = bad, note = "" };
            }
        }

        private static IEnumerable<Row> Sort(IEnumerable<Row> rows, Query q)
        {
            Func<Row, long> number = null;
            Func<Row, string> text = null;
            Func<Row, bool> blank = r => false; // cells shown as "-" stay at the bottom in both directions
            if (q.sort == "name") text = r => r.name;
            else if (q.sort == "mod") text = r => r.mod;
            else if (q.sort == "kind") text = r => r.kind;
            else if (q.sort == "problem") { text = r => string.Join(" + ", r.flags); blank = r => r.flags.Length == 0; }
            else if (q.sort == "bad") number = r => r.bad;
            else if (q.sort == "id") number = r => long.Parse(r.id);
            else if (q.sort == "count") number = r => r.count;
            else if (q.sort == "parts") number = r => r.parts;
            else if (q.sort == "effects") number = r => r.effects;
            else if (q.sort == "textures") number = r => r.textures;
            else if (q.sort != null && q.sort.StartsWith("lod", StringComparison.Ordinal))
            {
                int level = int.Parse(q.sort.Substring(3));
                number = r => Level(r.lods, level);
                blank = r => r.lods.Length <= level;
            }
            else { number = r => Level(r.lods, int.MaxValue); blank = r => r.lods.Length == 0; }

            IOrderedEnumerable<Row> filled = rows.OrderBy(blank);
            IOrderedEnumerable<Row> sorted = number != null
                ? (q.desc ? filled.ThenByDescending(number) : filled.ThenBy(number))
                : (q.desc ? filled.ThenByDescending(text, StringComparer.OrdinalIgnoreCase) : filled.ThenBy(text, StringComparer.OrdinalIgnoreCase));
            return sorted.ThenByDescending(r => Level(r.lods, 0)).ThenBy(r => r.name, StringComparer.OrdinalIgnoreCase);
        }
    }
}
