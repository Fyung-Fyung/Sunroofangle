using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class RoofSolarPowerVisualizer : MonoBehaviour
{
    public enum RoofMergeMode
    {
        AutoRidgeOrSideBySide,
        JoinAtTopRidge,
        SideBySide
    }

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

    [Header("Location & Time")]
    [Range(-90f, 90f)]
    public float latitude = 69.6546f;

    [Range(-180f, 180f)]
    public float longitude = 18.9637f;

    [Range(1, 365)]
    public int dayOfYear = 180;

    [Range(0f, 24f)]
    public float hourOfDay = 14.0f;

    [Header("Primary Roof Facing & Tilt (Real-World Limits)")]
    [Tooltip("0° = flat roof, up to 75° = steep pitched roof")]
    [Range(0f, 75f)]
    public float roofTilt = 25.0f;

    [Tooltip("Facing direction / azimuth clockwise from North (0=N, 90=E, 180=S, 270=W)")]
    [Range(0f, 360f)]
    public float roofAzimuth = 180.0f;

    [Header("Opposite Roof Facing & Tilt")]
    [Tooltip("Independent facing azimuth clockwise from North (0=N, 90=E, 180=S, 270=W)")]
    [Range(0f, 360f)]
    public float oppositeRoofAzimuth = 0.0f;

    [Tooltip("If true, automatically sets Opposite Roof Azimuth to Primary + 180° when Primary Azimuth changes")]
    public bool autoSyncOppositeAzimuth = false;

    [Tooltip("Independent tilt angle for the opposite roof (0° = flat, up to 75° = steep pitch)")]
    [Range(0f, 75f)]
    public float oppositeRoofTilt = 25.0f;

    [Header("Roof Merging & Geometry")]
    public RoofMergeMode mergeMode = RoofMergeMode.AutoRidgeOrSideBySide;

    [Tooltip("Slope length along each roof's local Z axis")]
    [Min(0.1f)]
    public float roofSlopeLength = 4.0f;

    [Tooltip("Width along each roof's local X axis (used for side-by-side placement)")]
    [Min(0.1f)]
    public float roofWidth = 6.0f;

    [Tooltip("Spacing between slopes when placed side-by-side (0 = seamless / single roof)")]
    [Min(0f)]
    public float sideBySideGap = 0.0f;

    [Tooltip("World Y height of the shared roof ridge / reference height")]
    public float ridgeHeight = 2.0f;

    [Header("Top 5 Solar Panels in Nigeria")]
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

    [Header("Solar PV Areas & Site Parameters")]
    [Tooltip("Usable solar area in m² for the primary roof (does NOT resize 3D roof object)")]
    [Min(0.1f)]
    public float roofAreaSquareMeters = 24.0f;

    [Tooltip("Usable solar area in m² for the opposite roof (does NOT resize 3D roof object)")]
    [Min(0.1f)]
    public float oppositeRoofAreaSquareMeters = 24.0f;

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
    public InputField oppositeRoofAreaInputField;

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
    [SerializeField] private float oppositeAngleOfIncidenceDeg;
    [SerializeField] private float oppositeIrradianceWm2;
    [SerializeField] private float oppositePowerWatts;
    [SerializeField] private float oppositePowerKilowatts;

    private const double SolarConstantWm2 = 1367.0;

    private Vector3 targetRoofPosition = Vector3.zero;
    private Vector3 targetOppositeRoofPosition = Vector3.zero;
    private Quaternion targetRoofRotation = Quaternion.identity;
    private Quaternion targetOppositeRoofRotation = Quaternion.identity;
    private Quaternion targetSunRotation = Quaternion.identity;

    private Image[] panelRowBackgrounds;
    private int lastSelectedPanelIndex = -1;

    private float lastLat, lastLng, lastHour, lastTilt, lastOppTilt, lastAzimuth, lastOppAzimuth;
    private float lastSlopeLen, lastWidth, lastGap, lastRidgeY;
    private float lastArea, lastOppArea, lastEff, lastPr, lastAlbedo, lastTrans;
    private int lastDay;
    private bool lastAlignMode, lastAutoSyncOppAz;
    private RoofMergeMode lastMergeMode;
    private bool hasCachedState;

    private void Awake()
    {
        ResolveReferences();
        ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);

        if (autoSyncOppositeAzimuth)
        {
            oppositeRoofAzimuth = (roofAzimuth + 180f) % 360f;
        }

        if (Application.isPlaying && buildRuntimeUI)
        {
            BuildDefaultUI();
        }

        RecalculateAll(logResult: false, syncInputFields: true);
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
    }

    private void Update()
    {
        ResolveReferences();

        if (selectedPanelIndex != lastSelectedPanelIndex)
        {
            ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);
        }

        if (autoSyncOppositeAzimuth && !Mathf.Approximately(roofAzimuth, lastAzimuth))
        {
            oppositeRoofAzimuth = (roofAzimuth + 180f) % 360f;
        }

        if (HasInputsChanged())
        {
            RecalculateAll(logResult: logChangesToConsole, syncInputFields: false);
        }

        float step = turnSpeed * Time.deltaTime;

        if (roofTarget != null)
        {
            roofTarget.position = Vector3.Lerp(roofTarget.position, targetRoofPosition, step);
            roofTarget.rotation = Quaternion.Slerp(roofTarget.rotation, targetRoofRotation, step);
        }

        if (oppositeRoofTarget != null)
        {
            oppositeRoofTarget.position = Vector3.Lerp(
                oppositeRoofTarget.position,
                targetOppositeRoofPosition,
                step
            );
            oppositeRoofTarget.rotation = Quaternion.Slerp(
                oppositeRoofTarget.rotation,
                targetOppositeRoofRotation,
                step
            );
        }

        if (sunLight != null)
        {
            sunLight.transform.rotation = Quaternion.Slerp(sunLight.transform.rotation, targetSunRotation, step);
            UpdateSunHorizonState();
        }
    }

    private void OnValidate()
    {
        roofTilt = Mathf.Clamp(roofTilt, 0f, 75f);
        oppositeRoofTilt = Mathf.Clamp(oppositeRoofTilt, 0f, 75f);

#if UNITY_EDITOR
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            ResolveReferences();

            if (autoSyncOppositeAzimuth && !Mathf.Approximately(roofAzimuth, lastAzimuth))
            {
                oppositeRoofAzimuth = (roofAzimuth + 180f) % 360f;
            }

            if (selectedPanelIndex != lastSelectedPanelIndex)
            {
                ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);
            }

            RecalculateAll(logResult: false, syncInputFields: true);

            if (!Application.isPlaying)
            {
                SnapSceneTargetsImmediately();
                UpdateSunHorizonState();
            }
        };
