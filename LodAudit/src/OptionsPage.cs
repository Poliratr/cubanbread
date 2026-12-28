using System.Collections.Generic;
using Colossal.Localization;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Unity.Entities;

namespace LodAudit
{
    /// <summary>The "LOD Audit" page in the game's Options menu: one button that opens the panel. Nothing is saved.</summary>
    public sealed class OptionsPage : ModSetting
    {
        public OptionsPage(IMod mod) : base(mod) { }

        [SettingsUIButton]
        public bool Open
        {
            set { World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<LodAuditUISystem>().OpenFromOptions(); }
        }

        public override void SetDefaults() { }

        public Dictionary<string, string> Texts()
        {
            return new Dictionary<string, string>
            {
                { GetSettingsLocaleID(), "LOD Audit" },
                { GetOptionLabelLocaleID(nameof(Open)), "Open LOD Audit" },
                { GetOptionDescLocaleID(nameof(Open)), "Lists the triangles per LOD, sub objects, effects and textures of every subscribed mod, with its mod ID." }
            };
        }

        public void Register()
        {
            LocalizationManager texts = GameManager.instance.localizationManager;
            texts.AddSource(texts.fallbackLocaleId, new MemorySource(Texts()));
            RegisterInOptionsUI();
        }
    }
}
