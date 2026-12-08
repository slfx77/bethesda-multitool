using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The Records view's rows for a struct field of a typed weather (WTHR), which the reflection route shows
///     (EsmBrowserTreeBuilder.BuildProperties; no presenter, profile or decoded tree covers WeatherRecord in any game):
///     the time-of-day image-space or volumetric references (a WeatherTimeBands of FormIDs), DATA (WeatherData),
///     Oblivion's HDR (WeatherHdr), Skyrim's glare rows and directional ambient (WeatherColor, a WeatherTimeBands of
///     WeatherAmbientCube). Each becomes an expandable row with one sub-row per stored member and its value, as a
///     decoded record's struct shows (DecodedTreePropertyAdapter); a member the record does not store (a null optional
///     band or byte) has no row, nor has a base band (Sunrise, Day, Sunset, Night) whose FormID is 0, and a reference
///     member links to its record. Before, the route printed the model's
///     own record text (EsmPropertyFormatter.FormatPropertyValue's value.ToString()), in which every absent member is
///     empty: a Fallout 3 weather's "HighNoon = , Midnight = , ..." (Fallout 3 stores the four bands \0IAD..\3IAD
///     only) and "CloudSpeedLower = , ..." (DATA bytes 1 and 2, which Oblivion alone reads). A list item that is a
///     weather color (an item of Colors or Cloud Colors) is a group of lines, one per stored time of day
///     (<see cref="ItemRow" />); a cloud alpha or cloud layer item takes its members as one line
///     (<see cref="ItemText" />). A Colors (NAM0) group is named by its category for the record's game
///     (<see cref="ColorItems" />, WeatherColorCategoryNames; WEATHER-LABELS-1).
///     A member whose value is one stored color (a WeatherColor's band, DATA's lightning color) carries that color's
///     red, green and blue bytes as its <see cref="EsmPropertyEntry.Swatch" />, which the panel draws to the right of
///     the value, as stored: no gamma or color-space step (WEATHER-PRES-1).
///     Directional Ambient's bands are the model's mean of the DALC cube, not stored bytes, and take no swatch.
///     Every color is written "RGB(r,g,b) #RRGGBB" (<see cref="ColorText" />, WEATHER-RGB-1): the red, green and blue
///     the editors take (the weather pages of New Vegas's GECK and of the Skyrim and Fallout 4 Creation Kits have an
///     R, a G and a B number box per color and a Select Color button, no alpha and no hex box) and xEdit shows
///     ("RGB(r, g, b)"), then the same three bytes in hex for a color picker's one # box. The fourth stored byte is
///     not written: xEdit names it Unused, no editor has a box for it, and the installed masters store 0 there in
///     every Oblivion, Fallout 3 and New Vegas color (elsewhere 0xFF in a few Skyrim and Fallout 4 glare rows, 0x7F or
///     0xFF in the ambient cube of Fallout4.esm's IstWeather, 0x000016EC); the model keeps it.
///     A member with a swatch also carries the widest text a color's can be
///     (<see cref="EsmPropertyEntry.WidestValue" />), which the panel measures to hold every swatch of a list at one
///     place (WEATHER-ALIGN-1).
///     Labels are the model's member names, spaced by the caller's label function (the panel's FormatPropertyName),
///     so no text is new; numbers are written in the invariant culture (floats with two decimals, as the panel's
///     other float rows).
/// </summary>
internal static class WeatherStructRows
{
    private const string MemberSeparator = "; ";

    // Sunrise, Day, Sunset, Night: the bands every WeatherTimeBands holds; the optional bands follow them.
    private const int BaseBandCount = 4;

    // A color's text: its decimal channels, then its hex after HexPrefix ("RGB(157,172,164) #9DACA4").
    private const string HexPrefix = " #";

    // The hex digit with the widest advance in the panel's faces: D, 1436 font units of 2048, against A's 1321 (the
    // next) and 1104 for every decimal digit but 1, in Segoe UI and in Segoe UI Variable at the Body style's optical
    // size 10.5. D stays the widest up to size 33, past the 23.6 that 225 % text scaling reaches (read from the fonts'
    // hmtx and HVAR tables: WEATHER-RGB-1's hex_digit_advances.py).
    private const char WidestHexDigit = 'D';