#endif
    }

    [ContextMenu("Set Opposite Azimuth to Primary + 180°")]
    public void SnapOppositeAzimuth180()
    {
        oppositeRoofAzimuth = (roofAzimuth + 180f) % 360f;
        RecalculateAll(logResult: logChangesToConsole, syncInputFields: false);
    }

    public void SelectPanelPreset(int index)
    {
        ApplySelectedPanelPreset(index, recalculate: true);
    }

    private void ApplySelectedPanelPreset(int index, bool recalculate)
    {
        if (nigerianTopPanels == null || nigerianTopPanels.Length == 0) return;

        selectedPanelIndex = Mathf.Clamp(index, 0, nigerianTopPanels.Length - 1);
        lastSelectedPanelIndex = selectedPanelIndex;
        panelEfficiency = nigerianTopPanels[selectedPanelIndex].efficiency;
        UpdatePanelTableHighlight();

        if (recalculate)
        {
            RecalculateAll(logResult: logChangesToConsole, syncInputFields: false);
        }
    }

    private void UpdatePanelTableHighlight()
    {
        if (panelRowBackgrounds == null) return;

        Color normalRow = new Color(0.14f, 0.18f, 0.25f, 0.95f);
        Color selectedRow = new Color(0.16f, 0.45f, 0.72f, 1.0f);

        for (int i = 0; i < panelRowBackgrounds.Length; i++)
        {
            if (panelRowBackgrounds[i] != null)
            {
                panelRowBackgrounds[i].color = (i == selectedPanelIndex) ? selectedRow : normalRow;
            }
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

    private static Vector3 ComputeCenterFromTopRidge(Vector3 ridgePoint, float azimuthDeg, float tiltDeg, float slopeLen)
    {
        float halfLen = slopeLen * 0.5f;
        float azRad = Mathf.Deg2Rad * azimuthDeg;
        float tiltRad = Mathf.Deg2Rad * tiltDeg;

        float horizontalStep = halfLen * Mathf.Cos(tiltRad);
        float verticalStep = -halfLen * Mathf.Sin(tiltRad);

        Vector3 horizDir = new Vector3(Mathf.Sin(azRad), 0f, Mathf.Cos(azRad));
        return ridgePoint + horizDir * horizontalStep + Vector3.up * verticalStep;
    }

    private void ComputeMergedRoofPositions(
        out Vector3 primaryPos,
        out Vector3 oppositePos)
    {
        float azRad = Mathf.Deg2Rad * roofAzimuth;
        Vector3 primaryDir = new Vector3(Mathf.Sin(azRad), 0f, Mathf.Cos(azRad)).normalized;
        Vector3 rightDir = Vector3.Cross(Vector3.up, primaryDir).normalized;

        float azDiff = Mathf.DeltaAngle(roofAzimuth, oppositeRoofAzimuth);
        float tiltDiff = Mathf.Abs(roofTilt - oppositeRoofTilt);
        bool nearlyCoplanarOrSameFacing = Mathf.Abs(azDiff) <= 5f && tiltDiff <= 5f;

        bool useSideBySide =
            mergeMode == RoofMergeMode.SideBySide ||
            (mergeMode == RoofMergeMode.AutoRidgeOrSideBySide && nearlyCoplanarOrSameFacing);

        if (useSideBySide)
        {
            // Two slopes side-by-side act like one unified roof across the width axis
            float lateralOffset = (roofWidth + sideBySideGap) * 0.5f;
            float primarySlopeHalfHoriz = (roofSlopeLength * 0.5f) * Mathf.Cos(Mathf.Deg2Rad * roofTilt);
            float primarySlopeHalfVert = (roofSlopeLength * 0.5f) * Mathf.Sin(Mathf.Deg2Rad * roofTilt);

            float oppSlopeHalfHoriz = (roofSlopeLength * 0.5f) * Mathf.Cos(Mathf.Deg2Rad * oppositeRoofTilt);
            float oppSlopeHalfVert = (roofSlopeLength * 0.5f) * Mathf.Sin(Mathf.Deg2Rad * oppositeRoofTilt);

            float oppAzRad = Mathf.Deg2Rad * oppositeRoofAzimuth;
            Vector3 oppDir = new Vector3(Mathf.Sin(oppAzRad), 0f, Mathf.Cos(oppAzRad)).normalized;

            Vector3 baseAnchor = new Vector3(0f, ridgeHeight, 0f);
            primaryPos = baseAnchor
                - rightDir * lateralOffset
                + primaryDir * primarySlopeHalfHoriz
                - Vector3.up * primarySlopeHalfVert;

            oppositePos = baseAnchor
                + rightDir * lateralOffset
                + oppDir * oppSlopeHalfHoriz
                - Vector3.up * oppSlopeHalfVert;
        }
        else
        {
            // Angled or opposite slopes meet at a shared top ridge point
            Vector3 ridgePoint = new Vector3(0f, ridgeHeight, 0f);
            primaryPos = ComputeCenterFromTopRidge(ridgePoint, roofAzimuth, roofTilt, roofSlopeLength);
            oppositePos = ComputeCenterFromTopRidge(ridgePoint, oppositeRoofAzimuth, oppositeRoofTilt, roofSlopeLength);
        }
    }

    private void BuildDefaultUI()
    {
        if (readoutText != null && roofAreaInputField != null && oppositeRoofAreaInputField != null) return;

        if (FindAnyObjectByType<EventSystem>() == null)
        {
            GameObject eventSystemObj = new GameObject("EventSystem");
            eventSystemObj.AddComponent<EventSystem>();

            Type inputSystemUiModuleType = Type.GetType(
                "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem"
            );

            if (inputSystemUiModuleType != null)
            {
                eventSystemObj.AddComponent(inputSystemUiModuleType);
            }
            else
            {
                eventSystemObj.AddComponent<StandaloneInputModule>();
            }
        }

        Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        GameObject canvasObj = new GameObject("SolarUI_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasObj.AddComponent<CanvasScaler>();
        canvasObj.AddComponent<GraphicRaycaster>();

        GameObject panelObj = new GameObject("SolarPanel");
        panelObj.transform.SetParent(canvasObj.transform, false);
        Image panelBg = panelObj.AddComponent<Image>();
        panelBg.color = new Color(0.08f, 0.10f, 0.14f, 0.88f);

        RectTransform panelRect = panelObj.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(16f, -16f);
        panelRect.sizeDelta = new Vector2(440f, 585f);

        // Primary Roof Area Input
        CreateAreaInputRow(
            panelObj.transform,
            uiFont,
            "PrimaryAreaRow",
            "Primary Area (m²):",
            -14f,
            roofAreaSquareMeters,
            OnPrimaryAreaChanged,
            out roofAreaInputField
        );

        // Opposite Roof Area Input
        CreateAreaInputRow(
            panelObj.transform,
            uiFont,
            "OppositeAreaRow",
            "Opposite Area (m²):",
            -44f,
            oppositeRoofAreaSquareMeters,
            OnOppositeAreaChanged,
            out oppositeRoofAreaInputField
        );

        // Top 5 Nigerian Solar Panels Table Header
        GameObject tableHeaderObj = new GameObject("PanelTableHeader");
        tableHeaderObj.transform.SetParent(panelObj.transform, false);
        Text headerText = tableHeaderObj.AddComponent<Text>();
        headerText.font = uiFont;
        headerText.fontSize = 13;
        headerText.fontStyle = FontStyle.Bold;
        headerText.color = new Color(0.75f, 0.88f, 1f);
        headerText.text = "Select Solar Panel (Top 5 in Nigeria)   |   Efficiency";
        RectTransform headerRect = tableHeaderObj.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(0f, 1f);
        headerRect.pivot = new Vector2(0f, 1f);
        headerRect.anchoredPosition = new Vector2(14f, -78f);
        headerRect.sizeDelta = new Vector2(412f, 22f);

        int count = nigerianTopPanels != null ? nigerianTopPanels.Length : 0;
        panelRowBackgrounds = new Image[count];
        float rowStartY = -102f;
        float rowHeight = 28f;
        float rowSpacing = 31f;

        for (int i = 0; i < count; i++)
        {
            int capturedIndex = i;
            SolarPanelPreset preset = nigerianTopPanels[i];

            GameObject rowObj = new GameObject($"PanelRow_{i}");
            rowObj.transform.SetParent(panelObj.transform, false);
            Image rowBg = rowObj.AddComponent<Image>();
            panelRowBackgrounds[i] = rowBg;

            Button rowBtn = rowObj.AddComponent<Button>();
            rowBtn.targetGraphic = rowBg;
            rowBtn.onClick.AddListener(() => SelectPanelPreset(capturedIndex));

            RectTransform rowRect = rowObj.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(0f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(14f, rowStartY - i * rowSpacing);
            rowRect.sizeDelta = new Vector2(412f, rowHeight);

            GameObject rowTextObj = new GameObject("RowText");
            rowTextObj.transform.SetParent(rowObj.transform, false);
            Text rowText = rowTextObj.AddComponent<Text>();
            rowText.font = uiFont;
            rowText.fontSize = 12;
            rowText.alignment = TextAnchor.MiddleLeft;
            rowText.color = Color.white;
            rowText.text = $"  {preset.brandAndModel}   —   {preset.notes}";

            RectTransform rowTextRect = rowTextObj.GetComponent<RectTransform>();
            rowTextRect.anchorMin = Vector2.zero;
            rowTextRect.anchorMax = Vector2.one;
            rowTextRect.offsetMin = new Vector2(6f, 0f);
            rowTextRect.offsetMax = new Vector2(-6f, 0f);
        }

        UpdatePanelTableHighlight();

        float readoutTopY = rowStartY - count * rowSpacing - 8f;
        GameObject textObj = new GameObject("ReadoutText");
        textObj.transform.SetParent(panelObj.transform, false);
        readoutText = textObj.AddComponent<Text>();
        readoutText.font = uiFont;
        readoutText.fontSize = 13;
        readoutText.lineSpacing = 1.2f;
        readoutText.color = new Color(0.92f, 0.96f, 1f);
        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 1f);
        textRect.anchorMax = new Vector2(0f, 1f);
        textRect.pivot = new Vector2(0f, 1f);
        textRect.anchoredPosition = new Vector2(14f, readoutTopY);
        textRect.sizeDelta = new Vector2(412f, 310f);
    }

    private static void CreateAreaInputRow(
        Transform parent,
        Font uiFont,
        string rowName,
        string labelString,
        float yPos,
        float initialValue,
        UnityEngine.Events.UnityAction<string> onEndEditAction,
        out InputField createdInput)
    {
        GameObject rowObj = new GameObject(rowName);
        rowObj.transform.SetParent(parent, false);
        RectTransform rowRect = rowObj.GetComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0f, 1f);
        rowRect.anchorMax = new Vector2(0f, 1f);
        rowRect.pivot = new Vector2(0f, 1f);
        rowRect.anchoredPosition = new Vector2(14f, yPos);
        rowRect.sizeDelta = new Vector2(412f, 26f);

        GameObject labelObj = new GameObject("Label");
        labelObj.transform.SetParent(rowObj.transform, false);
        Text label = labelObj.AddComponent<Text>();
        label.font = uiFont;
        label.fontSize = 14;
        label.alignment = TextAnchor.MiddleLeft;
        label.color = Color.white;
        label.text = labelString;
        RectTransform labelRect = labelObj.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 0f);
        labelRect.anchorMax = new Vector2(0f, 1f);
        labelRect.pivot = new Vector2(0f, 0.5f);
        labelRect.anchoredPosition = new Vector2(0f, 0f);
        labelRect.sizeDelta = new Vector2(150f, 0f);

        GameObject inputObj = new GameObject("Input");
        inputObj.transform.SetParent(rowObj.transform, false);
        Image inputBg = inputObj.AddComponent<Image>();
        inputBg.color = Color.white;
        RectTransform inputRect = inputObj.GetComponent<RectTransform>();
        inputRect.anchorMin = new Vector2(0f, 0f);
        inputRect.anchorMax = new Vector2(0f, 1f);
        inputRect.pivot = new Vector2(0f, 0.5f);
        inputRect.anchoredPosition = new Vector2(154f, 0f);
        inputRect.sizeDelta = new Vector2(110f, 0f);

        GameObject inputTextObj = new GameObject("Text");
        inputTextObj.transform.SetParent(inputObj.transform, false);
        Text inputTextComp = inputTextObj.AddComponent<Text>();
        inputTextComp.font = uiFont;
        inputTextComp.fontSize = 14;
        inputTextComp.color = Color.black;
        inputTextComp.supportRichText = false;
        RectTransform inputTextRect = inputTextObj.GetComponent<RectTransform>();
        inputTextRect.anchorMin = Vector2.zero;
        inputTextRect.anchorMax = Vector2.one;
        inputTextRect.offsetMin = new Vector2(6f, 2f);
        inputTextRect.offsetMax = new Vector2(-6f, -2f);

        createdInput = inputObj.AddComponent<InputField>();
        createdInput.textComponent = inputTextComp;
        createdInput.contentType = InputField.ContentType.DecimalNumber;
        createdInput.text = initialValue.ToString("0.##");
        createdInput.onEndEdit.AddListener(onEndEditAction);
    }

    private void OnPrimaryAreaChanged(string rawText)
    {
        if (float.TryParse(rawText, out float parsedArea) && parsedArea >= 0.1f)
        {
            roofAreaSquareMeters = parsedArea;
            RecalculateAll(logResult: logChangesToConsole, syncInputFields: false);
        }
        else if (roofAreaInputField != null)
        {
            roofAreaInputField.text = roofAreaSquareMeters.ToString("0.##");
        }
    }

    private void OnOppositeAreaChanged(string rawText)
    {
        if (float.TryParse(rawText, out float parsedArea) && parsedArea >= 0.1f)
        {
            oppositeRoofAreaSquareMeters = parsedArea;
            RecalculateAll(logResult: logChangesToConsole, syncInputFields: false);
        }
        else if (oppositeRoofAreaInputField != null)
        {
            oppositeRoofAreaInputField.text = oppositeRoofAreaSquareMeters.ToString("0.##");
        }
    }

    private void RefreshUI(bool syncInputFields)
    {
        if (syncInputFields)
        {
            if (roofAreaInputField != null && !roofAreaInputField.isFocused)
            {
                roofAreaInputField.text = roofAreaSquareMeters.ToString("0.##");
            }
            if (oppositeRoofAreaInputField != null && !oppositeRoofAreaInputField.isFocused)
            {
                oppositeRoofAreaInputField.text = oppositeRoofAreaSquareMeters.ToString("0.##");
            }
        }

        if (readoutText != null)
        {
            string activePanelName = (nigerianTopPanels != null && selectedPanelIndex >= 0 && selectedPanelIndex < nigerianTopPanels.Length)
                ? nigerianTopPanels[selectedPanelIndex].brandAndModel
                : "Custom";

            readoutText.text =
                $"Panel: {activePanelName} ({panelEfficiency * 100f:F1}%)\n" +
                $"Day: {dayOfYear}  |  Hour: {FormatHour(hourOfDay)}  |  Mode: {mergeMode}\n" +
                $"Sun Alt: {sunAltitudeDeg:F1}°  |  Sun Az: {sunAzimuthDeg:F1}°\n" +
                $"--- Primary (Az {roofAzimuth:F0}°, Tilt {roofTilt:F0}°, {roofAreaSquareMeters:F1} m²) ---\n" +
                $"Incidence: {angleOfIncidenceDeg:F1}°  |  Irradiance: {roofIrradianceWm2:F1} W/m²\n" +
                $"Power: {estimatedPowerWatts:F0} W ({estimatedPowerKilowatts:F2} kW)\n" +
                $"--- Opposite (Az {oppositeRoofAzimuth:F0}°, Tilt {oppositeRoofTilt:F0}°, {oppositeRoofAreaSquareMeters:F1} m²) ---\n" +
                $"Incidence: {oppositeAngleOfIncidenceDeg:F1}°  |  Irradiance: {oppositeIrradianceWm2:F1} W/m²\n" +
                $"Power: {oppositePowerWatts:F0} W ({oppositePowerKilowatts:F2} kW)";
        }
    }

    private static string FormatHour(float hour)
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

    private void ResolveReferences()
    {
        if (roofTarget == null)
        {
            GameObject foundRoof = GameObject.Find("Roof");
            if (foundRoof != null) roofTarget = foundRoof.transform;
        }

        if (oppositeRoofTarget == null)
        {
            GameObject foundOpposite = GameObject.Find("OppositeRoof");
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
               !Mathf.Approximately(oppositeRoofAzimuth, lastOppAzimuth) ||
               !Mathf.Approximately(roofSlopeLength, lastSlopeLen) ||
               !Mathf.Approximately(roofWidth, lastWidth) ||
               !Mathf.Approximately(sideBySideGap, lastGap) ||
               !Mathf.Approximately(ridgeHeight, lastRidgeY) ||
               !Mathf.Approximately(roofAreaSquareMeters, lastArea) ||
               !Mathf.Approximately(oppositeRoofAreaSquareMeters, lastOppArea) ||
               !Mathf.Approximately(panelEfficiency, lastEff) ||
               !Mathf.Approximately(performanceRatio, lastPr) ||
               !Mathf.Approximately(groundAlbedo, lastAlbedo) ||
               !Mathf.Approximately(atmosphericTransmittance, lastTrans) ||
               alignToSunIncidence != lastAlignMode ||
               autoSyncOppositeAzimuth != lastAutoSyncOppAz ||
               mergeMode != lastMergeMode;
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
        lastOppAzimuth = oppositeRoofAzimuth;
        lastSlopeLen = roofSlopeLength;
        lastWidth = roofWidth;
        lastGap = sideBySideGap;
        lastRidgeY = ridgeHeight;
        lastArea = roofAreaSquareMeters;
        lastOppArea = oppositeRoofAreaSquareMeters;
        lastEff = panelEfficiency;
        lastPr = performanceRatio;
        lastAlbedo = groundAlbedo;
        lastTrans = atmosphericTransmittance;
        lastAlignMode = alignToSunIncidence;
        lastAutoSyncOppAz = autoSyncOppositeAzimuth;
        lastMergeMode = mergeMode;
        hasCachedState = true;
    }

    [ContextMenu("Recalculate & Log Now")]
    public void ForceRecalculateNow()
    {
        ResolveReferences();
        RecalculateAll(logResult: true, syncInputFields: true);
        SnapSceneTargetsImmediately();
        UpdateSunHorizonState();
    }

    public void RecalculateAll(bool logResult = false, bool syncInputFields = true)
    {
        roofTilt = Mathf.Clamp(roofTilt, 0f, 75f);
        oppositeRoofTilt = Mathf.Clamp(oppositeRoofTilt, 0f, 75f);

        // 1. Solar geometry
        double dayAngleRad = (2.0 * Math.PI / 365.25) * (dayOfYear - 1 + hourOfDay / 24.0);

        double distanceCorrection = 1.000110
            + 0.034221 * Math.Cos(dayAngleRad)
            + 0.001280 * Math.Sin(dayAngleRad)
            + 0.000719 * Math.Cos(2.0 * dayAngleRad)
            + 0.000077 * Math.Sin(2.0 * dayAngleRad);

        double solarConstantCorrected = SolarConstantWm2 * distanceCorrection;

        float time = Mathf.Deg2Rad * (360f / 365.25f) * (90f - dayOfYear + hourOfDay / 24f);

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

        float solarHourAngle = (hourOfDay - 12f) * 15f + longitude + timeCorrection;
        if (solarHourAngle > 180f) solarHourAngle -= 360f;
        if (solarHourAngle < -180f) solarHourAngle += 360f;

        float latRad = Mathf.Deg2Rad * latitude;
        float decRad = Mathf.Deg2Rad * declination;
        float shaRad = Mathf.Deg2Rad * solarHourAngle;

        float cosZenith = Mathf.Sin(latRad) * Mathf.Sin(decRad) +
                          Mathf.Cos(latRad) * Mathf.Cos(decRad) * Mathf.Cos(shaRad);
        cosZenith = Mathf.Clamp(cosZenith, -1f, 1f);

        float zenithRad = Mathf.Acos(cosZenith);
        float zenithDeg = Mathf.Rad2Deg * zenithRad;
        sunAltitudeDeg = 90f - zenithDeg;

        float sinZenith = Mathf.Sin(zenithRad);
        float cosAzimuth = sinZenith > 0.0001f
            ? (Mathf.Sin(decRad) - Mathf.Sin(latRad) * cosZenith) / (Mathf.Cos(latRad) * sinZenith)
            : 0f;
        cosAzimuth = Mathf.Clamp(cosAzimuth, -1f, 1f);

        sunAzimuthDeg = Mathf.Rad2Deg * Mathf.Acos(cosAzimuth);
        if (solarHourAngle > 0f)
        {
            sunAzimuthDeg = 360f - sunAzimuthDeg;
        }

        // 2. Vectors in Unity world space (X = East, Y = Up, Z = North)
        float altRad = Mathf.Deg2Rad * sunAltitudeDeg;
        float sunAzRad = Mathf.Deg2Rad * sunAzimuthDeg;
        Vector3 sunDir = new Vector3(
            Mathf.Cos(altRad) * Mathf.Sin(sunAzRad),
            Mathf.Sin(altRad),
            Mathf.Cos(altRad) * Mathf.Cos(sunAzRad)
        ).normalized;

        float tiltRad = Mathf.Deg2Rad * roofTilt;
        float roofAzRad = Mathf.Deg2Rad * roofAzimuth;
        Vector3 roofNormal = new Vector3(
            Mathf.Sin(tiltRad) * Mathf.Sin(roofAzRad),
            Mathf.Cos(tiltRad),
            Mathf.Sin(tiltRad) * Mathf.Cos(roofAzRad)
        ).normalized;

        float oppTiltRad = Mathf.Deg2Rad * oppositeRoofTilt;
        float oppAzRad = Mathf.Deg2Rad * oppositeRoofAzimuth;
        Vector3 oppositeNormal = new Vector3(
            Mathf.Sin(oppTiltRad) * Mathf.Sin(oppAzRad),
            Mathf.Cos(oppTiltRad),
            Mathf.Sin(oppTiltRad) * Mathf.Cos(oppAzRad)
        ).normalized;

        float dotSunRoof = Vector3.Dot(sunDir, roofNormal);
        angleOfIncidenceDeg = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp01(dotSunRoof));

        float dotSunOpposite = Vector3.Dot(sunDir, oppositeNormal);
        oppositeAngleOfIncidenceDeg = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp01(dotSunOpposite));

        // 3. Irradiance calculations (W/m²) for primary and opposite roof slopes
        double diffuseViewFactorPrimary = (1.0 + Math.Cos(tiltRad)) * 0.5;
        double groundViewFactorPrimary = (1.0 - Math.Cos(tiltRad)) * 0.5;

        double diffuseViewFactorOpposite = (1.0 + Math.Cos(oppTiltRad)) * 0.5;
        double groundViewFactorOpposite = (1.0 - Math.Cos(oppTiltRad)) * 0.5;

        if (sunAltitudeDeg <= 0f)
        {
            extraterrestrialIrradianceWm2 = 0f;
            horizontalIrradianceWm2 = 0f;
            roofIrradianceWm2 = 0f;
            oppositeIrradianceWm2 = 0f;
        }
        else
        {
            double gExtHorizontal = solarConstantCorrected * Math.Max(0.0, Math.Cos(zenithRad));
            extraterrestrialIrradianceWm2 = (float)gExtHorizontal;

            double airMass = 1.0 / (Math.Cos(zenithRad) + 0.50572 * Math.Pow(96.07995 - zenithDeg, -1.6364));
            airMass = Math.Max(1.0, Math.Min(airMass, 40.0));

            double tau = Math.Clamp(atmosphericTransmittance, 0.1f, 0.95f);
            double directNormalIrradiance = solarConstantCorrected * Math.Pow(tau, airMass);
            double directHorizontal = directNormalIrradiance * Math.Cos(zenithRad);

            double diffuseHorizontal = (0.271 - 0.294 * tau) * gExtHorizontal;
            diffuseHorizontal = Math.Max(0.0, diffuseHorizontal);

            double globalHorizontal = directHorizontal + diffuseHorizontal;
            horizontalIrradianceWm2 = (float)globalHorizontal;

            double cosIncidencePrimary = Math.Max(0.0, dotSunRoof);
            double directPrimary = directNormalIrradiance * cosIncidencePrimary;
            double diffusePrimary = diffuseHorizontal * diffuseViewFactorPrimary;
            double reflectedPrimary = globalHorizontal * groundAlbedo * groundViewFactorPrimary;
            roofIrradianceWm2 = (float)(directPrimary + diffusePrimary + reflectedPrimary);

            double cosIncidenceOpposite = Math.Max(0.0, dotSunOpposite);
            double directOpposite = directNormalIrradiance * cosIncidenceOpposite;
            double diffuseOpposite = diffuseHorizontal * diffuseViewFactorOpposite;
            double reflectedOpposite = globalHorizontal * groundAlbedo * groundViewFactorOpposite;
            oppositeIrradianceWm2 = (float)(directOpposite + diffuseOpposite + reflectedOpposite);
        }

        // 4. Solar power generation (W and kW) using each side's own area
        double efficiencyAndLosses = panelEfficiency * performanceRatio;
        estimatedPowerWatts = (float)(roofIrradianceWm2 * roofAreaSquareMeters * efficiencyAndLosses);
        estimatedPowerKilowatts = estimatedPowerWatts / 1000f;

        oppositePowerWatts = (float)(oppositeIrradianceWm2 * oppositeRoofAreaSquareMeters * efficiencyAndLosses);
        oppositePowerKilowatts = oppositePowerWatts / 1000f;

        // 5. Target positions & rotations for primary roof, opposite roof, and directional sun light
        Quaternion primaryYaw = Quaternion.Euler(0f, roofAzimuth, 0f);
        Quaternion primaryPitch = Quaternion.Euler(roofTilt, 0f, 0f);
        targetRoofRotation = primaryYaw * primaryPitch;

        Quaternion oppositeYaw = Quaternion.Euler(0f, oppositeRoofAzimuth, 0f);
        Quaternion oppositePitch = Quaternion.Euler(oppositeRoofTilt, 0f, 0f);
        targetOppositeRoofRotation = oppositeYaw * oppositePitch;

        if (alignToSunIncidence)
        {
            targetRoofRotation *= Quaternion.Euler(angleOfIncidenceDeg, 0f, 0f);
            targetOppositeRoofRotation *= Quaternion.Euler(oppositeAngleOfIncidenceDeg, 0f, 0f);
        }

        ComputeMergedRoofPositions(out targetRoofPosition, out targetOppositeRoofPosition);

        if (sunDir.sqrMagnitude > 0.0001f)
        {
            targetSunRotation = Quaternion.LookRotation(-sunDir, Vector3.up);
        }

        CacheInputs();
        RefreshUI(syncInputFields);

        if (logResult)
        {
            Debug.Log(
                $"<b>--- Solar Irradiance & Roof Power ---</b>\n" +
                $"Primary (Az {roofAzimuth:F0}°, Tilt {roofTilt:F1}°, {roofAreaSquareMeters:F1} m²): {roofIrradianceWm2:F1} W/m² | {estimatedPowerWatts:F0} W ({estimatedPowerKilowatts:F2} kW)\n" +
                $"Opposite (Az {oppositeRoofAzimuth:F0}°, Tilt {oppositeRoofTilt:F1}°, {oppositeRoofAreaSquareMeters:F1} m²): {oppositeIrradianceWm2:F1} W/m² | {oppositePowerWatts:F0} W ({oppositePowerKilowatts:F2} kW)"
            );
        }
    }
}git 