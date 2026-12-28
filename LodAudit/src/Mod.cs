using System;
using System.IO;
using System.Threading;
using Colossal.Logging;
using Colossal.PSI.Common;
using Colossal.PSI.Environment;
using Colossal.PSI.PdxSdk;
using Colossal.UI.Binding;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.UI;
using Game.UI.InGame;
using Game.UI.Menu;
using Newtonsoft.Json;
using UnityEngine;

namespace LodAudit
{
    public sealed class Mod : IMod
    {
        public static readonly ILog Log = LogManager.GetLogger("LodAudit").SetShowsErrorsInUI(false);
        private OptionsPage _options;

        public void OnLoad(UpdateSystem updateSystem)
        {
            updateSystem.UpdateAt<LodAuditUISystem>(SystemUpdatePhase.UIUpdate);
            _options = new OptionsPage(this);
            _options.Register();
            Log.Info("LodAudit loaded");
        }

        public void OnDispose()
        {
            _options?.UnregisterInOptionsUI();
            _options = null;
        }
    }

    /// <summary>Feeds the panel. Nothing is scanned until the panel is opened for the first time.</summary>
    public partial class LodAuditUISystem : UISystemBase
    {
        private const string Group = "lodAudit";

        private ValueBinding<bool> _visible;
        private ValueBinding<string> _status;
        private ValueBinding<string> _page;
        private readonly Query _query = new Query();
        private Scanner _scanner;
        private volatile ScanResult _finished; // handed over by the scan thread
        private volatile string _failed;
        private ScanResult _scan;
        private bool _running;
        private int _shownDone = -1;
        private PlaysetTracker _playset;
        private float _nextCheck;
        private bool _playsetWarned;

        protected override void OnCreate()
        {
            base.OnCreate();
            _playset = new PlaysetTracker(ModsDir);
            AddBinding(_visible = new ValueBinding<bool>(Group, "visible", false));
            AddBinding(_status = new ValueBinding<string>(Group, "status", "{}"));
            AddBinding(_page = new ValueBinding<string>(Group, "page", "{}"));
            AddBinding(new TriggerBinding(Group, "toggle", Toggle));
            AddBinding(new TriggerBinding(Group, "rescan", StartScan));
            AddBinding(new TriggerBinding<string>(Group, "query", SetQuery));
            AddBinding(new TriggerBinding<string>(Group, "copy", id => GUIUtility.systemCopyBuffer = id));
            AddBinding(new TriggerBinding<string>(Group, "open", OpenStorePage));
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            if (!_running) { FollowPlayset(); return; }
            if (_failed != null)
            {
                _running = false;
                _status.Update(JsonConvert.SerializeObject(new { phase = "error", message = _failed }));
                return;
            }
            if (_finished != null)
            {
                _running = false;
                _scan = _finished;
                _finished = null;
                foreach (string e in _scan.Errors) Mod.Log.Warn(e);
                Mod.Log.Info("Scan: " + _scan.Mods.Count + " mods, " + _scan.Assets.Count + " assets, " + _scan.Errors.Count + " unreadable, " + _scan.Seconds.ToString("0.0") + " s");
                Show();
                return;
            }
            int done = _scanner.Done;
            if (done == _shownDone) return;
            _shownDone = done;
            _status.Update(JsonConvert.SerializeObject(new { phase = "scanning", done, total = _scanner.Total }));
        }

        private static string ModsDir { get { return Path.Combine(EnvPath.kUserDataPath, ".cache", "Mods"); } }

        private void Show()
        {
            _status.Update(JsonConvert.SerializeObject(new
            {
                phase = "ready", mods = _scan.Mods.Count, assets = _scan.Assets.Count, errors = _scan.Errors.Count, playset = _scan.Playset, unsubscribed = _playset.Unsubscribed,
                farLimit = ListView.FarLimit, closeLimit = ListView.CloseLimit, partsLimit = ListView.PartsLimit, effectsLimit = ListView.EffectsLimit
            }));
            _page.Update(ListView.Build(_scan, _query));
        }

        /// <summary>While the panel is open, drops unsubscribed mods from the list within a second.</summary>
        private void FollowPlayset()
        {
            if (_scan == null || !_visible.value || UnityEngine.Time.realtimeSinceStartup < _nextCheck) return;
            _nextCheck = UnityEngine.Time.realtimeSinceStartup + 1f;
            try
            {
                if (_playset.FileChanged() && _playset.Apply(_scan)) Show();
                _playsetWarned = false;
            }
            catch (Exception x)
            {
                // The game may be writing the file at this moment; the next check tries again.
                if (!_playsetWarned) Mod.Log.Info("Playset not readable, trying again: " + x.Message);
                _playsetWarned = true;
            }
        }

        private void Toggle()
        {
            _visible.Update(!_visible.value);
            if (_visible.value && _scan == null) StartScan();
        }

        /// <summary>Called by the button on the Options page: leaves Options, so the panel is not hidden behind it.</summary>
        public void OpenFromOptions()
        {
            if (GameManager.instance.gameMode == GameMode.MainMenu) World.GetExistingSystemManaged<MenuUISystem>().activeScreen = MenuUISystem.MenuScreen.Menu;
            if (GameManager.instance.gameMode == GameMode.Game) World.GetExistingSystemManaged<GameScreenUISystem>().SetScreen(GameScreenUISystem.GameScreen.Main);
            if (!_visible.value) Toggle();
        }

        private void StartScan()
        {
            if (_running) return;
            _running = true;
            _finished = null;
            _failed = null;
            _shownDone = -1;
            var scanner = new Scanner(ModsDir, _playset);
            _scanner = scanner;
            int threads = Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
            var thread = new Thread(() =>
            {
                try { _finished = scanner.Run(threads); }
                catch (Exception x) { Mod.Log.Error(x); _failed = x.Message; }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private void SetQuery(string json)
        {
            JsonConvert.PopulateObject(json, _query);
            if (_scan != null) _page.Update(ListView.Build(_scan, _query));
        }

        private static void OpenStorePage(string id)
        {
            try
            {
                PdxSdkPlatform pdx = PlatformManager.instance.GetPSI<PdxSdkPlatform>("PdxSdk");
                if (pdx != null && pdx.isModsUIAvailable) { pdx.ShowModDetail(id); return; }
            }
            catch (Exception x) { Mod.Log.Warn(x); }
            Application.OpenURL("https://mods.paradoxplaza.com/mods/" + id + "/Windows");
        }
    }
}