    // The text whose width is the widest a color's text can be (WEATHER-ALIGN-1): every decimal channel a byte written
    // in at most three digits, here three and none of them 1 (in the panel's faces every digit but 1 has one advance
    // and 1 a narrower one: Segoe UI Variable, WEATHER-ALIGN-1's PACKAGE.md; in Segoe UI all ten share one), and every
    // hex digit the widest one. It is no color's text: 255 in hex is FF, narrower than DD.
    private static readonly string WidestColorText =
        DecimalText(byte.MaxValue, byte.MaxValue, byte.MaxValue) + HexPrefix + new string(WidestHexDigit, 6);

    /// <summary>
    ///     The expandable row of a weather struct field: <paramref name="displayName" />, a sub-row per stored member.
    ///     Null when <paramref name="value" /> is no weather struct (the caller's other rules then apply).
    /// </summary>
    internal static EsmPropertyEntry? Row(string displayName, string? category, object? value,
        Func<string, string> label, FormIdResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(label);
        var members = Members(value, label, resolver);
        if (members is null)
        {
            return null;
        }

        // Directional Ambient (WeatherRecord.DirectionalAmbient) is the model's per-band MEAN of the DALC cube, a
        // compatibility projection, not stored bytes: its rows keep their text and take no swatch. The panel names a
        // field with the same label function it passes here (EsmBrowserTreeBuilder: FormatPropertyName(prop.Name)).
        if (string.Equals(displayName, label(nameof(WeatherRecord.DirectionalAmbient)), StringComparison.Ordinal))
        {
            members =
            [
                .. members.Select(member => new EsmPropertyEntry(member)
                {
                    Swatch = null,
                    WidestValue = null
                })
            ];
        }

        return new EsmPropertyEntry
        {
            Name = displayName,
            Value = "",
            Category = category,
            IsExpandable = true,
            SubItems = members
        };
    }

    /// <summary>
    ///     A list item's text when it is a weather struct (an item of Colors, Cloud Colors, Cloud Layers or Cloud Layer
    ///     Alphas): its stored members as "Label: value", joined by "; ". Null for any other item.
    /// </summary>
    internal static string? ItemText(object? item, Func<string, string> label, FormIdResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(label);
        var members = Members(item, label, resolver);
        return members is null ? null : Line(members);
    }

    /// <summary>
    ///     A list item's entry when it is a weather struct. A weather color (an item of Colors or Cloud Colors) is a
    ///     line group (<see cref="EsmPropertyEntry.IsLineGroup" />): one line per stored time of day, its band's label
    ///     and color text with the band's swatch, where the item was one "; "-joined line. A cloud layer or cloud alpha
    ///     keeps its one line (<see cref="ItemText" />). Null for any other item.
    /// </summary>
    internal static EsmPropertyEntry? ItemRow(object? item, Func<string, string> label, FormIdResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (item is WeatherColor color)
        {
            return ColorGroup(color, "", label, resolver);
        }

        return ItemText(item, label, resolver) is { } text ? new EsmPropertyEntry { Name = "", Value = text } : null;
    }

    /// <summary>
    ///     The items of a weather's Colors (NAM0), in stored order: each category the line group of
    ///     <see cref="ItemRow" />, named by its position for <paramref name="game" /> (WeatherColorCategoryNames: "Sky-Upper",
    ///     "Fog", ...), which the panel draws as the group's heading line (WEATHER-LABELS-1). A position the game's table
    ///     does not name, and every position of a game with no table, keeps the empty name: the group is unnamed, as
    ///     <see cref="ItemRow" /> gives it. Cloud Colors (PNAM) are indexed by cloud layer, not by category, and do not
    ///     come here.
    /// </summary>
    internal static List<EsmPropertyEntry> ColorItems(IReadOnlyList<WeatherColor> colors, BethesdaGame game,
        Func<string, string> label, FormIdResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentNullException.ThrowIfNull(label);
        var items = new List<EsmPropertyEntry>(colors.Count);
        for (var index = 0; index < colors.Count; index++)
        {
            items.Add(ColorGroup(colors[index], WeatherColorCategoryNames.Name(game, index) ?? "", label, resolver));
        }

        return items;
    }

