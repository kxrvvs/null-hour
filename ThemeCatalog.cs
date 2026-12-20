using System;

namespace NullHour {
    public sealed class ThemeDefinition {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public readonly string[] Colors;

        public ThemeDefinition(string id, string name, params string[] colors) {
            Id = id; Name = name; Colors = colors;
        }
    }

    public static class ThemeCatalog {
        public const string DefaultId = "phosphor-green";
        // The order matches the resource names used by the desktop interface.
        public static readonly string[] ResourceKeys = {
            "Green", "Muted", "Outline", "Line", "Selection", "HoverBackground",
            "Highlight", "Title", "Arrow", "Glitch", "GlowColor", "Progress"
        };
        public static readonly ThemeDefinition[] All = {
            new ThemeDefinition(DefaultId, "Phosphor Green",
                "#9BFFAF", "#678771", "#294332", "#355640", "#356744", "#122016",
                "#BEFFCB", "#8DEFA3", "#78A986", "#3FFF89", "#59FF8D", "#65AE7A"),
            new ThemeDefinition("neon-red", "Neon Red",
                "#FF3B30", "#A65A55", "#502622", "#6A2F29", "#7A342C", "#240D0A",
                "#FF7865", "#FF4638", "#B86458", "#FF2418", "#FF3024", "#DA493C"),
            new ThemeDefinition("electric-blue", "Electric Blue",
                "#68B5FF", "#567A99", "#233C52", "#304F69", "#315D83", "#101B26",
                "#A0D4FF", "#76C0FF", "#648AAA", "#368FFF", "#429FFF", "#509BDF"),
            new ThemeDefinition("solar-yellow", "Solar Yellow",
                "#FFE35F", "#9B8746", "#4E4220", "#5E5127", "#6D5E26", "#211C0C",
                "#FFF09A", "#F2D455", "#A18D49", "#FFD93D", "#FFD84D", "#C3A746"),
            // Keep the original identifier so saved selections stay on this palette.
            new ThemeDefinition("neon-pink", "Neon Purple",
                "#D47AF0", "#896397", "#44294E", "#553461", "#653D74", "#201125",
                "#E5AAF8", "#C97BE5", "#956BA6", "#C550EF", "#CC63F0", "#A868C3"),
            new ThemeDefinition("pink", "Neon Pink",
                "#FF7EAE", "#A3677E", "#512B3B", "#663549", "#7D425A", "#25121B",
                "#FFAACA", "#F782B2", "#B7738F", "#FF4D94", "#FF60A0", "#DA6B94"),
            new ThemeDefinition("plasma-orange", "Plasma Orange",
                "#FF9A42", "#9D7050", "#503322", "#62412C", "#754B2F", "#26180E",
                "#FFC28A", "#F59A52", "#AA7954", "#FF7E24", "#FF8A32", "#D77C39"),
            new ThemeDefinition("white", "White",
                "#FFFFFF", "#8A8A8A", "#383838", "#505050", "#5C5C5C", "#171717",
                "#FFFFFF", "#E8E8E8", "#9A9A9A", "#FFFFFF", "#EAEAEA", "#AAAAAA")
        };

        public static ThemeDefinition Find(string id) {
            foreach (var theme in All) if (string.Equals(theme.Id, id, StringComparison.Ordinal)) return theme;
            return All[0];
        }
    }
}
