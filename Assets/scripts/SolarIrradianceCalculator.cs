using System;
using UnityEngine;

[Serializable]
public struct SolarPanelPreset
{
    public string brandAndModel;
    [Range(0.05f, 0.45f)] public float efficiency;
    public string notes;

    public SolarPanelPreset(string brandAndModel, float efficiency, string notes)
    {
        this.brandAndModel = brandAndModel;
        this.efficiency = efficiency;
        this.notes = notes;
    }
}

public struct SolarSimulationInputs
{
    public float latitude;
    public float longitude;
    public int dayOfYear;
    public float hourOfDay;
    public float roofTilt;
    public float roofAzimuth;
    public float oppositeRoofTilt;
    public float roofAreaSquareMeters;
    public float panelEfficiency;
    public float performanceRatio;
    public float groundAlbedo;
    public float atmosphericTransmittance;
}

public struct SolarEvaluationResult
{
    public float sunAltitudeDeg;
    public float sunAzimuthDeg;
    public Vector3 sunDirection;

    public float angleOfIncidenceDeg;
    public float extraterrestrialIrradianceWm2;
    public float horizontalIrradianceWm2;
    public float roofIrradianceWm2;
    public float estimatedPowerWatts;
    public float estimatedPowerKilowatts;

    public float oppositeAzimuthDeg;
    public float oppositeAngleOfIncidenceDeg;
    public float oppositeIrradianceWm2;
    public float oppositePowerWatts;
    public float oppositePowerKilowatts;
}

public static class SolarIrradianceCalculator
{
    private const double SolarConstantWm2 = 1367.0;

    public static SolarEvaluationResult Evaluate(SolarSimulationInputs inputs)
    {
        return EvaluateAtHour(inputs, inputs.hourOfDay);
    }

