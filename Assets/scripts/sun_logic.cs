using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class RoofSolarPowerVisualizer : MonoBehaviour
{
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

    private sealed class PowerCurveGraphic : MaskableGraphic
    {
        private readonly List<Vector2> normalizedPoints = new List<Vector2>();
        private Color lineColor = new Color(0.20f, 0.90f, 1.00f, 1.00f);
        private float lineThickness = 4f;

        public override Texture mainTexture => Texture2D.whiteTexture;

        public void SetPoints(List<Vector2> points, Color color, float thickness)
        {
            normalizedPoints.Clear();
            if (points != null)
            {
                normalizedPoints.AddRange(points);
            }
            lineColor = color;
            lineThickness = Mathf.Max(1.5f, thickness);
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (normalizedPoints.Count < 2) return;

            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 2f || rect.height <= 2f) return;

            float halfT = lineThickness * 0.5f;
            UIVertex vert = UIVertex.simpleVert;
            vert.color = lineColor;

            for (int i = 0; i < normalizedPoints.Count - 1; i++)
            {
                Vector2 p0 = new Vector2(
                    rect.xMin + Mathf.Clamp01(normalizedPoints[i].x) * rect.width,
                    rect.yMin + Mathf.Clamp01(normalizedPoints[i].y) * rect.height
                );
                Vector2 p1 = new Vector2(
                    rect.xMin + Mathf.Clamp01(normalizedPoints[i + 1].x) * rect.width,
                    rect.yMin + Mathf.Clamp01(normalizedPoints[i + 1].y) * rect.height
                );

                Vector2 seg = p1 - p0;
                float segLen = seg.magnitude;
                if (segLen < 0.0001f) continue;

                Vector2 perp = new Vector2(-seg.y / segLen, seg.x / segLen) * halfT;

                int idx = vh.currentVertCount;
                vert.position = p0 - perp;
                vh.AddVert(vert);

                vert.position = p0 + perp;
                vh.AddVert(vert);

                vert.position = p1 + perp;
                vh.AddVert(vert);

                vert.position = p1 - perp;
                vh.AddVert(vert);

                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }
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

    private const double SolarConstantWm2 = 1367.0;

    private Vector3 targetRoofPosition = Vector3.zero;
    private Vector3 targetOppositeRoofPosition = Vector3.zero;
    private Quaternion targetRoofRotation = Quaternion.identity;
    private Quaternion targetOppositeRoofRotation = Quaternion.identity;
    private Quaternion targetSunRotation = Quaternion.identity;

    private Image[] panelRowBackgrounds;
    private int lastSelectedPanelIndex = -1;

    private PowerCurveGraphic powerCurveGraphic;
    private Text graphTitleText;
    private Text graphPeakLabel;
    private Text graphStartHourLabel;
    private Text graphSunsetLabel;
    private Text graphSummaryLabel;
    private RectTransform nowMarkerRect;

    private Slider latSlider;
    private Slider lngSlider;
    private Slider daySlider;
    private Slider hourSlider;
    private Slider azimuthSlider;
    private Slider tiltSlider;
    private Slider oppTiltSlider;
    private Slider ridgeHeightSlider;
    private Slider slopeLengthSlider;
    private Slider effSlider;
    private Slider prSlider;
    private Slider albedoSlider;
    private Slider transSlider;

    private Text latVal;
    private Text lngVal;
    private Text dayVal;
    private Text hourVal;
    private Text azimuthVal;
    private Text tiltVal;
    private Text oppTiltVal;
    private Text ridgeHeightVal;
    private Text slopeLengthVal;
    private Text effVal;
    private Text prVal;
    private Text albedoVal;
    private Text transVal;
    private bool isSyncingSliders;

    private float lastLat, lastLng, lastHour, lastTilt, lastOppTilt, lastAzimuth, lastSlopeLen, lastRidgeY;
    private float lastArea, lastEff, lastPr, lastAlbedo, lastTrans;
    private int lastDay;
    private bool lastAlignMode, lastJoinRidge;
    private bool hasCachedState;

    private void Awake()
    {
        ResolveReferences();
        ApplySelectedPanelPreset(selectedPanelIndex, recalculate: false);

        if (Application.isPlaying && buildRuntimeUI)
        {
            BuildDefaultUI();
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

        RefreshPowerGraph();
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

    private void ApplySelectedPanelPreset(int index, bool recalculate)
    {
        if (nigerianTopPanels == null || nigerianTopPanels.Length == 0) return;

        selectedPanelIndex = Mathf.Clamp(index, 0, nigerianTopPanels.Length - 1);
        lastSelectedPanelIndex = selectedPanelIndex;
        panelEfficiency = nigerianTopPanels[selectedPanelIndex].efficiency;
        UpdatePanelTableHighlight();
        SyncSlidersFromFields();

        if (recalculate)
        {
            RecalculateAll(logResult: logChangesToConsole, syncInputField: false);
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

    private static Font ResolveUIFont()
    {
        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (builtin != null) return builtin;
        return Font.CreateDynamicFontFromOSFont("Arial", 14);
    }

    private void BuildDefaultUI()
    {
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

        Font uiFont = ResolveUIFont();

        GameObject canvasObj = GameObject.Find("SolarUI_Canvas");
        if (canvasObj == null)
        {
            canvasObj = new GameObject("SolarUI_Canvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();
        }

        if (readoutText == null || roofAreaInputField == null)
        {
            GameObject panelObj = new GameObject("SolarPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panelObj.transform.SetParent(canvasObj.transform, false);
            Image panelBg = panelObj.GetComponent<Image>();
            panelBg.color = new Color(0.08f, 0.10f, 0.14f, 0.88f);

            RectTransform panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(16f, -16f);
            panelRect.sizeDelta = new Vector2(430f, 545f);

            GameObject labelObj = new GameObject("AreaLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelObj.transform.SetParent(panelObj.transform, false);
            Text areaLabel = labelObj.GetComponent<Text>();
            areaLabel.font = uiFont;
            areaLabel.fontSize = 14;
            areaLabel.color = Color.white;
            areaLabel.text = "Roof Area (m²):";
            RectTransform labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 1f);
            labelRect.anchorMax = new Vector2(0f, 1f);
            labelRect.pivot = new Vector2(0f, 1f);
            labelRect.anchoredPosition = new Vector2(14f, -14f);
            labelRect.sizeDelta = new Vector2(120f, 26f);

            GameObject inputObj = new GameObject("RoofAreaInput", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            inputObj.transform.SetParent(panelObj.transform, false);
            Image inputBg = inputObj.GetComponent<Image>();
            inputBg.color = Color.white;
            RectTransform inputRect = inputObj.GetComponent<RectTransform>();
            inputRect.anchorMin = new Vector2(0f, 1f);
            inputRect.anchorMax = new Vector2(0f, 1f);
            inputRect.pivot = new Vector2(0f, 1f);
            inputRect.anchoredPosition = new Vector2(138f, -14f);
            inputRect.sizeDelta = new Vector2(110f, 26f);

            GameObject inputTextObj = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            inputTextObj.transform.SetParent(inputObj.transform, false);
            Text inputTextComp = inputTextObj.GetComponent<Text>();
            inputTextComp.font = uiFont;
            inputTextComp.fontSize = 14;
            inputTextComp.color = Color.black;
            inputTextComp.supportRichText = false;
            RectTransform inputTextRect = inputTextObj.GetComponent<RectTransform>();
            inputTextRect.anchorMin = Vector2.zero;
            inputTextRect.anchorMax = Vector2.one;
            inputTextRect.offsetMin = new Vector2(6f, 2f);
            inputTextRect.offsetMax = new Vector2(-6f, -2f);

            roofAreaInputField = inputObj.AddComponent<InputField>();
            roofAreaInputField.textComponent = inputTextComp;
            roofAreaInputField.contentType = InputField.ContentType.DecimalNumber;
            roofAreaInputField.text = roofAreaSquareMeters.ToString("0.##");
            roofAreaInputField.onEndEdit.AddListener(OnRoofAreaInputChanged);

            GameObject tableHeaderObj = new GameObject("PanelTableHeader", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            tableHeaderObj.transform.SetParent(panelObj.transform, false);
            Text headerText = tableHeaderObj.GetComponent<Text>();
            headerText.font = uiFont;
            headerText.fontSize = 13;
            headerText.fontStyle = FontStyle.Bold;
            headerText.color = new Color(0.75f, 0.88f, 1f);
            headerText.text = "Select Solar Panel (Top 5 in Nigeria)   |   Efficiency";
            RectTransform headerRect = tableHeaderObj.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(0f, 1f);
            headerRect.pivot = new Vector2(0f, 1f);
            headerRect.anchoredPosition = new Vector2(14f, -48f);
            headerRect.sizeDelta = new Vector2(402f, 22f);

            int count = nigerianTopPanels != null ? nigerianTopPanels.Length : 0;
            panelRowBackgrounds = new Image[count];
            float rowStartY = -72f;
            float rowHeight = 28f;
            float rowSpacing = 31f;

            for (int i = 0; i < count; i++)
            {
                int capturedIndex = i;
                SolarPanelPreset preset = nigerianTopPanels[i];

                GameObject rowObj = new GameObject($"PanelRow_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                rowObj.transform.SetParent(panelObj.transform, false);
                Image rowBg = rowObj.GetComponent<Image>();
                panelRowBackgrounds[i] = rowBg;

                Button rowBtn = rowObj.AddComponent<Button>();
                rowBtn.targetGraphic = rowBg;
                rowBtn.onClick.AddListener(() => SelectPanelPreset(capturedIndex));

                RectTransform rowRect = rowObj.GetComponent<RectTransform>();
                rowRect.anchorMin = new Vector2(0f, 1f);
                rowRect.anchorMax = new Vector2(0f, 1f);
                rowRect.pivot = new Vector2(0f, 1f);
                rowRect.anchoredPosition = new Vector2(14f, rowStartY - i * rowSpacing);
                rowRect.sizeDelta = new Vector2(402f, rowHeight);

                GameObject rowTextObj = new GameObject("RowText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                rowTextObj.transform.SetParent(rowObj.transform, false);
                Text rowText = rowTextObj.GetComponent<Text>();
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
            GameObject textObj = new GameObject("ReadoutText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObj.transform.SetParent(panelObj.transform, false);
            readoutText = textObj.GetComponent<Text>();
            readoutText.font = uiFont;
            readoutText.fontSize = 13;
            readoutText.lineSpacing = 1.2f;
            readoutText.color = new Color(0.92f, 0.96f, 1f);
            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = new Vector2(0f, 1f);
            textRect.pivot = new Vector2(0f, 1f);
            textRect.anchoredPosition = new Vector2(14f, readoutTopY);
            textRect.sizeDelta = new Vector2(402f, 300f);
        }

        BuildRightSidePowerGraph(canvasObj.transform, uiFont);
        BuildRightScrollControls(canvasObj.transform, uiFont);
        SyncSlidersFromFields();
    }

    private void BuildRightSidePowerGraph(Transform canvasTransform, Font uiFont)
    {
        if (powerCurveGraphic != null) return;

        GameObject cardObj = new GameObject("RightPowerGraphCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardObj.transform.SetParent(canvasTransform, false);
        Image cardBg = cardObj.GetComponent<Image>();
        cardBg.color = new Color(0.08f, 0.10f, 0.14f, 0.90f);

        RectTransform cardRect = cardObj.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(1f, 1f);
        cardRect.anchorMax = new Vector2(1f, 1f);
        cardRect.pivot = new Vector2(1f, 1f);
        cardRect.anchoredPosition = new Vector2(-16f, -16f);
        cardRect.sizeDelta = new Vector2(430f, 290f);

        GameObject titleObj = new GameObject("GraphTitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleObj.transform.SetParent(cardObj.transform, false);
        graphTitleText = titleObj.GetComponent<Text>();
        graphTitleText.font = uiFont;
        graphTitleText.fontSize = 13;
        graphTitleText.fontStyle = FontStyle.Bold;
        graphTitleText.color = new Color(0.75f, 0.88f, 1f);
        graphTitleText.text = "Total Roof Power Until Sunset (kW)";
        RectTransform titleRect = titleObj.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.anchoredPosition = new Vector2(14f, -12f);
        titleRect.sizeDelta = new Vector2(-28f, 22f);

        GameObject peakObj = new GameObject("PeakLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        peakObj.transform.SetParent(cardObj.transform, false);
        graphPeakLabel = peakObj.GetComponent<Text>();
        graphPeakLabel.font = uiFont;
        graphPeakLabel.fontSize = 11;
        graphPeakLabel.alignment = TextAnchor.UpperRight;
        graphPeakLabel.color = new Color(0.85f, 0.92f, 1f);
        graphPeakLabel.text = "0.00 kW";
        RectTransform peakRect = peakObj.GetComponent<RectTransform>();
        peakRect.anchorMin = new Vector2(0f, 1f);
        peakRect.anchorMax = new Vector2(0f, 1f);
        peakRect.pivot = new Vector2(0f, 1f);
        peakRect.anchoredPosition = new Vector2(10f, -38f);
        peakRect.sizeDelta = new Vector2(56f, 20f);

        GameObject plotBgObj = new GameObject("PlotArea", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        plotBgObj.transform.SetParent(cardObj.transform, false);
        Image plotBg = plotBgObj.GetComponent<Image>();
        plotBg.color = new Color(0.04f, 0.06f, 0.09f, 0.95f);

        RectTransform plotRect = plotBgObj.GetComponent<RectTransform>();
        plotRect.anchorMin = new Vector2(0f, 0f);
        plotRect.anchorMax = new Vector2(1f, 1f);
        plotRect.offsetMin = new Vector2(70f, 54f);
        plotRect.offsetMax = new Vector2(-16f, -40f);

        GameObject markerObj = new GameObject("StartHourMarker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        markerObj.transform.SetParent(plotBgObj.transform, false);
        Image markerImg = markerObj.GetComponent<Image>();
        markerImg.color = new Color(1f, 0.78f, 0.2f, 0.35f);
        nowMarkerRect = markerObj.GetComponent<RectTransform>();
        nowMarkerRect.anchorMin = new Vector2(0f, 0f);
        nowMarkerRect.anchorMax = new Vector2(0f, 1f);
        nowMarkerRect.pivot = new Vector2(0.5f, 0.5f);
        nowMarkerRect.sizeDelta = new Vector2(1f, 0f);

        GameObject curveObj = new GameObject("PowerCurve", typeof(RectTransform), typeof(CanvasRenderer), typeof(PowerCurveGraphic));
        curveObj.transform.SetParent(plotBgObj.transform, false);
        powerCurveGraphic = curveObj.GetComponent<PowerCurveGraphic>();
        RectTransform curveRect = curveObj.GetComponent<RectTransform>();
        curveRect.anchorMin = Vector2.zero;
        curveRect.anchorMax = Vector2.one;
        curveRect.offsetMin = Vector2.zero;
        curveRect.offsetMax = Vector2.zero;

        GameObject startLblObj = new GameObject("StartHourLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        startLblObj.transform.SetParent(cardObj.transform, false);
        graphStartHourLabel = startLblObj.GetComponent<Text>();
        graphStartHourLabel.font = uiFont;
        graphStartHourLabel.fontSize = 11;
        graphStartHourLabel.color = new Color(0.85f, 0.92f, 1f);
        RectTransform startRect = startLblObj.GetComponent<RectTransform>();
        startRect.anchorMin = new Vector2(0f, 0f);
        startRect.anchorMax = new Vector2(0f, 0f);
        startRect.pivot = new Vector2(0f, 0f);
        startRect.anchoredPosition = new Vector2(70f, 30f);
        startRect.sizeDelta = new Vector2(120f, 18f);

        GameObject sunsetLblObj = new GameObject("SunsetLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        sunsetLblObj.transform.SetParent(cardObj.transform, false);
        graphSunsetLabel = sunsetLblObj.GetComponent<Text>();
        graphSunsetLabel.font = uiFont;
        graphSunsetLabel.fontSize = 11;
        graphSunsetLabel.alignment = TextAnchor.UpperRight;
        graphSunsetLabel.color = new Color(0.85f, 0.92f, 1f);
        RectTransform sunsetRect = sunsetLblObj.GetComponent<RectTransform>();
        sunsetRect.anchorMin = new Vector2(1f, 0f);
        sunsetRect.anchorMax = new Vector2(1f, 0f);
        sunsetRect.pivot = new Vector2(1f, 0f);
        sunsetRect.anchoredPosition = new Vector2(-16f, 30f);
        sunsetRect.sizeDelta = new Vector2(140f, 18f);

        GameObject summaryObj = new GameObject("GraphSummary", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        summaryObj.transform.SetParent(cardObj.transform, false);
        graphSummaryLabel = summaryObj.GetComponent<Text>();
        graphSummaryLabel.font = uiFont;
        graphSummaryLabel.fontSize = 12;
        graphSummaryLabel.color = Color.white;
        RectTransform sumRect = summaryObj.GetComponent<RectTransform>();
        sumRect.anchorMin = new Vector2(0f, 0f);
        sumRect.anchorMax = new Vector2(1f, 0f);
        sumRect.pivot = new Vector2(0f, 0f);
        sumRect.anchoredPosition = new Vector2(14f, 8f);
        sumRect.sizeDelta = new Vector2(-28f, 20f);
    }

    private void BuildRightScrollControls(Transform canvasTransform, Font uiFont)
    {
        if (azimuthSlider != null) return;

        GameObject cardObj = new GameObject("RightControlsScrollCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardObj.transform.SetParent(canvasTransform, false);
        Image cardBg = cardObj.GetComponent<Image>();
        cardBg.color = new Color(0.08f, 0.10f, 0.14f, 0.90f);

        RectTransform cardRect = cardObj.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(1f, 1f);
        cardRect.anchorMax = new Vector2(1f, 1f);
        cardRect.pivot = new Vector2(1f, 1f);
        cardRect.anchoredPosition = new Vector2(-16f, -314f);
        cardRect.sizeDelta = new Vector2(430f, 240f);

        GameObject headerObj = new GameObject("ControlsHeader", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        headerObj.transform.SetParent(cardObj.transform, false);
        Text headerText = headerObj.GetComponent<Text>();
        headerText.font = uiFont;
        headerText.fontSize = 12;
        headerText.fontStyle = FontStyle.Bold;
        headerText.color = new Color(0.75f, 0.88f, 1f);
        headerText.text = "Simulation & Roof Controls (Scroll)";
        RectTransform headerRect = headerObj.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0f, 1f);
        headerRect.anchoredPosition = new Vector2(14f, -10f);
        headerRect.sizeDelta = new Vector2(-28f, 18f);

        GameObject viewportObj = new GameObject("Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        viewportObj.transform.SetParent(cardObj.transform, false);
        Image vpImg = viewportObj.GetComponent<Image>();
        vpImg.color = new Color(0.04f, 0.06f, 0.09f, 0.65f);
        viewportObj.GetComponent<Mask>().showMaskGraphic = false;

        RectTransform vpRect = viewportObj.GetComponent<RectTransform>();
        vpRect.anchorMin = new Vector2(0f, 0f);
        vpRect.anchorMax = new Vector2(1f, 1f);
        vpRect.offsetMin = new Vector2(10f, 10f);
        vpRect.offsetMax = new Vector2(-10f, -32f);

        const int totalRows = 13;
        const float rowHeight = 24f;
        const float rowGap = 6f;
        float contentHeight = totalRows * (rowHeight + rowGap) + 6f;

        GameObject contentObj = new GameObject("Content", typeof(RectTransform));
        contentObj.transform.SetParent(viewportObj.transform, false);
        RectTransform contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, contentHeight);

        ScrollRect scrollRect = cardObj.AddComponent<ScrollRect>();
        scrollRect.content = contentRect;
        scrollRect.viewport = vpRect;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 24f;

        int idx = 0;
        float NextY() => -(4f + (idx++) * (rowHeight + rowGap));

        hourSlider = CreateControlRow(
            contentObj.transform, uiFont, "Hour", NextY(), rowHeight, 0f, 24f, false,
            v => { hourOfDay = Mathf.Round(v * 4f) * 0.25f; OnControlSliderChanged(); },
            out hourVal
        );

        daySlider = CreateControlRow(
            contentObj.transform, uiFont, "Day", NextY(), rowHeight, 1f, 365f, true,
            v => { dayOfYear = Mathf.RoundToInt(v); OnControlSliderChanged(); },
            out dayVal
        );

        latSlider = CreateControlRow(
            contentObj.transform, uiFont, "Latitude", NextY(), rowHeight, -90f, 90f, false,
            v => { latitude = v; OnControlSliderChanged(); },
            out latVal
        );

        lngSlider = CreateControlRow(
            contentObj.transform, uiFont, "Longitude", NextY(), rowHeight, -180f, 180f, false,
            v => { longitude = v; OnControlSliderChanged(); },
            out lngVal
        );

        azimuthSlider = CreateControlRow(
            contentObj.transform, uiFont, "Azimuth", NextY(), rowHeight, 0f, 360f, false,
            v => { roofAzimuth = v; OnControlSliderChanged(); },
            out azimuthVal
        );

        tiltSlider = CreateControlRow(
            contentObj.transform, uiFont, "Roof Tilt", NextY(), rowHeight, 0f, 90f, false,
            v => { roofTilt = v; OnControlSliderChanged(); },
            out tiltVal
        );

        oppTiltSlider = CreateControlRow(
            contentObj.transform, uiFont, "Opp. Tilt", NextY(), rowHeight, 0f, 90f, false,
            v => { oppositeRoofTilt = v; OnControlSliderChanged(); },
            out oppTiltVal
        );

        ridgeHeightSlider = CreateControlRow(
            contentObj.transform, uiFont, "Ridge Y", NextY(), rowHeight, -5f, 10f, false,
            v => { ridgeHeight = v; OnControlSliderChanged(); },
            out ridgeHeightVal
        );

        slopeLengthSlider = CreateControlRow(
            contentObj.transform, uiFont, "Slope Len", NextY(), rowHeight, 0.5f, 15f, false,
            v => { roofSlopeLength = v; OnControlSliderChanged(); },
            out slopeLengthVal
        );

        effSlider = CreateControlRow(
            contentObj.transform, uiFont, "Efficiency", NextY(), rowHeight, 0.05f, 0.45f, false,
            v => { panelEfficiency = v; OnControlSliderChanged(); },
            out effVal
        );

        prSlider = CreateControlRow(
            contentObj.transform, uiFont, "Perf. Ratio", NextY(), rowHeight, 0.30f, 1.00f, false,
            v => { performanceRatio = v; OnControlSliderChanged(); },
            out prVal
        );

        albedoSlider = CreateControlRow(
            contentObj.transform, uiFont, "Albedo", NextY(), rowHeight, 0f, 0.90f, false,
            v => { groundAlbedo = v; OnControlSliderChanged(); },
            out albedoVal
        );

        transSlider = CreateControlRow(
            contentObj.transform, uiFont, "Transmitt.", NextY(), rowHeight, 0.30f, 0.95f, false,
            v => { atmosphericTransmittance = v; OnControlSliderChanged(); },
            out transVal
        );
    }

    private Slider CreateControlRow(
        Transform parent,
        Font uiFont,
        string label,
        float topY,
        float rowHeight,
        float minVal,
        float maxVal,
        bool wholeNumbers,
        UnityEngine.Events.UnityAction<float> onValueChanged,
        out Text valueText)
    {
        GameObject rowObj = new GameObject($"Row_{label}", typeof(RectTransform));
        rowObj.transform.SetParent(parent, false);
        RectTransform rowRect = rowObj.GetComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0f, 1f);
        rowRect.anchorMax = new Vector2(1f, 1f);
        rowRect.pivot = new Vector2(0f, 1f);
        rowRect.anchoredPosition = new Vector2(6f, topY);
        rowRect.sizeDelta = new Vector2(-12f, rowHeight);

        GameObject lblObj = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        lblObj.transform.SetParent(rowObj.transform, false);
        Text lbl = lblObj.GetComponent<Text>();
        lbl.font = uiFont;
        lbl.fontSize = 11;
        lbl.alignment = TextAnchor.MiddleLeft;
        lbl.color = Color.white;
        lbl.text = label;
        RectTransform lblRect = lblObj.GetComponent<RectTransform>();
        lblRect.anchorMin = new Vector2(0f, 0f);
        lblRect.anchorMax = new Vector2(0f, 1f);
        lblRect.pivot = new Vector2(0f, 0.5f);
        lblRect.anchoredPosition = Vector2.zero;
        lblRect.sizeDelta = new Vector2(74f, 0f);

        GameObject sliderObj = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        sliderObj.transform.SetParent(rowObj.transform, false);
        RectTransform sliderRect = sliderObj.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0f, 0f);
        sliderRect.anchorMax = new Vector2(1f, 1f);
        sliderRect.pivot = new Vector2(0f, 0.5f);
        sliderRect.offsetMin = new Vector2(78f, 3f);
        sliderRect.offsetMax = new Vector2(-62f, -3f);

        GameObject bgObj = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgObj.transform.SetParent(sliderObj.transform, false);
        Image bgImg = bgObj.GetComponent<Image>();
        bgImg.color = new Color(0.20f, 0.25f, 0.34f, 1f);
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0f, 0.25f);
        bgRect.anchorMax = new Vector2(1f, 0.75f);
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        GameObject fillAreaObj = new GameObject("Fill Area", typeof(RectTransform));
        fillAreaObj.transform.SetParent(sliderObj.transform, false);
        RectTransform fillAreaRect = fillAreaObj.GetComponent<RectTransform>();
        fillAreaRect.anchorMin = new Vector2(0f, 0.25f);
        fillAreaRect.anchorMax = new Vector2(1f, 0.75f);
        fillAreaRect.offsetMin = Vector2.zero;
        fillAreaRect.offsetMax = Vector2.zero;

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillObj.transform.SetParent(fillAreaObj.transform, false);
        Image fillImg = fillObj.GetComponent<Image>();
        fillImg.color = new Color(0.20f, 0.80f, 1.00f, 1f);
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;

        GameObject handleAreaObj = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleAreaObj.transform.SetParent(sliderObj.transform, false);
        RectTransform handleAreaRect = handleAreaObj.GetComponent<RectTransform>();
        handleAreaRect.anchorMin = Vector2.zero;
        handleAreaRect.anchorMax = Vector2.one;
        handleAreaRect.offsetMin = new Vector2(5f, 0f);
        handleAreaRect.offsetMax = new Vector2(-5f, 0f);

        GameObject handleObj = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handleObj.transform.SetParent(handleAreaObj.transform, false);
        Image handleImg = handleObj.GetComponent<Image>();
        handleImg.color = Color.white;
        RectTransform handleRect = handleObj.GetComponent<RectTransform>();
        handleRect.sizeDelta = new Vector2(10f, 16f);

        Slider slider = sliderObj.GetComponent<Slider>();
        slider.targetGraphic = handleImg;
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.wholeNumbers = wholeNumbers;
        slider.onValueChanged.AddListener(onValueChanged);

        GameObject valObj = new GameObject("Value", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        valObj.transform.SetParent(rowObj.transform, false);
        valueText = valObj.GetComponent<Text>();
        valueText.font = uiFont;
        valueText.fontSize = 11;
        valueText.alignment = TextAnchor.MiddleRight;
        valueText.color = new Color(0.85f, 0.92f, 1f);
        RectTransform valRect = valObj.GetComponent<RectTransform>();
        valRect.anchorMin = new Vector2(1f, 0f);
        valRect.anchorMax = new Vector2(1f, 1f);
        valRect.pivot = new Vector2(1f, 0.5f);
        valRect.anchoredPosition = Vector2.zero;
        valRect.sizeDelta = new Vector2(56f, 0f);

        return slider;
    }

    private void OnControlSliderChanged()
    {
        if (isSyncingSliders) return;
        UpdateControlSliderLabels();
        RecalculateAll(logResult: logChangesToConsole, syncInputField: false);
    }

    private void SyncSlidersFromFields()
    {
        if (azimuthSlider == null) return;

        isSyncingSliders = true;
        hourSlider.SetValueWithoutNotify(Mathf.Clamp(hourOfDay, hourSlider.minValue, hourSlider.maxValue));
        daySlider.SetValueWithoutNotify(Mathf.Clamp(dayOfYear, daySlider.minValue, daySlider.maxValue));
        latSlider.SetValueWithoutNotify(Mathf.Clamp(latitude, latSlider.minValue, latSlider.maxValue));
        lngSlider.SetValueWithoutNotify(Mathf.Clamp(longitude, lngSlider.minValue, lngSlider.maxValue));
        azimuthSlider.SetValueWithoutNotify(Mathf.Clamp(roofAzimuth, azimuthSlider.minValue, azimuthSlider.maxValue));
        tiltSlider.SetValueWithoutNotify(Mathf.Clamp(roofTilt, tiltSlider.minValue, tiltSlider.maxValue));
        oppTiltSlider.SetValueWithoutNotify(Mathf.Clamp(oppositeRoofTilt, oppTiltSlider.minValue, oppTiltSlider.maxValue));
        ridgeHeightSlider.SetValueWithoutNotify(Mathf.Clamp(ridgeHeight, ridgeHeightSlider.minValue, ridgeHeightSlider.maxValue));
        slopeLengthSlider.SetValueWithoutNotify(Mathf.Clamp(roofSlopeLength, slopeLengthSlider.minValue, slopeLengthSlider.maxValue));
        effSlider.SetValueWithoutNotify(Mathf.Clamp(panelEfficiency, effSlider.minValue, effSlider.maxValue));
        prSlider.SetValueWithoutNotify(Mathf.Clamp(performanceRatio, prSlider.minValue, prSlider.maxValue));
        albedoSlider.SetValueWithoutNotify(Mathf.Clamp(groundAlbedo, albedoSlider.minValue, albedoSlider.maxValue));
        transSlider.SetValueWithoutNotify(Mathf.Clamp(atmosphericTransmittance, transSlider.minValue, transSlider.maxValue));
        isSyncingSliders = false;

        UpdateControlSliderLabels();
    }

    private void UpdateControlSliderLabels()
    {
        if (hourVal != null) hourVal.text = FormatHour(hourOfDay);
        if (dayVal != null) dayVal.text = $"{dayOfYear}";
        if (latVal != null) latVal.text = $"{latitude:F1}°";
        if (lngVal != null) lngVal.text = $"{longitude:F1}°";
        if (azimuthVal != null) azimuthVal.text = $"{roofAzimuth:F0}°";
        if (tiltVal != null) tiltVal.text = $"{roofTilt:F0}°";
        if (oppTiltVal != null) oppTiltVal.text = $"{oppositeRoofTilt:F0}°";
        if (ridgeHeightVal != null) ridgeHeightVal.text = $"{ridgeHeight:F1}m";
        if (slopeLengthVal != null) slopeLengthVal.text = $"{roofSlopeLength:F1}m";
        if (effVal != null) effVal.text = $"{panelEfficiency * 100f:F1}%";
        if (prVal != null) prVal.text = $"{performanceRatio:F2}";
        if (albedoVal != null) albedoVal.text = $"{groundAlbedo:F2}";
        if (transVal != null) transVal.text = $"{atmosphericTransmittance:F2}";
    }

    private void RefreshPowerGraph()
    {
        if (powerCurveGraphic == null) return;

        Canvas.ForceUpdateCanvases();

        float startHour = Mathf.Clamp(hourOfDay, 0f, 24f);
        float sunsetHour = FindSunsetHourAfter(startHour);

        const int sampleCount = 48;
        List<Vector2> rawSamples = new List<Vector2>(sampleCount + 1);
        float maxKw = 0.01f;
        float energyKwh = 0f;

        float span = Mathf.Max(0.01f, sunsetHour - startHour);
        float dt = span / sampleCount;

        for (int i = 0; i <= sampleCount; i++)
        {
            float t = (float)i / sampleCount;
            float sampleHour = startHour + span * t;
            EvaluateSolarAtHour(
                sampleHour,
                out float altDeg,
                out _,
                out _,
                out _,
                out float priKw,
                out float oppKw
            );

            float totalKw = altDeg > 0f ? Mathf.Max(0f, priKw + oppKw) : 0f;
            rawSamples.Add(new Vector2(t, totalKw));

            if (totalKw > maxKw)
            {
                maxKw = totalKw;
            }

            if (i < sampleCount)
            {
                energyKwh += totalKw * dt;
            }
        }

        List<Vector2> normalized = new List<Vector2>(rawSamples.Count);
        for (int i = 0; i < rawSamples.Count; i++)
        {
            normalized.Add(new Vector2(rawSamples[i].x, Mathf.Clamp01(rawSamples[i].y / maxKw)));
        }

        powerCurveGraphic.SetPoints(normalized, new Color(0.20f, 0.90f, 1.00f, 1.00f), 4f);

        if (nowMarkerRect != null)
        {
            nowMarkerRect.anchorMin = new Vector2(0f, 0f);
            nowMarkerRect.anchorMax = new Vector2(0f, 1f);
            nowMarkerRect.anchoredPosition = Vector2.zero;
        }

        if (graphPeakLabel != null)
            graphPeakLabel.text = $"{maxKw:F2} kW";

        if (graphStartHourLabel != null)
            graphStartHourLabel.text = $"Start: {FormatHour(startHour)}";

        if (graphSunsetLabel != null)
            graphSunsetLabel.text = sunsetHour < 23.99f ? $"Sunset: {FormatHour(sunsetHour)}" : "Sunset: >24:00";

        if (graphSummaryLabel != null)
            graphSummaryLabel.text = $"Est. Energy ({FormatHour(startHour)}–{FormatHour(sunsetHour)}): {energyKwh:F2} kWh";
    }

    private float FindSunsetHourAfter(float fromHour)
    {
        const float step = 0.25f;
        float prevHour = fromHour;
        EvaluateSolarAtHour(prevHour, out float prevAlt, out _, out _, out _, out _, out _);

        if (prevAlt <= 0f)
        {
            return fromHour;
        }

        for (float h = fromHour + step; h <= 24f; h += step)
        {
            EvaluateSolarAtHour(h, out float alt, out _, out _, out _, out _, out _);
            if (alt <= 0f)
            {
                float frac = prevAlt / Mathf.Max(0.0001f, prevAlt - alt);
                return Mathf.Clamp(prevHour + step * Mathf.Clamp01(frac), fromHour, 24f);
            }
            prevHour = h;
            prevAlt = alt;
        }

        return 24f;
    }

    private void EvaluateSolarAtHour(
        float evalHour,
        out float outSunAltitudeDeg,
        out float outSunAzimuthDeg,
        out float outPrimaryIrradiance,
        out float outOppositeIrradiance,
        out float outPrimaryKw,
        out float outOppositeKw)
    {
        double dayAngleRad = (2.0 * Math.PI / 365.25) * (dayOfYear - 1 + evalHour / 24.0);

        double distanceCorrection = 1.000110
            + 0.034221 * Math.Cos(dayAngleRad)
            + 0.001280 * Math.Sin(dayAngleRad)
            + 0.000719 * Math.Cos(2.0 * dayAngleRad)
            + 0.000077 * Math.Sin(2.0 * dayAngleRad);

        double solarConstantCorrected = SolarConstantWm2 * distanceCorrection;

        float time = Mathf.Deg2Rad * (360f / 365.25f) * (90f - dayOfYear + evalHour / 24f);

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

        float solarHourAngle = (evalHour - 12f) * 15f + longitude + timeCorrection;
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
        outSunAltitudeDeg = 90f - zenithDeg;

        float sinZenith = Mathf.Sin(zenithRad);
        float cosAzimuth = sinZenith > 0.0001f
            ? (Mathf.Sin(decRad) - Mathf.Sin(latRad) * cosZenith) / (Mathf.Cos(latRad) * sinZenith)
            : 0f;
        cosAzimuth = Mathf.Clamp(cosAzimuth, -1f, 1f);

        outSunAzimuthDeg = Mathf.Rad2Deg * Mathf.Acos(cosAzimuth);
        if (solarHourAngle > 0f)
        {
            outSunAzimuthDeg = 360f - outSunAzimuthDeg;
        }

        float altRad = Mathf.Deg2Rad * outSunAltitudeDeg;
        float sunAzRad = Mathf.Deg2Rad * outSunAzimuthDeg;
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

        float oppAzimuth = (roofAzimuth + 180f) % 360f;
        float oppTiltRad = Mathf.Deg2Rad * oppositeRoofTilt;
        float oppAzRad = Mathf.Deg2Rad * oppAzimuth;
        Vector3 oppositeNormal = new Vector3(
            Mathf.Sin(oppTiltRad) * Mathf.Sin(oppAzRad),
            Mathf.Cos(oppTiltRad),
            Mathf.Sin(oppTiltRad) * Mathf.Cos(oppAzRad)
        ).normalized;

        float dotSunRoof = Vector3.Dot(sunDir, roofNormal);
        float dotSunOpposite = Vector3.Dot(sunDir, oppositeNormal);

        double diffuseViewFactorPrimary = (1.0 + Math.Cos(tiltRad)) * 0.5;
        double groundViewFactorPrimary = (1.0 - Math.Cos(tiltRad)) * 0.5;
        double diffuseViewFactorOpposite = (1.0 + Math.Cos(oppTiltRad)) * 0.5;
        double groundViewFactorOpposite = (1.0 - Math.Cos(oppTiltRad)) * 0.5;

        if (outSunAltitudeDeg <= 0f)
        {
            outPrimaryIrradiance = 0f;
            outOppositeIrradiance = 0f;
        }
        else
        {
            double gExtHorizontal = solarConstantCorrected * Math.Max(0.0, Math.Cos(zenithRad));
            double airMass = 1.0 / (Math.Cos(zenithRad) + 0.50572 * Math.Pow(96.07995 - zenithDeg, -1.6364));
            airMass = Math.Max(1.0, Math.Min(airMass, 40.0));

            double tau = Math.Clamp(atmosphericTransmittance, 0.1f, 0.95f);
            double directNormalIrradiance = solarConstantCorrected * Math.Pow(tau, airMass);
            double directHorizontal = directNormalIrradiance * Math.Cos(zenithRad);

            double diffuseHorizontal = (0.271 - 0.294 * tau) * gExtHorizontal;
            diffuseHorizontal = Math.Max(0.0, diffuseHorizontal);
            double globalHorizontal = directHorizontal + diffuseHorizontal;

            double cosIncidencePrimary = Math.Max(0.0, dotSunRoof);
            outPrimaryIrradiance = (float)(
                directNormalIrradiance * cosIncidencePrimary +
                diffuseHorizontal * diffuseViewFactorPrimary +
                globalHorizontal * groundAlbedo * groundViewFactorPrimary
            );

            double cosIncidenceOpposite = Math.Max(0.0, dotSunOpposite);
            outOppositeIrradiance = (float)(
                directNormalIrradiance * cosIncidenceOpposite +
                diffuseHorizontal * diffuseViewFactorOpposite +
                globalHorizontal * groundAlbedo * groundViewFactorOpposite
            );
        }

        double systemFactor = roofAreaSquareMeters * panelEfficiency * performanceRatio;
        outPrimaryKw = (float)(outPrimaryIrradiance * systemFactor) / 1000f;
        outOppositeKw = (float)(outOppositeIrradiance * systemFactor) / 1000f;
    }

    private void OnRoofAreaInputChanged(string rawText)
    {
        if (float.TryParse(rawText, out float parsedArea) && parsedArea >= 0.1f)
        {
            roofAreaSquareMeters = parsedArea;
            RecalculateAll(logResult: logChangesToConsole, syncInputField: false);
        }
        else if (roofAreaInputField != null)
        {
            roofAreaInputField.text = roofAreaSquareMeters.ToString("0.##");
        }
    }

    private void RefreshUI(bool syncInputField)
    {
        if (syncInputField && roofAreaInputField != null && !roofAreaInputField.isFocused)
        {
            roofAreaInputField.text = roofAreaSquareMeters.ToString("0.##");
        }

        SyncSlidersFromFields();

        if (readoutText != null)
        {
            string activePanelName = (nigerianTopPanels != null && selectedPanelIndex >= 0 && selectedPanelIndex < nigerianTopPanels.Length)
                ? nigerianTopPanels[selectedPanelIndex].brandAndModel
                : "Custom";

            readoutText.text =
                $"Active Panel: {activePanelName} ({panelEfficiency * 100f:F1}% eff.)\n" +
                $"Day: {dayOfYear}  |  Hour: {FormatHour(hourOfDay)}\n" +
                $"Sun Alt: {sunAltitudeDeg:F1}°  |  Sun Az: {sunAzimuthDeg:F1}°\n" +
                $"--- Primary Side (Az {roofAzimuth:F0}°, Tilt {roofTilt:F0}°) ---\n" +
                $"Incidence: {angleOfIncidenceDeg:F1}°  |  Irradiance: {roofIrradianceWm2:F1} W/m²\n" +
                $"Power ({roofAreaSquareMeters:F1} m²): {estimatedPowerWatts:F0} W ({estimatedPowerKilowatts:F2} kW)\n" +
                $"--- Opposite Side (Az {oppositeAzimuthDeg:F0}°, Tilt {oppositeRoofTilt:F0}°) ---\n" +
                $"Incidence: {oppositeAngleOfIncidenceDeg:F1}°  |  Irradiance: {oppositeIrradianceWm2:F1} W/m²\n" +
                $"Power ({roofAreaSquareMeters:F1} m²): {oppositePowerWatts:F0} W ({oppositePowerKilowatts:F2} kW)";
        }

        RefreshPowerGraph();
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
               !Mathf.Approximately(roofSlopeLength, lastSlopeLen) ||
               !Mathf.Approximately(ridgeHeight, lastRidgeY) ||
               !Mathf.Approximately(roofAreaSquareMeters, lastArea) ||
               !Mathf.Approximately(panelEfficiency, lastEff) ||
               !Mathf.Approximately(performanceRatio, lastPr) ||
               !Mathf.Approximately(groundAlbedo, lastAlbedo) ||
               !Mathf.Approximately(atmosphericTransmittance, lastTrans) ||
               alignToSunIncidence != lastAlignMode ||
               joinAtTopRidge != lastJoinRidge;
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
        hasCachedState = true;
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

        oppositeAzimuthDeg = (roofAzimuth + 180f) % 360f;
        float oppTiltRad = Mathf.Deg2Rad * oppositeRoofTilt;
        float oppAzRad = Mathf.Deg2Rad * oppositeAzimuthDeg;
        Vector3 oppositeNormal = new Vector3(
            Mathf.Sin(oppTiltRad) * Mathf.Sin(oppAzRad),
            Mathf.Cos(oppTiltRad),
            Mathf.Sin(oppTiltRad) * Mathf.Cos(oppAzRad)
        ).normalized;

        float dotSunRoof = Vector3.Dot(sunDir, roofNormal);
        angleOfIncidenceDeg = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp01(dotSunRoof));

        float dotSunOpposite = Vector3.Dot(sunDir, oppositeNormal);
        oppositeAngleOfIncidenceDeg = Mathf.Rad2Deg * Mathf.Acos(Mathf.Clamp01(dotSunOpposite));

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

        double systemFactor = roofAreaSquareMeters * panelEfficiency * performanceRatio;
        estimatedPowerWatts = (float)(roofIrradianceWm2 * systemFactor);
        estimatedPowerKilowatts = estimatedPowerWatts / 1000f;

        oppositePowerWatts = (float)(oppositeIrradianceWm2 * systemFactor);
        oppositePowerKilowatts = oppositePowerWatts / 1000f;

        Quaternion primaryYaw = Quaternion.Euler(0f, roofAzimuth, 0f);
        Quaternion primaryPitch = Quaternion.Euler(roofTilt, 0f, 0f);
        targetRoofRotation = primaryYaw * primaryPitch;

        Quaternion oppositeYaw = Quaternion.Euler(0f, oppositeAzimuthDeg, 0f);
        Quaternion oppositePitch = Quaternion.Euler(oppositeRoofTilt, 0f, 0f);
        targetOppositeRoofRotation = oppositeYaw * oppositePitch;

        if (alignToSunIncidence)
        {
            targetRoofRotation *= Quaternion.Euler(angleOfIncidenceDeg, 0f, 0f);
            targetOppositeRoofRotation *= Quaternion.Euler(oppositeAngleOfIncidenceDeg, 0f, 0f);
        }

        if (joinAtTopRidge)
        {
            Vector3 ridgePoint = new Vector3(0f, ridgeHeight, 0f);
            targetRoofPosition = ComputeCenterFromTopRidge(ridgePoint, roofAzimuth, roofTilt, roofSlopeLength);
            targetOppositeRoofPosition = ComputeCenterFromTopRidge(
                ridgePoint,
                oppositeAzimuthDeg,
                oppositeRoofTilt,
                roofSlopeLength
            );
        }
        else
        {
            targetRoofPosition = Vector3.zero;
            targetOppositeRoofPosition = Vector3.zero;
        }

        if (sunDir.sqrMagnitude > 0.0001f)
        {
            targetSunRotation = Quaternion.LookRotation(-sunDir, Vector3.up);
        }

        CacheInputs();
        RefreshUI(syncInputField);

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
}