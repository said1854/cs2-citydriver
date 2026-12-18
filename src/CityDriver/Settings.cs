using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Game.UI;

namespace CityDriver
{
    /// <summary>Player options, shown under Options and saved by the game's own settings system.</summary>
    [FileLocation("ModsSettings/CityDriver/CityDriver")]
    public sealed class Settings : ModSetting
    {
        public const int MinSteering = 40, MaxSteering = 160, SteeringStep = 10;
        public const int MinTopSpeed = 60, MaxTopSpeed = 240, TopSpeedStep = 20;

        public Settings(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        [SettingsUISlider(min = MinSteering, max = MaxSteering, step = SteeringStep, unit = Unit.kPercentage)]
        public int SteeringSensitivity { get; set; }

        [SettingsUISlider(min = MinTopSpeed, max = MaxTopSpeed, step = TopSpeedStep, unit = Unit.kInteger)]
        public int TopSpeedKmh { get; set; }

        public bool Miles { get; set; }

        /// <summary>Off (ghost mode) by default.</summary>
        public bool Solid { get; set; }

        /// <summary>Last used camera view; changed while driving, so not listed under Options.</summary>
        [SettingsUIHidden]
        public int CameraView { get; set; }

        /// <summary>The help window opens by itself until it has been closed once.</summary>
        [SettingsUIHidden]
        public bool HelpSeen { get; set; }

        [SettingsUIHidden]
        public bool HidePanel { get; set; }

        public override void SetDefaults()
        {
            SteeringSensitivity = 80;
            TopSpeedKmh = 140;
            Miles = false;
            Solid = false;
            HelpSeen = false;
            HidePanel = false;
            CameraView = (int)CityDriver.CameraView.Close;
        }

        public void Register(IMod mod)
        {
            GameManager.instance.localizationManager.AddSource("en-US", new English(this));
            RegisterInOptionsUI();
            AssetDatabase.global.LoadSettings("CityDriver", this, new Settings(mod));
        }

        private sealed class English : IDictionarySource
        {
            private readonly Settings m_Settings;

            public English(Settings settings) => m_Settings = settings;

            public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors,
                Dictionary<string, int> indexCounts)
            {
                return new Dictionary<string, string>
                {
                    { m_Settings.GetSettingsLocaleID(), "CityDriver" },
                    { m_Settings.GetOptionLabelLocaleID(nameof(SteeringSensitivity)), "Steering sensitivity" },
                    { m_Settings.GetOptionDescLocaleID(nameof(SteeringSensitivity)), "How fast and how far the wheels turn." },
                    { m_Settings.GetOptionLabelLocaleID(nameof(TopSpeedKmh)), "Top speed (km/h)" },
                    { m_Settings.GetOptionDescLocaleID(nameof(TopSpeedKmh)), "Highest speed of the car you drive." },
                    { m_Settings.GetOptionLabelLocaleID(nameof(Miles)), "Speedometer in mph" },
                    { m_Settings.GetOptionDescLocaleID(nameof(Miles)), "Show miles per hour instead of km/h." },
                    { m_Settings.GetOptionLabelLocaleID(nameof(Solid)), "Solid mode" },
                    { m_Settings.GetOptionDescLocaleID(nameof(Solid)), "Crash into vehicles and buildings. Off: pass through everything." },
                };
            }

            public void Unload()
            {
            }
        }
    }
}