    public static SolarEvaluationResult EvaluateAtHour(SolarSimulationInputs inputs, float evalHour)
    {
        SolarEvaluationResult result = default;

        double dayAngleRad = (2.0 * Math.PI / 365.25) * (inputs.dayOfYear - 1 + evalHour / 24.0);

        double distanceCorrection = 1.000110
            + 0.034221 * Math.Cos(dayAngleRad)
            + 0.001280 * Math.Sin(dayAngleRad)
            + 0.000719 * Math.Cos(2.0 * dayAngleRad)
            + 0.000077 * Math.Sin(2.0 * dayAngleRad);

        double solarConstantCorrected = SolarConstantWm2 * distanceCorrection;

        float time = Mathf.Deg2Rad * (360f / 365.25f) * (90f - inputs.dayOfYear + evalHour / 24f);

        float declination = 0.396372f
            - 22.91327f * Mathf.Sin(time)
            + 4.02543f * Mathf.Sin(time)
            - 0.387205f * Mathf.Cos(2f * time)
            + 0.051967f * Mathf.Sin(2f * time)
            - 0.154527f * Mathf.Cos(3f * time)
            + 0.084798f * Mathf.Sin(3f * time);

        float timeCorrection = 0.004297f
            + 0.107029f * Mathf.Cos(time)
            - 1.837877f * Mathf.Sin(time)
            - 0.837378f * Mathf.Cos(2f * time)
            - 2.340475f * Mathf.Sin(2f * time);

        float solarHourAngle = (evalHour - 12f) * 15f + inputs.longitude + timeCorrection;
        if (solarHourAngle > 180f) solarHourAngle -= 360f;
        if (solarHourAngle < -180f) solarHourAngle += 360f;

        float latRad = Mathf.Deg2Rad * inputs.latitude;
        float decRad = Mathf.Deg2Rad * declination;
        float shaRad = Mathf.Deg2Rad * solarHourAngle;

        float cosZenith = Mathf.Sin(latRad) * Mathf.Sin(decRad) +
                          Mathf.Cos(latRad) * Mathf.Cos(decRad) * Mathf.Cos(shaRad);
        cosZenith = Mathf.Clamp(cosZenith, -1f, 1f);

        float zenithRad = Mathf.Acos(cosZenith);
        float zenithDeg = Mathf.Rad2Deg * zenithRad;
        result.sunAltitudeDeg = 90f - zenithDeg;

        float sinZenith = Mathf.Sin(zenithRad);
        float cosAzimuth = sinZenith > 0.0001f
            ? (Mathf.Sin(decRad) - Mathf.Sin(latRad) * cosZenith) / (Mathf.Cos(latRad) * sinZenith)
            : 0f;
        cosAzimuth = Mathf.Clamp(cosAzimuth, -1f, 1f);

        result.sunAzimuthDeg = Mathf.Rad2Deg * Mathf.Acos(cosAzimuth);
        if (solarHourAngle > 0f)
        {
            result.sunAzimuthDeg = 360f - result.sunAzimuthDeg;
        }

        float altRad = Mathf.Deg2Rad * result.sunAltitudeDeg;
        float sunAzRad = Mathf.Deg2Rad * result.sunAzimuthDeg;
        Vector3 sunDir = new Vector3(
            Mathf.Cos(altRad) * Mathf.Sin(sunAzRad),
            Mathf.Sin(altRad),
            Mathf.Cos(altRad) * Mathf.Cos(sunAzRad)
        ).normalized;
        result.sunDirection = sunDir;

        float tiltRad = Mathf.Deg2Rad * inputs.roofTilt;
        float roofAzRad = Mathf.Deg2Rad * inputs.roofAzimuth;
        Vector3 roofNormal = new Vector3(
            Mathf.Sin(tiltRad) * Mathf.Sin(roofAzRad),
            Mathf.Cos(tiltRad),
            Mathf.Sin(tiltRad) * Mathf.Cos(roofAzRad)
        ).normalized;

        result.oppositeAzimuthDeg = (inputs.roofAzimuth + 180f) % 360f;
        float oppTiltRad = Mathf.Deg2Rad * inputs.oppositeRoofTilt;
        float oppAzRad = Mathf.Deg2Rad * result.oppositeAzimuthDeg;
        Vector3 oppositeNormal = new Vector3(
            Mathf.Sin(oppTiltRad) * Mathf.Sin(oppAzRad),
            Mathf.Cos(oppTiltRad),
            Mathf.Sin(oppTiltRad) * Mathf.Cos(oppAzRad)
        ).normalized;

        float dotSunRoof = Vector3.Dot(sunDir, roofNormal);
        result.angleOfIncidenceDeg = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp01(dotSunRoof));

