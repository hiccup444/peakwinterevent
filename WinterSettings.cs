using System;
using BepInEx.Configuration;
using ExitGames.Client.Photon;

namespace PeakWinterEvent
{
    [Flags]
    internal enum WinterFeatures
    {
        None = 0,
        ChristmasAirport = 1,
        SnowTerrain = 2,
        FallingSnow = 4,
        HolidayPiles = 8,
        GiftLuggage = 16,
        BingBongHat = 32,
        IdolHat = 64,
        ExpandedBiomes = 128,
        WinterReskins = 256,
        CampfireLights = 512,
        Snowmen = 1024,
        CustomWinterItems = 2048,
        ChristmasVoid = 4096,
        CapybaraSprings = 8192,
        AlpineWind = 16384,
        ScoutTracks = 32768,
        OriginalWinterUpdate = ChristmasAirport | SnowTerrain | FallingSnow | HolidayPiles | GiftLuggage | BingBongHat | IdolHat,
        All = OriginalWinterUpdate | ExpandedBiomes | WinterReskins | CampfireLights | Snowmen | CustomWinterItems | ChristmasVoid | CapybaraSprings | ScoutTracks
    }

    internal static class WinterSettings
    {
        internal const string RoomKey = "hiccup.winter.settings";
        internal const string AlpineWindLabel = "Alpine wind in other biomes";
        internal const string AlpineWindWarning = "WARNING: This is VERY hard, and may even be impossible to win.";
        internal const string PlayerVersionKey = "hiccup.winter.version";
        internal static readonly (WinterFeatures Flag, string Label)[] Choices =
        {
            (WinterFeatures.ChristmasAirport, "Christmas Airport"),
            (WinterFeatures.SnowTerrain, "Snow-covered biomes"),
            (WinterFeatures.FallingSnow, "Falling snow"),
            (WinterFeatures.ExpandedBiomes, "Winter in additional biomes"),
            (WinterFeatures.HolidayPiles, "Holiday snow piles"),
            (WinterFeatures.GiftLuggage, "Gift-wrapped luggage"),
            (WinterFeatures.BingBongHat, "Santa hat on Bing Bong"),
            (WinterFeatures.IdolHat, "Santa hat on Ancient Idol"),
            (WinterFeatures.WinterReskins, "Winter Reskins"),
            (WinterFeatures.CampfireLights, "Campfire string lights"),
            (WinterFeatures.Snowmen, "Rare snowmen"),
            (WinterFeatures.CustomWinterItems, "Custom Winter Items"),
            (WinterFeatures.ChristmasVoid, "Christmas Void"),
            (WinterFeatures.CapybaraSprings, "Capybara hot springs"),
            (WinterFeatures.AlpineWind, AlpineWindLabel),
            (WinterFeatures.ScoutTracks, "Scout tracks in snow")
        };

        private static readonly ConfigEntry<bool>[] Entries = new ConfigEntry<bool>[Choices.Length];
        internal static void Bind(ConfigFile config)
        {
            bool autoSave = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                for (int i = 0; i < Choices.Length; i++)
                {
                    bool startsOn = (WinterFeatures.All & Choices[i].Flag) != 0;
                    string description = Choices[i].Flag switch
                    {
                        WinterFeatures.ChristmasAirport => "Decorate the Airport when you host. This also selects the winter background on your own main menu.",
                        WinterFeatures.WinterReskins => "Use holiday looks for gear, the Scoutmaster and the rescue sleigh. On the winter main menu, the Santa Scoutmaster visits the capybara pool.",
                        WinterFeatures.FallingSnow => "Add outdoor flurries and a light haze over the distant mountain.",
                        WinterFeatures.AlpineWind => AlpineWindWarning + " Add shared Alpine gusts on eligible climbs. Scouts have 30 seconds of shelter after spawning and can take shelter at campfires.",
                        _ => "Enable this feature when starting a new lobby or solo run."
                    };
                    Entries[i] = config.Bind("Hosting", Choices[i].Label, startsOn, description);
                }
            }
            finally { config.SaveOnConfigSet = autoSave; }
            if (autoSave) config.Save();
        }

        internal static void ApplyPreset(WinterFeatures preset)
        {
            var config = Entries[0].ConfigFile;
            bool autoSave = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                for (int i = 0; i < Choices.Length; i++)
                    Entries[i].Value = (preset & Choices[i].Flag) != 0;
            }
            finally { config.SaveOnConfigSet = autoSave; }
            if (autoSave) config.Save();
        }

        internal static bool Toggle(int index) => Entries[index].Value = !Entries[index].Value;
        internal static bool Enabled(int index) => Entries[index].Value;
        internal static WinterFeatures Preferences()
        {
            var result = WinterFeatures.None;
            for (int i = 0; i < Entries.Length; i++)
                if (Enabled(i)) result |= Choices[i].Flag;
            return result;
        }
    }

    internal sealed class RoomFeatures
    {
        internal const float SyncGrace = 3f;
        private readonly float started;
        private bool haveHostSettings;
        internal RoomFeatures(float started) { this.started = started; }
        internal WinterFeatures Active { get; private set; }

        internal bool Resolve(Hashtable properties, float now, out bool fallback)
        {
            fallback = false;
            if (properties?[WinterSettings.RoomKey] is int mask &&
                (mask & ~(int)(WinterFeatures.All | WinterFeatures.AlpineWind)) == 0)
            {
                Active = (WinterFeatures)mask;
                haveHostSettings = true;
            }
            // Keep the last host settings during a sync gap.
            if (haveHostSettings) return true;
            if (now - started < SyncGrace) return false;
            fallback = true;
            Active = WinterFeatures.All;
            return true;
        }
    }
}