    // A weather color as a line group: a line per stored time of day with its swatch, under its name ("" for none).
    private static EsmPropertyEntry ColorGroup(WeatherColor color, string name, Func<string, string> label,
        FormIdResolver? resolver)
    {
        return new EsmPropertyEntry
        {
            Name = name,
            Value = "",
            IsLineGroup = true,
            SubItems = Members(color.Bands, label, resolver)
        };
    }

    private static List<EsmPropertyEntry>? Members(object? value, Func<string, string> label,
        FormIdResolver? resolver)
    {
        return value switch
        {
            WeatherTimeBands<uint> references => References(references, label, resolver),
            WeatherTimeBands<WeatherRgba> colors => Bands(colors, label, ColorMember),
            WeatherTimeBands<float> alphas =>
                Bands(alphas, label, (name, opacity) => Member(name, Number(opacity))),
            WeatherTimeBands<WeatherAmbientCube> cubes =>
                Bands(cubes, label, (name, ambient) => Member(name, Cube(ambient, label))),
            WeatherColor color => Members(color.Bands, label, resolver),
            WeatherCloudAlpha alpha => Members(alpha.Bands, label, resolver),
            WeatherData data => Data(data, label),
            WeatherHdr hdr => Hdr(hdr, label),
            WeatherCloudLayer layer => CloudLayer(layer, label, resolver),
            _ => null
        };
    }

    // The four base bands always; the optional bands (New Vegas High Noon and Midnight, the Creation transition
    // bands) only when the record stores them, in the model's authored order.
    private static List<EsmPropertyEntry> Bands<T>(WeatherTimeBands<T> bands, Func<string, string> label,
        Func<string, T, EsmPropertyEntry> member) where T : struct
    {
        var rows = new List<EsmPropertyEntry>
        {
            member(label(nameof(bands.Sunrise)), bands.Sunrise),
            member(label(nameof(bands.Day)), bands.Day),
            member(label(nameof(bands.Sunset)), bands.Sunset),
            member(label(nameof(bands.Night)), bands.Night)
        };
        AddStored(rows, label(nameof(bands.HighNoon)), bands.HighNoon, member);
        AddStored(rows, label(nameof(bands.Midnight)), bands.Midnight, member);
        AddStored(rows, label(nameof(bands.EarlySunrise)), bands.EarlySunrise, member);
        AddStored(rows, label(nameof(bands.LateSunrise)), bands.LateSunrise, member);
        AddStored(rows, label(nameof(bands.EarlySunset)), bands.EarlySunset, member);
        AddStored(rows, label(nameof(bands.LateSunset)), bands.LateSunset, member);
        return rows;
    }

    // A base band whose FormID is 0 has no row: the Fallout 3 and New Vegas reader fills a base band the record does
    // not store with 0 (MiscEnvironmentHandler's GetValueOrDefault for \0IAD..\3IAD; UrbanOvercast01Intro01 stores
    // \1IAD alone), so a zero there cannot be told from an absent band. An optional band keeps an authored zero, which
    // the reader preserves (null when absent).
    private static List<EsmPropertyEntry> References(WeatherTimeBands<uint> bands, Func<string, string> label,
        FormIdResolver? resolver)
    {
        var rows = Bands(bands, label, (name, formId) => Reference(name, formId, resolver));
        return [.. rows.Where((row, index) => index >= BaseBandCount || row.LinkedFormId is not null)];
    }

    private static void AddStored<T>(List<EsmPropertyEntry> rows, string name, T? value,
        Func<string, T, EsmPropertyEntry> member) where T : struct
    {
        if (value is { } stored)
        {
            rows.Add(member(name, stored));
        }
    }