        float dotSunOpposite = Vector3.Dot(sunDir, oppositeNormal);
        result.oppositeAngleOfIncidenceDeg = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp01(dotSunOpposite));

        double diffuseViewFactorPrimary = (1.0 + Math.Cos(tiltRad)) * 0.5;
        double groundViewFactorPrimary = (1.0 - Math.Cos(tiltRad)) * 0.5;

        double diffuseViewFactorOpposite = (1.0 + Math.Cos(oppTiltRad)) * 0.5;
        double groundViewFactorOpposite = (1.0 - Math.Cos(oppTiltRad)) * 0.5;

        if (result.sunAltitudeDeg <= 0f)
        {
            result.extraterrestrialIrradianceWm2 = 0f;
            result.horizontalIrradianceWm2 = 0f;
            result.roofIrradianceWm2 = 0f;
            result.oppositeIrradianceWm2 = 0f;
        }
        else
        {
            double gExtHorizontal = solarConstantCorrected * Math.Max(0.0, Math.Cos(zenithRad));
            result.extraterrestrialIrradianceWm2 = (float)gExtHorizontal;

            double airMass = 1.0 / (Math.Cos(zenithRad) + 0.50572 * Math.Pow(96.07995 - zenithDeg, -1.6364));
            airMass = Math.Max(1.0, Math.Min(airMass, 40.0));

            double tau = Math.Clamp(inputs.atmosphericTransmittance, 0.1f, 0.95f);
            double directNormalIrradiance = solarConstantCorrected * Math.Pow(tau, airMass);
            double directHorizontal = directNormalIrradiance * Math.Cos(zenithRad);

            double diffuseHorizontal = (0.271 - 0.294 * tau) * gExtHorizontal;
            diffuseHorizontal = Math.Max(0.0, diffuseHorizontal);

            double globalHorizontal = directHorizontal + diffuseHorizontal;
            result.horizontalIrradianceWm2 = (float)globalHorizontal;

            double cosIncidencePrimary = Math.Max(0.0, dotSunRoof);
            result.roofIrradianceWm2 = (float)(
                directNormalIrradiance * cosIncidencePrimary +
                diffuseHorizontal * diffuseViewFactorPrimary +
                globalHorizontal * inputs.groundAlbedo * groundViewFactorPrimary
            );

            double cosIncidenceOpposite = Math.Max(0.0, dotSunOpposite);
            result.oppositeIrradianceWm2 = (float)(
                directNormalIrradiance * cosIncidenceOpposite +
                diffuseHorizontal * diffuseViewFactorOpposite +
                globalHorizontal * inputs.groundAlbedo * groundViewFactorOpposite
            );
        }

        double systemFactor = inputs.roofAreaSquareMeters * inputs.panelEfficiency * inputs.performanceRatio;
        result.estimatedPowerWatts = (float)(result.roofIrradianceWm2 * systemFactor);
        result.estimatedPowerKilowatts = result.estimatedPowerWatts / 1000f;

        result.oppositePowerWatts = (float)(result.oppositeIrradianceWm2 * systemFactor);
        result.oppositePowerKilowatts = result.oppositePowerWatts / 1000f;

        return result;
    }

    public static float FindSunsetHourAfter(SolarSimulationInputs inputs, float fromHour)
    {
        const float step = 0.25f;
        float clampedStart = Mathf.Clamp(fromHour, 0f, 24f);
        float prevHour = clampedStart;
        float prevAlt = EvaluateAtHour(inputs, prevHour).sunAltitudeDeg;

        bool seenDaylight = prevAlt > 0f;

        for (float h = clampedStart + step; h <= 24f; h += step)
        {
            float alt = EvaluateAtHour(inputs, h).sunAltitudeDeg;

            if (!seenDaylight)
            {
                if (alt > 0f)
                {
                    seenDaylight = true;
                }
            }
            else if (alt <= 0f)
            {
                float frac = prevAlt / Mathf.Max(0.0001f, prevAlt - alt);
                return Mathf.Clamp(prevHour + step * Mathf.Clamp01(frac), clampedStart, 24f);
            }

            prevHour = h;
            prevAlt = alt;
        }

        return seenDaylight ? 24f : (clampedStart < 24f ? 24f : clampedStart);
    }

    public static Vector3 ComputeCenterFromTopRidge(Vector3 ridgePoint, float azimuthDeg, float tiltDeg, float slopeLen)
    {
        float halfLen = slopeLen * 0.5f;
        float azRad = Mathf.Deg2Rad * azimuthDeg;
        float tiltRad = Mathf.Deg2Rad * tiltDeg;

        float horizontalStep = halfLen * Mathf.Cos(tiltRad);
        float verticalStep = -halfLen * Mathf.Sin(tiltRad);

        Vector3 horizDir = new Vector3(Mathf.Sin(azRad), 0f, Mathf.Cos(azRad));
        return ridgePoint + horizDir * horizontalStep + Vector3.up * verticalStep;
    }

    public static string FormatHour(float hour)
    {
        int wholeHours = Mathf.Clamp(Mathf.FloorToInt(hour), 0, 23);
        int minutes = Mathf.Clamp(Mathf.RoundToInt((hour - Mathf.Floor(hour)) * 60f), 0, 59);
        if (minutes == 60)
        {
            wholeHours = (wholeHours + 1) % 24;
            minutes = 0;
        }
        return $"{wholeHours:00}:{minutes:00}";
    }
}