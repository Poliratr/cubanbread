using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LodAudit
{
    /// <summary>
    /// Follows playset_config.json, which the game rewrites as soon as a mod is subscribed, unsubscribed or switched on or off.
    /// Read-only. The mod folder is no proof of a subscription: the game can leave it behind after an unsubscribe.
    /// </summary>
    public sealed class PlaysetTracker
    {
        private readonly string _file;
        private DateTime _stamp;
        private string _playsetId;
        private readonly HashSet<string> _seen = new HashSet<string>(); // every mod the active playset held since the first read

        public PlaysetTracker(string cacheModsDir) { _file = Path.Combine(cacheModsDir, "playset_config.json"); }

        /// <summary>Mods that left the active playset since the first read.</summary>
        public int Unsubscribed { get; private set; }

        public bool FileChanged() { return File.GetLastWriteTimeUtc(_file) != _stamp; }

        /// <summary>Marks each mod on, off or removed. True when anything differs from before. Throws, changing nothing, when the file is unreadable.</summary>
        public bool Apply(ScanResult scan)
        {
            DateTime stamp = File.GetLastWriteTimeUtc(_file);
            JObject root;
            using (var reader = new JsonTextReader(new StreamReader(new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))))
                root = JObject.Load(reader);
            string id = (string)root["activePlaysetId"];
            JToken playset = root["playsets"].FirstOrDefault(p => (string)p["id"] == id);
            if (playset == null) throw new InvalidDataException("active playset not found");
            var anywhere = new HashSet<string>(root["playsets"].SelectMany(p => p["mods"]).Select(m => (string)m["sourceId"]));
            var here = new HashSet<string>(playset["mods"].Select(m => (string)m["sourceId"]));
            var on = new HashSet<string>(playset["mods"].Where(m => (bool?)m["isEnabled"] == true).Select(m => (string)m["sourceId"]));

            _stamp = stamp;
            if (id != _playsetId) _seen.Clear(); // another playset is not an unsubscribe
            _playsetId = id;
            _seen.UnionWith(here);
            int unsubscribed = _seen.Count(m => !here.Contains(m));
            bool changed = unsubscribed != Unsubscribed;
            Unsubscribed = unsubscribed;
            scan.Playset = (string)playset.SelectToken("presentation.name") ?? "";
            foreach (ModInfo mod in scan.Mods)
            {
                bool active = on.Contains(mod.Id);
                bool removed = !anywhere.Contains(mod.Id) || (_seen.Contains(mod.Id) && !here.Contains(mod.Id));
                changed |= active != mod.Active || removed != mod.Removed;
                mod.Active = active;
                mod.Removed = removed;
            }
            return changed;
        }
    }
}