    // DATA in stored order. Cloud Speed Lower and Upper are Oblivion's bytes 1 and 2 (null in every later game, where
    // the bytes are unused); the wind tail is Fallout 4's bytes 17 to 19. DATA stores the lightning color as three
    // bytes (the model's alpha is the reader's constant 255), written as every other color is.
    private static List<EsmPropertyEntry> Data(WeatherData data, Func<string, string> label)
    {
        var rows = new List<EsmPropertyEntry> { ByteMember(label(nameof(data.WindSpeed)), data.WindSpeed) };
        AddStored(rows, label(nameof(data.CloudSpeedLower)), data.CloudSpeedLower, ByteMember);
        AddStored(rows, label(nameof(data.CloudSpeedUpper)), data.CloudSpeedUpper, ByteMember);
        rows.Add(ByteMember(label(nameof(data.TransDelta)), data.TransDelta));
        rows.Add(ByteMember(label(nameof(data.SunGlare)), data.SunGlare));
        rows.Add(ByteMember(label(nameof(data.SunDamage)), data.SunDamage));
        rows.Add(ByteMember(label(nameof(data.PrecipitationBeginFadeIn)), data.PrecipitationBeginFadeIn));
        rows.Add(ByteMember(label(nameof(data.PrecipitationEndFadeOut)), data.PrecipitationEndFadeOut));
        rows.Add(ByteMember(label(nameof(data.ThunderLightningBeginFadeIn)), data.ThunderLightningBeginFadeIn));
        rows.Add(ByteMember(label(nameof(data.ThunderLightningEndFadeOut)), data.ThunderLightningEndFadeOut));
        rows.Add(ByteMember(label(nameof(data.ThunderLightningFrequency)), data.ThunderLightningFrequency));
        rows.Add(ByteMember(label(nameof(data.Flags)), data.Flags));
        rows.Add(ColorMember(label(nameof(data.LightningColor)), data.LightningColor));
        AddStored(rows, label(nameof(data.WindDirection)), data.WindDirection, ByteMember);
        AddStored(rows, label(nameof(data.WindDirectionRange)), data.WindDirectionRange, ByteMember);
        AddStored(rows, label(nameof(data.WindTurbulence)), data.WindTurbulence, ByteMember);
        return rows;
    }

    // Oblivion's HNAM: fourteen floats in stored order.
    private static List<EsmPropertyEntry> Hdr(WeatherHdr hdr, Func<string, string> label)
    {
        return
        [
            Member(label(nameof(hdr.EyeAdaptSpeed)), Number(hdr.EyeAdaptSpeed)),
            Member(label(nameof(hdr.BlurRadius)), Number(hdr.BlurRadius)),
            Member(label(nameof(hdr.BlurPasses)), Number(hdr.BlurPasses)),
            Member(label(nameof(hdr.EmissiveMult)), Number(hdr.EmissiveMult)),
            Member(label(nameof(hdr.TargetLum)), Number(hdr.TargetLum)),
            Member(label(nameof(hdr.UpperLumClamp)), Number(hdr.UpperLumClamp)),
            Member(label(nameof(hdr.BrightScale)), Number(hdr.BrightScale)),
            Member(label(nameof(hdr.BrightClamp)), Number(hdr.BrightClamp)),
            Member(label(nameof(hdr.LumRampNoTex)), Number(hdr.LumRampNoTex)),
            Member(label(nameof(hdr.LumRampMin)), Number(hdr.LumRampMin)),
            Member(label(nameof(hdr.LumRampMax)), Number(hdr.LumRampMax)),
            Member(label(nameof(hdr.SunlightDimmer)), Number(hdr.SunlightDimmer)),
            Member(label(nameof(hdr.GrassDimmer)), Number(hdr.GrassDimmer)),
            Member(label(nameof(hdr.TreeDimmer)), Number(hdr.TreeDimmer))
        ];
    }

    // One cloud slot: its index, texture and speeds, then its color and opacity bands in brackets.
    private static List<EsmPropertyEntry> CloudLayer(WeatherCloudLayer layer, Func<string, string> label,
        FormIdResolver? resolver)
    {
        var rows = new List<EsmPropertyEntry>
        {
            Member(label(nameof(layer.SourceIndex)), layer.SourceIndex.ToString(CultureInfo.InvariantCulture))
        };
        if (!string.IsNullOrEmpty(layer.Texture))
        {
            rows.Add(Member(label(nameof(layer.Texture)), layer.Texture));
        }

        rows.Add(Member(label(nameof(layer.SpeedU)), Number(layer.SpeedU)));
        rows.Add(Member(label(nameof(layer.SpeedV)), Number(layer.SpeedV)));
        if (Members(layer.Color, label, resolver) is { } color)
        {
            rows.Add(Member(label(nameof(layer.Color)), "[" + Line(color) + "]"));
        }

        if (Members(layer.Opacity, label, resolver) is { } opacity)
        {
            rows.Add(Member(label(nameof(layer.Opacity)), "[" + Line(opacity) + "]"));
        }

        return rows;
    }

