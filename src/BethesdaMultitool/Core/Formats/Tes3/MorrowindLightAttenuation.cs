using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>TES3 [LightAttenuation] inputs for an ordinary placed NiPointLight.</summary>
internal sealed record MorrowindLightAttenuation(bool UseConstant, float Constant, bool UseLinear, int LinearMethod,
    float Linear, float LinearRadiusMult, bool UseQuadratic, int QuadraticMethod, float Quadratic,
    float QuadraticRadiusMult, bool OutQuadInLin)
{
    internal static MorrowindLightAttenuation Read(string? iniText)
    {
        var settings = MorrowindWeatherIni.ParseSections(iniText ?? string.Empty)
            .GetValueOrDefault("LightAttenuation") ?? new(StringComparer.OrdinalIgnoreCase);
        int Integer(string key, int missing) => MorrowindWaterIni.ReadProfileInt(settings.GetValueOrDefault(key), missing);
        float Number(string key, float missing) => MorrowindWeatherIni.ReadProfileFloat(settings, key, missing);
        int Method(string key, int missing) => Integer(key, missing) switch { 0 => 0, 1 => 1, 2 => 2, _ => missing };
        float Multiplier(string key)
        {
            var value = Number(key, 1f);
            return value == 0f ? 1f : value;
        }

        var constant = Integer("UseConstant", 0) != 0;
        var linear = Integer("UseLinear", 0) != 0;
        var quadratic = Integer("UseQuadratic", 1) != 0;
        return new MorrowindLightAttenuation(constant, Number("ConstantValue", 0f), linear, Method("LinearMethod", 1),
            Number("LinearValue", 3f), Multiplier("LinearRadiusMult"), quadratic || (!constant && !linear),
            Method("QuadraticMethod", 2), Number("QuadraticValue", 16f), Multiplier("QuadraticRadiusMult"),
            Integer("OutQuadInLin", 0) != 0);
    }

    internal Vector4 Coefficients(uint radius)
    {
        // OutQuadInLin can add a missing term based on the world controller's current cell.
        // Expose coefficients independent of that runtime state until its membership is present here.
        if (OutQuadInLin && (!UseLinear || !UseQuadratic)) return default;
        var c = UseConstant ? Constant : 0f;
        var l = UseLinear ? Coefficient(Linear, LinearMethod, radius * LinearRadiusMult, radius * LinearRadiusMult) : 0f;
        // 0x4D2B8B uses the unscaled radius for quadratic method 1.
        var q = UseQuadratic ? Coefficient(Quadratic, QuadraticMethod, radius * QuadraticRadiusMult, radius) : 0f;
        return float.IsFinite(c) && float.IsFinite(l) && float.IsFinite(q) && c >= 0f && l >= 0f && q >= 0f &&
               (c > 0f || l > 0f || q > 0f) ? new Vector4(c, l, q, 1f) : default;
    }

    private static float Coefficient(float value, int method, float scaledRadius, float linearDivisor)
    {
        if (method == 0) return value;
        if (scaledRadius == 0f) return 0.01f; // 0x4D2AE5 / 0x4D2B76 stores this coefficient directly.
        return method == 1 ? value / linearDivisor : value / (scaledRadius * scaledRadius);
    }
}
