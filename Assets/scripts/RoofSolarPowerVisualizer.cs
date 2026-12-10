using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class RoofSolarPowerVisualizer : MonoBehaviour
{
    [Header("Location & Time")]
    [Range(-90f, 90f)]
    public float latitude = 69.6546f;

    [Range(-180f, 180f)]
    public float longitude = 18.9637f;

    [Range(1, 365)]
    public int dayOfYear = 180;

    [Range(0f, 24f)]
    public float hourOfDay = 14.0f;

    [Header("Primary Roof Facing & Tilt")]
    [Tooltip("0 = flat roof, 90 = vertical wall")]
    [Range(0f, 90f)]
    public float roofTilt = 25.0f;

    [Tooltip("Facing direction / azimuth clockwise from North (0=N, 90=E, 180=S, 270=W)")]
    [Range(0f, 360f)]
    public float roofAzimuth = 180.0f;

    [Header("Opposite Roof Tilt (Azimuth Always +180°)")]
    [Tooltip("Independent tilt angle for the opposite side (0 = flat roof, 90 = vertical wall)")]
    [Range(0f, 90f)]
    public float oppositeRoofTilt = 25.0f;

    [Header("Ridge / Gable Seam Alignment")]
    [Tooltip("Join both roof slabs at a shared top ridge instead of intersecting at their centers")]
    public bool joinAtTopRidge = true;

    [Tooltip("Slope length along each roof's local Z axis (used to place the top edge on the ridge)")]
    [Min(0.1f)]
    public float roofSlopeLength = 4.0f;

    [Tooltip("World Y height of the shared roof ridge")]
    public float ridgeHeight = 2.0f;

    [Tooltip("Flip pitch sign on opposite roof if its mesh local Z points the opposite way")]
    public bool flipOppositeTilt = false;

    [Header("Top 5 Solar Panels in Nigeria")]
    [Tooltip("0 = Jinko Tiger Neo, 1 = LONGi Hi-MO 6, 2 = JA Solar DeepBlue 3.0, 3 = Canadian Solar HiKu6, 4 = Trina Vertex S")]
    [Range(0, 4)]
    public int selectedPanelIndex = 0;

    public SolarPanelPreset[] nigerianTopPanels = new SolarPanelPreset[]
    {
        new SolarPanelPreset("1. Jinko Tiger Neo (N-Type)", 0.223f, "22.3% | Low-light & heat"),
        new SolarPanelPreset("2. LONGi Hi-MO 6", 0.225f, "22.5% | Max efficiency"),
        new SolarPanelPreset("3. JA Solar DeepBlue 3.0", 0.218f, "21.8% | Best value"),
        new SolarPanelPreset("4. Canadian Solar HiKu6", 0.213f, "21.3% | Heavy durability"),
        new SolarPanelPreset("5. Trina Solar Vertex S", 0.211f, "21.1% | Hot climate")
    };

    [Header("Solar PV & Site Parameters")]
    [Tooltip("Usable solar area in m² per roof side for power math only (does NOT change 3D roof visual size)")]
    [Min(0.1f)]
    public float roofAreaSquareMeters = 24.0f;

    [Range(0.05f, 0.45f)]
    public float panelEfficiency = 0.223f;

    [Range(0.3f, 1.0f)]
    public float performanceRatio = 0.80f;

    [Range(0.0f, 0.9f)]
    public float groundAlbedo = 0.20f;

    [Range(0.3f, 0.95f)]
    public float atmosphericTransmittance = 0.75f;

    [Header("Scene Objects & Smooth Turning")]
    public Transform roofTarget;
    public Transform oppositeRoofTarget;
    public Light sunLight;

    [Range(0.5f, 25f)]
    public float turnSpeed = 6f;

    public bool alignToSunIncidence = false;
    public bool disableSunBelowHorizon = true;
    public bool autoFrameWithCamera = false;
    public bool logChangesToConsole = false;

    [Header("Optional Manual UI Overrides")]
    public bool buildRuntimeUI = true;
    public Text readoutText;
    public InputField roofAreaInputField;

    [Header("Live Calculated Outputs - Primary Side (Read-Only)")]
    [SerializeField] private float sunAltitudeDeg;
    [SerializeField] private float sunAzimuthDeg;
    [SerializeField] private float angleOfIncidenceDeg;
    [SerializeField] private float extraterrestrialIrradianceWm2;
    [SerializeField] private float horizontalIrradianceWm2;
    [SerializeField] private float roofIrradianceWm2;
    [SerializeField] private float estimatedPowerWatts;
    [SerializeField] private float estimatedPowerKilowatts;

    [Header("Live Calculated Outputs - Opposite Side (Read-Only)")]
    [SerializeField] private float oppositeAzimuthDeg;
    [SerializeField] private float oppositeAngleOfIncidenceDeg;
    [SerializeField] private float oppositeIrradianceWm2;
    [SerializeField] private float oppositePowerWatts;
    [SerializeField] private float oppositePowerKilowatts;

    private SolarVisualizerUI ui;
    private int lastSelectedPanelIndex = -1;

    private Vector3 targetRoofPosition = Vector3.zero;
    private Vector3 targetOppositeRoofPosition = Vector3.zero;
    private Quaternion targetRoofRotation = Quaternion.identity;
    private Quaternion targetOppositeRoofRotation = Quaternion.identity;
    private Quaternion targetSunRotation = Quaternion.identity;

    private float lastLat, lastLng, lastHour, lastTilt, lastOppTilt, lastAzimuth, lastSlopeLen, lastRidgeY;
    private float lastArea, lastEff, lastPr, lastAlbedo, lastTrans;
    private int lastDay;
    private bool lastAlignMode, lastJoinRidge, lastFlipOppositeTilt;
    private bool hasCachedState;

    private void Awake()
    {
        ResolveReferences();
        ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);

        if (Application.isPlaying && buildRuntimeUI)
        {
            ui = new SolarVisualizerUI(this, readoutText, roofAreaInputField);
            ui.Build();
        }

        RecalculateAll(logResult: false, syncInputField: true);
        SnapSceneTargetsImmediately();
        UpdateSunHorizonState();
    }

    private void Start()
    {
        if (autoFrameWithCamera && roofTarget != null && Camera.main != null)
        {
            Camera.main.transform.position = roofTarget.position + new Vector3(0f, 4.5f, -9.5f);
            Camera.main.transform.LookAt(roofTarget.position);
        }

        ui?.RefreshPowerGraph(BuildInputsSnapshot());
    }

    private void Update()
    {
        ResolveReferences();

        if (selectedPanelIndex != lastSelectedPanelIndex)
        {
            ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);
        }

        if (HasInputsChanged())
        {
            RecalculateAll(logResult: logChangesToConsole, syncInputField: false);
        }

        float step = turnSpeed * Time.deltaTime;

        if (roofTarget != null)
        {
            roofTarget.position = Vector3.Lerp(roofTarget.position, targetRoofPosition, step);
            roofTarget.rotation = Quaternion.Slerp(roofTarget.rotation, targetRoofRotation, step);
        }

        if (oppositeRoofTarget != null)
        {
            oppositeRoofTarget.position = Vector3.Lerp(oppositeRoofTarget.position, targetOppositeRoofPosition, step);
            oppositeRoofTarget.rotation = Quaternion.Slerp(oppositeRoofTarget.rotation, targetOppositeRoofRotation, step);
        }

        if (sunLight != null)
        {
            sunLight.transform.rotation = Quaternion.Slerp(sunLight.transform.rotation, targetSunRotation, step);
            UpdateSunHorizonState();
        }
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            ResolveReferences();
            if (selectedPanelIndex != lastSelectedPanelIndex)
            {
                ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);
            }
            RecalculateAll(logResult: false, syncInputField: true);

            if (!Application.isPlaying)
            {
                SnapSceneTargetsImmediately();
                UpdateSunHorizonState();
            }
        };