    // A reference member links to its record and shows its name beside the FormID; an authored zero is shown, unlinked.
    private static EsmPropertyEntry Reference(string name, uint formId, FormIdResolver? resolver)
    {
        var hex = string.Create(CultureInfo.InvariantCulture, $"0x{formId:X8}");
        if (formId == 0)
        {
            return Member(name, hex);
        }

        var target = resolver?.GetBestName(formId);
        return new EsmPropertyEntry
        {
            Name = name,
            Value = string.IsNullOrEmpty(target) ? hex : target + " (" + hex + ")",
            LinkedFormId = formId
        };
    }

    private static string Cube(WeatherAmbientCube cube, Func<string, string> label)
    {
        var members = new List<EsmPropertyEntry>
        {
            Member(label(nameof(cube.PositiveX)), ColorText(cube.PositiveX)),
            Member(label(nameof(cube.NegativeX)), ColorText(cube.NegativeX)),
            Member(label(nameof(cube.PositiveY)), ColorText(cube.PositiveY)),
            Member(label(nameof(cube.NegativeY)), ColorText(cube.NegativeY)),
            Member(label(nameof(cube.PositiveZ)), ColorText(cube.PositiveZ)),
            Member(label(nameof(cube.NegativeZ)), ColorText(cube.NegativeZ))
        };
        if (cube.Specular is { } specular)
        {
            members.Add(Member(label(nameof(cube.Specular)), ColorText(specular)));
        }

        if (cube.FresnelPower is { } fresnel)
        {
            members.Add(Member(label(nameof(cube.FresnelPower)), Number(fresnel)));
        }

        return Line(members);
    }

    // A member that is one stored color: its text and the swatch of its stored red, green and blue bytes. The cube's
    // directions and a cloud layer's bracketed bands stay text: several colors share one line there.
    private static EsmPropertyEntry ColorMember(string name, WeatherRgba color)
    {
        return new EsmPropertyEntry
        {
            Name = name,
            Value = ColorText(color),
            Swatch = new RgbSwatch(color.R, color.G, color.B),
            WidestValue = WidestColorText
        };
    }

    /// <summary>
    ///     A color's text, "RGB(157,172,164) #9DACA4" (WEATHER-RGB-1): its red, green and blue in decimal, the three
    ///     numbers the GECK's and the Creation Kits' R, G and B boxes take and xEdit's notation (CSS reads it too),
    ///     then the same bytes as six uppercase hex digits, what a color picker's # box and CSS take. The fourth byte
    ///     is left out: no editor has a box for it, xEdit names it Unused, and as an alpha 0 would read as fully
    ///     transparent in CSS. Replaces "RGBA(r,g,b,a)", the notation the owner asked for on card
    ///     look-nv-weather-alignment-20261125.
    /// </summary>
    internal static string ColorText(WeatherRgba color)
    {
        return DecimalText(color.R, color.G, color.B) + HexPrefix +
               string.Create(CultureInfo.InvariantCulture, $"{color.R:X2}{color.G:X2}{color.B:X2}");
    }

    private static string DecimalText(byte red, byte green, byte blue)
    {
        return string.Create(CultureInfo.InvariantCulture, $"RGB({red},{green},{blue})");
    }

    private static string Line(List<EsmPropertyEntry> members)
    {
        return string.Join(MemberSeparator, members.Select(member => member.Name + ": " + member.Value));
    }

    private static string Number(float value)
    {
        return value.ToString("F2", CultureInfo.InvariantCulture);
    }

    private static EsmPropertyEntry ByteMember(string name, byte value)
    {
        return Member(name, value.ToString(CultureInfo.InvariantCulture));
    }

    private static EsmPropertyEntry Member(string name, string value)
    {
        return new EsmPropertyEntry { Name = name, Value = value };
    }
}
