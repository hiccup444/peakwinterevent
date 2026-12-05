using System;
using UnityEngine;

namespace PeakWinterEvent
{
    internal readonly struct GingerbreadLook : IEquatable<GingerbreadLook>
    {
        // Cookie saves store these indices. Append new styles.
        private static readonly string[] Eyes = Names("Eye_", "Basic Aggro Almond Angry Anime Concern Cry Eyeliner Half Inverted Lashes Real Sad Shine Small Squint Surprised Tired");
        private static readonly string[] Mouths = Names("Mouth_", "Smile Aggro CalArts Cat Cheek Cringe Drool Frown Kissy Labu Nonplussed O Sad Smirk Squiggle Teeth Triangle Vamp Wacky");
        private static readonly string[] Accessories = Names("Accessory_", "None Aviator Bow Brows_Angry Brows_Dot Brows_Thick Charlie Cheekbones Eyepatch Face_Paint Glasses_Broken Glasses_Round Groucho JaggedHair Microbangs PartedHair RaisedBrow Scar Scar2 ThirdEye Tiny_Sunglasses");
        private static readonly string[] Hats = Names("Hat_", "0_Cap 1_Beret 2_Fedora 3_Propeller 04_Straw 05_Aviator 06_Sailor 07_Medic 08_Midsummer 09_Mushroom 10_Crab 11_Courier 12_Scoutmaster 13_Bandana 14_NinjaHeadband 15_ChefHat 16_WizardHat 17_WolfEars 18_Crown 19_Goat 20_DesertHat 21_Visor 22_SunHat 23_Cowboy 24_BingBong 25_RacingHelmet 26_Astronaut 27_Pumpkin 28_Mummy 29_Antlers 30_Gnome 31_PlagueDoctor 32_ClimbingHelmet 33_Drinks 34_Fairy 35_Sprout 36_Flapper 37_Jester 38_SleepyGuy 39_Arrow 40_Laurel 41_Knight 42_Frog 43_Gothic 44_Starboy");
        private static readonly string[] Fits = Names("Fit_", "Seagull_Shorts Seagull_Skirt Astronaut Aviator Balloon_Shorts Balloon_Skirt Bundled_Blue Bundled_Pink Castaway_Shorts Castaway_Skirt Climber Cookie_Shorts Cookie_Skirt Cowboy Fairy Gnome Gothic GreenTeeCargo Jester Knight Mummy PlagueDoctor Sailor_Shorts Sailor_Skirt Scoutmaster_Shorts Scoutmaster_Skirt SkeletonOnesie SleepyGuy Starboy Toga Tropical_Shorts Tropical_Skirt Turtle_Shorts Turtle_Skirt");
        private static readonly string[] Sashes = Names("Sash_", "0 1 2 3 4 5 6 7 8 9");
        private const DataEntryKey ColorKey = (DataEntryKey)0xE0;
        private const DataEntryKey DetailsKey = (DataEntryKey)0xE1;
        internal readonly int ColorRgb, Details;
        internal static GingerbreadLook Default => new GingerbreadLook(0xF1AA43, 0);

        private GingerbreadLook(int color, int details) { ColorRgb = color; Details = details; }

        private static string[] Names(string prefix, string words) =>
            Array.ConvertAll(words.Split(' '), word => prefix + word);

        private static CustomizationOption At(CustomizationOption[] options, int index) =>
            options != null && index >= 0 && index < options.Length ? options[index] : null;

        private static int Index(CustomizationOption option, string[] names)
        {
            if (!option) return 0;
            return Math.Max(0, Array.IndexOf(names, option.name));
        }

        internal static GingerbreadLook From(CharacterCustomizationData data, Customization catalog)
        {
            if (data == null || !catalog) return Default;
            var skin = At(catalog.skins, data.currentSkin);
            Color32 color = skin ? skin.color : Default.Ink;
            var fit = At(catalog.fits, data.currentOutfit);
            var eye = Index(At(catalog.eyes, data.currentEyes), Eyes);
            var mouth = Index(At(catalog.mouths, data.currentMouth), Mouths);
            var accessory = Index(At(catalog.accessories, data.currentAccessory), Accessories);
            var hat = Index(At(catalog.hats, fit && fit.overrideHat ? fit.overrideHatIndex : data.currentHat), Hats);
            var sash = Index(At(catalog.sashes, data.currentSash), Sashes);
            var medal = At(catalog.medals, data.currentMedal);
            return new GingerbreadLook(color.r << 16 | color.g << 8 | color.b,
                eye | mouth << 5 | accessory << 10 | hat << 15 | Index(fit, Fits) << 21 | sash << 27 |
                (medal && medal.name == "Medal_Ascendant" ? int.MinValue : 0));
        }

        internal Color32 Ink => new Color32((byte)(ColorRgb >> 16), (byte)(ColorRgb >> 8), (byte)ColorRgb, 255);

        private string Part(string[] options, int index) => options[index < options.Length ? index : 0];
        internal string Eye => Part(Eyes, Details & 31);
        internal string Mouth => Part(Mouths, (Details >> 5) & 31);
        internal string Accessory => Part(Accessories, (Details >> 10) & 31);
        internal string Hat => Part(Hats, (Details >> 15) & 63);
        internal string Outfit => Part(Fits, (Details >> 21) & 63);
        internal string Sash => Part(Sashes, (Details >> 27) & 15);
        internal bool Medal => Details < 0;

        internal void Store(ItemInstanceData data)
        {
            data.data[ColorKey] = new IntItemData { Value = ColorRgb };
            data.data[DetailsKey] = new IntItemData { Value = Details };
        }

        internal static bool Read(ItemInstanceData data, out GingerbreadLook look)
        {
            look = Default;
            if (data?.data == null || !data.data.TryGetValue(ColorKey, out var color) || !(color is IntItemData rgb) ||
                !data.data.TryGetValue(DetailsKey, out var bits) || !(bits is IntItemData detail)) return false;
            look = new GingerbreadLook(rgb.Value & 0xffffff, detail.Value);
            return true;
        }

        public bool Equals(GingerbreadLook other) => Details == other.Details && ColorRgb == other.ColorRgb;
        public override bool Equals(object other) => other is GingerbreadLook look && Equals(look);
        public override int GetHashCode() => unchecked(Details * 397 ^ ColorRgb);
    }
}