#endif
    }

    public void SelectPanelPreset(int index)
    {
        ApplySelectedPanelPreset(index, recalculate: true);
    }

    public SolarSimulationInputs BuildInputsSnapshot()
    {
        return new SolarSimulationInputs
        {
            latitude = latitude,
            longitude = longitude,
            dayOfYear = dayOfYear,
            hourOfDay = hourOfDay,
            roofTilt = roofTilt,
            roofAzimuth = roofAzimuth,
            oppositeRoofTilt = oppositeRoofTilt,
            roofAreaSquareMeters = roofAreaSquareMeters,
            panelEfficiency = panelEfficiency,
            performanceRatio = performanceRatio,
            groundAlbedo = groundAlbedo,
            atmosphericTransmittance = atmosphericTransmittance
        };
    }

    [ContextMenu("Recalculate & Log Now")]
    public void ForceRecalculateNow()
    {
        ResolveReferences();
        RecalculateAll(logResult: true, syncInputField: true);
        SnapSceneTargetsImmediately();
        UpdateSunHorizonState();
    }

    public void RecalculateAll(bool logResult = false, bool syncInputField = true)
    {
        SolarSimulationInputs inputs = BuildInputsSnapshot();
        SolarEvaluationResult result = SolarIrradianceCalculator.Evaluate(inputs);

        ApplyCalculatedOutputs(result);
        UpdateTargetTransforms(result);
        CacheInputs();

        ui?.Refresh(inputs, result, syncInputField);

        if (logResult)
        {
            Debug.Log(
                $"<b>--- Solar Irradiance & Roof Power ---</b>\n" +
                $"Panel: {nigerianTopPanels[selectedPanelIndex].brandAndModel} ({panelEfficiency * 100f:F1}%)\n" +
                $"Primary (Az {roofAzimuth:F0}°, Tilt {roofTilt:F1}°): {roofIrradianceWm2:F1} W/m² | {estimatedPowerWatts:F0} W ({estimatedPowerKilowatts:F2} kW)\n" +
                $"Opposite (Az {oppositeAzimuthDeg:F0}°, Tilt {oppositeRoofTilt:F1}°): {oppositeIrradianceWm2:F1} W/m² | {oppositePowerWatts:F0} W ({oppositePowerKilowatts:F2} kW)"
            );
        }
    }

    private void ApplySelectedPanelPreset(int index, bool recalculate)
    {
        if (nigerianTopPanels == null || nigerianTopPanels.Length == 0) return;

        selectedPanelIndex = Mathf.Clamp(index, 0, nigerianTopPanels.Length - 1);
        lastSelectedPanelIndex = selectedPanelIndex;
        panelEfficiency = nigerianTopPanels[selectedPanelIndex].efficiency;
        ui?.UpdatePanelHighlight(selectedPanelIndex);

        if (recalculate)
        {
            RecalculateAll(logResult: logChangesToConsole, syncInputField: false);
        }
    }

    private void ApplyCalculatedOutputs(SolarEvaluationResult result)
    {
        sunAltitudeDeg = result.sunAltitudeDeg;
        sunAzimuthDeg = result.sunAzimuthDeg;
        angleOfIncidenceDeg = result.angleOfIncidenceDeg;
        extraterrestrialIrradianceWm2 = result.extraterrestrialIrradianceWm2;
        horizontalIrradianceWm2 = result.horizontalIrradianceWm2;
        roofIrradianceWm2 = result.roofIrradianceWm2;
        estimatedPowerWatts = result.estimatedPowerWatts;
        estimatedPowerKilowatts = result.estimatedPowerKilowatts;

        oppositeAzimuthDeg = result.oppositeAzimuthDeg;
        oppositeAngleOfIncidenceDeg = result.oppositeAngleOfIncidenceDeg;
        oppositeIrradianceWm2 = result.oppositeIrradianceWm2;
        oppositePowerWatts = result.oppositePowerWatts;
        oppositePowerKilowatts = result.oppositePowerKilowatts;
    }

    private void UpdateTargetTransforms(SolarEvaluationResult result)
    {
        float oppTiltSigned = flipOppositeTilt ? -oppositeRoofTilt : oppositeRoofTilt;

        targetRoofRotation = Quaternion.Euler(0f, roofAzimuth, 0f) * Quaternion.Euler(roofTilt, 0f, 0f);
        targetOppositeRoofRotation = Quaternion.Euler(0f, oppositeAzimuthDeg, 0f) * Quaternion.Euler(oppTiltSigned, 0f, 0f);

        if (alignToSunIncidence)
        {
            targetRoofRotation *= Quaternion.Euler(angleOfIncidenceDeg, 0f, 0f);
            targetOppositeRoofRotation *= Quaternion.Euler(oppositeAngleOfIncidenceDeg, 0f, 0f);
        }

        if (joinAtTopRidge)
        {
            Vector3 ridgePoint = new Vector3(0f, ridgeHeight, 0f);
            targetRoofPosition = SolarIrradianceCalculator.ComputeCenterFromTopRidge(ridgePoint, roofAzimuth, roofTilt, roofSlopeLength);
            targetOppositeRoofPosition = SolarIrradianceCalculator.ComputeCenterFromTopRidge(ridgePoint, oppositeAzimuthDeg, oppTiltSigned, roofSlopeLength);
        }
        else
        {
            targetRoofPosition = Vector3.zero;
            targetOppositeRoofPosition = Vector3.zero;
        }

        if (result.sunDirection.sqrMagnitude > 0.0001f)
        {
            targetSunRotation = Quaternion.LookRotation(-result.sunDirection, Vector3.up);
        }
    }

    private void SnapSceneTargetsImmediately()
    {
        if (roofTarget != null)
        {
            roofTarget.position = targetRoofPosition;
            roofTarget.rotation = targetRoofRotation;
        }
        if (oppositeRoofTarget != null)
        {
            oppositeRoofTarget.position = targetOppositeRoofPosition;
            oppositeRoofTarget.rotation = targetOppositeRoofRotation;
        }
        if (sunLight != null)
        {
            sunLight.transform.rotation = targetSunRotation;
        }
    }

    private void ResolveReferences()
    {
        if (roofTarget == null)
        {
            GameObject foundRoof = GameObject.Find("roof") ?? GameObject.Find("Roof");
            if (foundRoof != null) roofTarget = foundRoof.transform;
        }

        if (oppositeRoofTarget == null)
        {
            GameObject foundOpposite = GameObject.Find("opposite_roof") ?? GameObject.Find("OppositeRoof");
            if (foundOpposite != null) oppositeRoofTarget = foundOpposite.transform;
        }

        if (sunLight == null)
        {
            sunLight = RenderSettings.sun != null ? RenderSettings.sun : FindAnyObjectByType<Light>();
        }
    }

    private void UpdateSunHorizonState()
    {
        if (sunLight == null || !disableSunBelowHorizon) return;

        bool isAboveHorizon = sunAltitudeDeg > 0f;
        if (sunLight.enabled != isAboveHorizon)
        {
            sunLight.enabled = isAboveHorizon;
        }
    }

    private bool HasInputsChanged()
    {
        if (!hasCachedState) return true;

        return !Mathf.Approximately(latitude, lastLat) ||
               !Mathf.Approximately(longitude, lastLng) ||
               dayOfYear != lastDay ||
               !Mathf.Approximately(hourOfDay, lastHour) ||
               !Mathf.Approximately(roofTilt, lastTilt) ||
               !Mathf.Approximately(oppositeRoofTilt, lastOppTilt) ||
               !Mathf.Approximately(roofAzimuth, lastAzimuth) ||
               !Mathf.Approximately(roofSlopeLength, lastSlopeLen) ||
               !Mathf.Approximately(ridgeHeight, lastRidgeY) ||
               !Mathf.Approximately(roofAreaSquareMeters, lastArea) ||
               !Mathf.Approximately(panelEfficiency, lastEff) ||
               !Mathf.Approximately(performanceRatio, lastPr) ||
               !Mathf.Approximately(groundAlbedo, lastAlbedo) ||
               !Mathf.Approximately(atmosphericTransmittance, lastTrans) ||
               alignToSunIncidence != lastAlignMode ||
               joinAtTopRidge != lastJoinRidge ||
               flipOppositeTilt != lastFlipOppositeTilt;
    }

    private void CacheInputs()
    {
        lastLat = latitude;
        lastLng = longitude;
        lastDay = dayOfYear;
        lastHour = hourOfDay;
        lastTilt = roofTilt;
        lastOppTilt = oppositeRoofTilt;
        lastAzimuth = roofAzimuth;
        lastSlopeLen = roofSlopeLength;
        lastRidgeY = ridgeHeight;
        lastArea = roofAreaSquareMeters;
        lastEff = panelEfficiency;
        lastPr = performanceRatio;
        lastAlbedo = groundAlbedo;
        lastTrans = atmosphericTransmittance;
        lastAlignMode = alignToSunIncidence;
        lastJoinRidge = joinAtTopRidge;
        lastFlipOppositeTilt = flipOppositeTilt;
        hasCachedState = true;
    }
}