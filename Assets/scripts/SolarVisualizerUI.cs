using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SolarVisualizerUI
{
    private readonly RoofSolarPowerVisualizer owner;

    private Text readoutText;
    private InputField roofAreaInputField;
    private Image[] panelRowBackgrounds;

    private PowerCurveGraphic powerCurveGraphic;
    private Text graphPeakLabel;
    private Text graphStartHourLabel;
    private Text graphSunsetLabel;
    private Text graphSummaryLabel;
    private RectTransform nowMarkerRect;

    private Slider hourSlider;
    private Slider daySlider;
    private Slider latSlider;
    private Slider lngSlider;
    private Slider azimuthSlider;
    private Slider tiltSlider;
    private Slider oppTiltSlider;
    private Slider ridgeHeightSlider;
    private Slider slopeLengthSlider;
    private Slider effSlider;
    private Slider prSlider;
    private Slider albedoSlider;
    private Slider transSlider;

    private Text hourVal;
    private Text dayVal;
    private Text latVal;
    private Text lngVal;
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

    public SolarVisualizerUI(RoofSolarPowerVisualizer owner, Text existingReadout = null, InputField existingAreaInput = null)
    {
        this.owner = owner;
        this.readoutText = existingReadout;
        this.roofAreaInputField = existingAreaInput;
    }

    public void Build()
    {
        EnsureEventSystem();
        Font uiFont = ResolveUIFont();
        Transform canvasTransform = EnsureCanvas();

        BuildLeftPanel(canvasTransform, uiFont);
        BuildRightGraphCard(canvasTransform, uiFont);
        BuildRightScrollControls(canvasTransform, uiFont);
        SyncSlidersFromOwner();
    }

    public void UpdatePanelHighlight(int selectedIndex)
    {
        if (panelRowBackgrounds == null) return;

        Color normalRow = new Color(0.14f, 0.18f, 0.25f, 0.95f);
        Color selectedRow = new Color(0.16f, 0.45f, 0.72f, 1.0f);

        for (int i = 0; i < panelRowBackgrounds.Length; i++)
        {
            if (panelRowBackgrounds[i] != null)
            {
                panelRowBackgrounds[i].color = (i == selectedIndex) ? selectedRow : normalRow;
            }
        }
    }

    public void Refresh(SolarSimulationInputs inputs, SolarEvaluationResult result, bool syncInputField)
    {
        if (syncInputField && roofAreaInputField != null && !roofAreaInputField.isFocused)
        {
            roofAreaInputField.text = inputs.roofAreaSquareMeters.ToString("0.##");
        }

        UpdatePanelHighlight(owner.selectedPanelIndex);
        SyncSlidersFromOwner();

        if (readoutText != null)
        {
            SolarPanelPreset[] presets = owner.nigerianTopPanels;
            int idx = owner.selectedPanelIndex;
            string activePanelName = (presets != null && idx >= 0 && idx < presets.Length)
                ? presets[idx].brandAndModel
                : "Custom";

            readoutText.text =
                $"Active Panel: {activePanelName} ({inputs.panelEfficiency * 100f:F1}% eff.)\n" +
                $"Day: {inputs.dayOfYear}  |  Hour: {SolarIrradianceCalculator.FormatHour(inputs.hourOfDay)}\n" +
                $"Sun Alt: {result.sunAltitudeDeg:F1}°  |  Sun Az: {result.sunAzimuthDeg:F1}°\n" +
                $"--- Primary Side (Az {inputs.roofAzimuth:F0}°, Tilt {inputs.roofTilt:F0}°) ---\n" +
                $"Incidence: {result.angleOfIncidenceDeg:F1}°  |  Irradiance: {result.roofIrradianceWm2:F1} W/m²\n" +
                $"Power ({inputs.roofAreaSquareMeters:F1} m²): {result.estimatedPowerWatts:F0} W ({result.estimatedPowerKilowatts:F2} kW)\n" +
                $"--- Opposite Side (Az {result.oppositeAzimuthDeg:F0}°, Tilt {inputs.oppositeRoofTilt:F0}°) ---\n" +
                $"Incidence: {result.oppositeAngleOfIncidenceDeg:F1}°  |  Irradiance: {result.oppositeIrradianceWm2:F1} W/m²\n" +
                $"Power ({inputs.roofAreaSquareMeters:F1} m²): {result.oppositePowerWatts:F0} W ({result.oppositePowerKilowatts:F2} kW)";
        }

        RefreshPowerGraph(inputs);
    }

    public void RefreshPowerGraph(SolarSimulationInputs inputs)
    {
        if (powerCurveGraphic == null) return;

        Canvas.ForceUpdateCanvases();

        float startHour = Mathf.Clamp(inputs.hourOfDay, 0f, 24f);
        float sunsetHour = SolarIrradianceCalculator.FindSunsetHourAfter(inputs, startHour);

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
            SolarEvaluationResult sample = SolarIrradianceCalculator.EvaluateAtHour(inputs, sampleHour);

            float totalKw = sample.sunAltitudeDeg > 0f
                ? Mathf.Max(0f, sample.estimatedPowerKilowatts + sample.oppositePowerKilowatts)
                : 0f;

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
            graphStartHourLabel.text = $"Start: {SolarIrradianceCalculator.FormatHour(startHour)}";

        if (graphSunsetLabel != null)
            graphSunsetLabel.text = sunsetHour < 23.99f
                ? $"Sunset: {SolarIrradianceCalculator.FormatHour(sunsetHour)}"
                : "Sunset: >24:00";

        if (graphSummaryLabel != null)
            graphSummaryLabel.text =
                $"Est. Energy ({SolarIrradianceCalculator.FormatHour(startHour)}–{SolarIrradianceCalculator.FormatHour(sunsetHour)}): {energyKwh:F2} kWh";
    }

    private static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;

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

    private static Font ResolveUIFont()
    {
        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return builtin != null ? builtin : Font.CreateDynamicFontFromOSFont("Arial", 14);
    }

    private static Transform EnsureCanvas()
    {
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
        return canvasObj.transform;
    }

    private void BuildLeftPanel(Transform canvasTransform, Font uiFont)
    {
        if (readoutText != null && roofAreaInputField != null) return;

        GameObject panelObj = CreateUIObject("SolarPanel", canvasTransform, typeof(Image));
        panelObj.GetComponent<Image>().color = new Color(0.08f, 0.10f, 0.14f, 0.88f);
        RectTransform panelRect = panelObj.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(16f, -16f);
        panelRect.sizeDelta = new Vector2(430f, 545f);

        Text areaLabel = CreateText("AreaLabel", panelObj.transform, uiFont, 14, Color.white, "Roof Area (m²):");
        RectTransform labelRect = areaLabel.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(0f, 1f);
        labelRect.pivot = new Vector2(0f, 1f);
        labelRect.anchoredPosition = new Vector2(14f, -14f);
        labelRect.sizeDelta = new Vector2(120f, 26f);

        GameObject inputObj = CreateUIObject("RoofAreaInput", panelObj.transform, typeof(Image));
        inputObj.GetComponent<Image>().color = Color.white;
        RectTransform inputRect = inputObj.GetComponent<RectTransform>();
        inputRect.anchorMin = new Vector2(0f, 1f);
        inputRect.anchorMax = new Vector2(0f, 1f);
        inputRect.pivot = new Vector2(0f, 1f);
        inputRect.anchoredPosition = new Vector2(138f, -14f);
        inputRect.sizeDelta = new Vector2(110f, 26f);

        Text inputTextComp = CreateText("Text", inputObj.transform, uiFont, 14, Color.black, "");
        inputTextComp.supportRichText = false;
        Stretch(inputTextComp.GetComponent<RectTransform>(), new Vector2(6f, 2f), new Vector2(-6f, -2f));

        roofAreaInputField = inputObj.AddComponent<InputField>();
        roofAreaInputField.textComponent = inputTextComp;
        roofAreaInputField.contentType = InputField.ContentType.DecimalNumber;
        roofAreaInputField.text = owner.roofAreaSquareMeters.ToString("0.##");
        roofAreaInputField.onEndEdit.AddListener(OnRoofAreaInputChanged);

        Text headerText = CreateText(
            "PanelTableHeader", panelObj.transform, uiFont, 13,
            new Color(0.75f, 0.88f, 1f), "Select Solar Panel (Top 5 in Nigeria)   |   Efficiency", FontStyle.Bold
        );
        RectTransform headerRect = headerText.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(0f, 1f);
        headerRect.pivot = new Vector2(0f, 1f);
        headerRect.anchoredPosition = new Vector2(14f, -48f);
        headerRect.sizeDelta = new Vector2(402f, 22f);

        SolarPanelPreset[] presets = owner.nigerianTopPanels;
        int count = presets != null ? presets.Length : 0;
        panelRowBackgrounds = new Image[count];
        float rowStartY = -72f;
        float rowHeight = 28f;
        float rowSpacing = 31f;

        for (int i = 0; i < count; i++)
        {
            int capturedIndex = i;
            SolarPanelPreset preset = presets[i];

            GameObject rowObj = CreateUIObject($"PanelRow_{i}", panelObj.transform, typeof(Image));
            Image rowBg = rowObj.GetComponent<Image>();
            panelRowBackgrounds[i] = rowBg;

            Button rowBtn = rowObj.AddComponent<Button>();
            rowBtn.targetGraphic = rowBg;
            rowBtn.onClick.AddListener(() => owner.SelectPanelPreset(capturedIndex));

            RectTransform rowRect = rowObj.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(0f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(14f, rowStartY - i * rowSpacing);
            rowRect.sizeDelta = new Vector2(402f, rowHeight);

            Text rowText = CreateText(
                "RowText", rowObj.transform, uiFont, 12, Color.white,
                $"  {preset.brandAndModel}   —   {preset.notes}"
            );
            rowText.alignment = TextAnchor.MiddleLeft;
            Stretch(rowText.GetComponent<RectTransform>(), new Vector2(6f, 0f), new Vector2(-6f, 0f));
        }

        UpdatePanelHighlight(owner.selectedPanelIndex);

        float readoutTopY = rowStartY - count * rowSpacing - 8f;
        readoutText = CreateText("ReadoutText", panelObj.transform, uiFont, 13, new Color(0.92f, 0.96f, 1f), "");
        readoutText.lineSpacing = 1.2f;
        RectTransform textRect = readoutText.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 1f);
        textRect.anchorMax = new Vector2(0f, 1f);
        textRect.pivot = new Vector2(0f, 1f);
        textRect.anchoredPosition = new Vector2(14f, readoutTopY);
        textRect.sizeDelta = new Vector2(402f, 300f);
    }

    private void BuildRightGraphCard(Transform canvasTransform, Font uiFont)
    {
        if (powerCurveGraphic != null) return;

        GameObject cardObj = CreateUIObject("RightPowerGraphCard", canvasTransform, typeof(Image));
        cardObj.GetComponent<Image>().color = new Color(0.08f, 0.10f, 0.14f, 0.90f);
        RectTransform cardRect = cardObj.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(1f, 1f);
        cardRect.anchorMax = new Vector2(1f, 1f);
        cardRect.pivot = new Vector2(1f, 1f);
        cardRect.anchoredPosition = new Vector2(-16f, -16f);
        cardRect.sizeDelta = new Vector2(430f, 290f);

        Text titleText = CreateText(
            "GraphTitle", cardObj.transform, uiFont, 13,
            new Color(0.75f, 0.88f, 1f), "Total Roof Power Until Sunset (kW)", FontStyle.Bold
        );
        RectTransform titleRect = titleText.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.anchoredPosition = new Vector2(14f, -12f);
        titleRect.sizeDelta = new Vector2(-28f, 22f);

        graphPeakLabel = CreateText("PeakLabel", cardObj.transform, uiFont, 11, new Color(0.85f, 0.92f, 1f), "0.00 kW");
        graphPeakLabel.alignment = TextAnchor.UpperRight;
        RectTransform peakRect = graphPeakLabel.GetComponent<RectTransform>();
        peakRect.anchorMin = new Vector2(0f, 1f);
        peakRect.anchorMax = new Vector2(0f, 1f);
        peakRect.pivot = new Vector2(0f, 1f);
        peakRect.anchoredPosition = new Vector2(10f, -38f);
        peakRect.sizeDelta = new Vector2(56f, 20f);

        GameObject plotBgObj = CreateUIObject("PlotArea", cardObj.transform, typeof(Image));
        plotBgObj.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.95f);
        Stretch(plotBgObj.GetComponent<RectTransform>(), new Vector2(70f, 54f), new Vector2(-16f, -40f));

        GameObject markerObj = CreateUIObject("StartHourMarker", plotBgObj.transform, typeof(Image));
        markerObj.GetComponent<Image>().color = new Color(1f, 0.78f, 0.2f, 0.35f);
        nowMarkerRect = markerObj.GetComponent<RectTransform>();
        nowMarkerRect.anchorMin = new Vector2(0f, 0f);
        nowMarkerRect.anchorMax = new Vector2(0f, 1f);
        nowMarkerRect.pivot = new Vector2(0.5f, 0.5f);
        nowMarkerRect.sizeDelta = new Vector2(1f, 0f);

        GameObject curveObj = CreateUIObject("PowerCurve", plotBgObj.transform, typeof(PowerCurveGraphic));
        powerCurveGraphic = curveObj.GetComponent<PowerCurveGraphic>();
        Stretch(curveObj.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

        graphStartHourLabel = CreateText("StartHourLabel", cardObj.transform, uiFont, 11, new Color(0.85f, 0.92f, 1f), "");
        RectTransform startRect = graphStartHourLabel.GetComponent<RectTransform>();
        startRect.anchorMin = Vector2.zero;
        startRect.anchorMax = Vector2.zero;
        startRect.pivot = Vector2.zero;
        startRect.anchoredPosition = new Vector2(70f, 30f);
        startRect.sizeDelta = new Vector2(120f, 18f);

        graphSunsetLabel = CreateText("SunsetLabel", cardObj.transform, uiFont, 11, new Color(0.85f, 0.92f, 1f), "");
        graphSunsetLabel.alignment = TextAnchor.UpperRight;
        RectTransform sunsetRect = graphSunsetLabel.GetComponent<RectTransform>();
        sunsetRect.anchorMin = new Vector2(1f, 0f);
        sunsetRect.anchorMax = new Vector2(1f, 0f);
        sunsetRect.pivot = new Vector2(1f, 0f);
        sunsetRect.anchoredPosition = new Vector2(-16f, 30f);
        sunsetRect.sizeDelta = new Vector2(140f, 18f);

        graphSummaryLabel = CreateText("GraphSummary", cardObj.transform, uiFont, 12, Color.white, "");
        RectTransform sumRect = graphSummaryLabel.GetComponent<RectTransform>();
        sumRect.anchorMin = Vector2.zero;
        sumRect.anchorMax = new Vector2(1f, 0f);
        sumRect.pivot = Vector2.zero;
        sumRect.anchoredPosition = new Vector2(14f, 8f);
        sumRect.sizeDelta = new Vector2(-28f, 20f);
    }

    private void BuildRightScrollControls(Transform canvasTransform, Font uiFont)
    {
        if (azimuthSlider != null) return;

        GameObject cardObj = CreateUIObject("RightControlsScrollCard", canvasTransform, typeof(Image));
        cardObj.GetComponent<Image>().color = new Color(0.08f, 0.10f, 0.14f, 0.90f);
        RectTransform cardRect = cardObj.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(1f, 1f);
        cardRect.anchorMax = new Vector2(1f, 1f);
        cardRect.pivot = new Vector2(1f, 1f);
        cardRect.anchoredPosition = new Vector2(-16f, -314f);
        cardRect.sizeDelta = new Vector2(430f, 240f);

        Text headerText = CreateText(
            "ControlsHeader", cardObj.transform, uiFont, 12,
            new Color(0.75f, 0.88f, 1f), "Simulation & Roof Controls (Scroll)", FontStyle.Bold
        );
        RectTransform headerRect = headerText.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0f, 1f);
        headerRect.anchoredPosition = new Vector2(14f, -10f);
        headerRect.sizeDelta = new Vector2(-28f, 18f);

        GameObject viewportObj = CreateUIObject("Viewport", cardObj.transform, typeof(Image), typeof(Mask));
        viewportObj.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.65f);
        viewportObj.GetComponent<Mask>().showMaskGraphic = false;
        RectTransform vpRect = viewportObj.GetComponent<RectTransform>();
        Stretch(vpRect, new Vector2(10f, 10f), new Vector2(-10f, -32f));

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

        hourSlider = CreateControlRow(contentObj.transform, uiFont, "Hour", NextY(), rowHeight, 0f, 24f, false,
            v => { owner.hourOfDay = Mathf.Round(v * 4f) * 0.25f; OnControlSliderChanged(); }, out hourVal);

        daySlider = CreateControlRow(contentObj.transform, uiFont, "Day", NextY(), rowHeight, 1f, 365f, true,
            v => { owner.dayOfYear = Mathf.RoundToInt(v); OnControlSliderChanged(); }, out dayVal);

        latSlider = CreateControlRow(contentObj.transform, uiFont, "Latitude", NextY(), rowHeight, -90f, 90f, false,
            v => { owner.latitude = v; OnControlSliderChanged(); }, out latVal);

        lngSlider = CreateControlRow(contentObj.transform, uiFont, "Longitude", NextY(), rowHeight, -180f, 180f, false,
            v => { owner.longitude = v; OnControlSliderChanged(); }, out lngVal);

        azimuthSlider = CreateControlRow(contentObj.transform, uiFont, "Azimuth", NextY(), rowHeight, 0f, 360f, false,
            v => { owner.roofAzimuth = v; OnControlSliderChanged(); }, out azimuthVal);

        tiltSlider = CreateControlRow(contentObj.transform, uiFont, "Roof Tilt", NextY(), rowHeight, 0f, 90f, false,
            v => { owner.roofTilt = v; OnControlSliderChanged(); }, out tiltVal);

        oppTiltSlider = CreateControlRow(contentObj.transform, uiFont, "Opp. Tilt", NextY(), rowHeight, 0f, 90f, false,
            v => { owner.oppositeRoofTilt = v; OnControlSliderChanged(); }, out oppTiltVal);

        ridgeHeightSlider = CreateControlRow(contentObj.transform, uiFont, "Ridge Y", NextY(), rowHeight, -5f, 10f, false,
            v => { owner.ridgeHeight = v; OnControlSliderChanged(); }, out ridgeHeightVal);

        slopeLengthSlider = CreateControlRow(contentObj.transform, uiFont, "Slope Len", NextY(), rowHeight, 0.5f, 15f, false,
            v => { owner.roofSlopeLength = v; OnControlSliderChanged(); }, out slopeLengthVal);

        effSlider = CreateControlRow(contentObj.transform, uiFont, "Efficiency", NextY(), rowHeight, 0.05f, 0.45f, false,
            v => { owner.panelEfficiency = v; OnControlSliderChanged(); }, out effVal);

        prSlider = CreateControlRow(contentObj.transform, uiFont, "Perf. Ratio", NextY(), rowHeight, 0.30f, 1.00f, false,
            v => { owner.performanceRatio = v; OnControlSliderChanged(); }, out prVal);

        albedoSlider = CreateControlRow(contentObj.transform, uiFont, "Albedo", NextY(), rowHeight, 0f, 0.90f, false,
            v => { owner.groundAlbedo = v; OnControlSliderChanged(); }, out albedoVal);

        transSlider = CreateControlRow(contentObj.transform, uiFont, "Transmitt.", NextY(), rowHeight, 0.30f, 0.95f, false,
            v => { owner.atmosphericTransmittance = v; OnControlSliderChanged(); }, out transVal);
    }

    private Slider CreateControlRow(
        Transform parent, Font uiFont, string label, float topY, float rowHeight,
        float minVal, float maxVal, bool wholeNumbers, UnityAction<float> onValueChanged, out Text valueText)
    {
        GameObject rowObj = new GameObject($"Row_{label}", typeof(RectTransform));
        rowObj.transform.SetParent(parent, false);
        RectTransform rowRect = rowObj.GetComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0f, 1f);
        rowRect.anchorMax = new Vector2(1f, 1f);
        rowRect.pivot = new Vector2(0f, 1f);
        rowRect.anchoredPosition = new Vector2(6f, topY);
        rowRect.sizeDelta = new Vector2(-12f, rowHeight);

        Text lbl = CreateText("Label", rowObj.transform, uiFont, 11, Color.white, label);
        lbl.alignment = TextAnchor.MiddleLeft;
        RectTransform lblRect = lbl.GetComponent<RectTransform>();
        lblRect.anchorMin = Vector2.zero;
        lblRect.anchorMax = new Vector2(0f, 1f);
        lblRect.pivot = new Vector2(0f, 0.5f);
        lblRect.anchoredPosition = Vector2.zero;
        lblRect.sizeDelta = new Vector2(74f, 0f);

        GameObject sliderObj = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        sliderObj.transform.SetParent(rowObj.transform, false);
        RectTransform sliderRect = sliderObj.GetComponent<RectTransform>();
        sliderRect.anchorMin = Vector2.zero;
        sliderRect.anchorMax = Vector2.one;
        sliderRect.pivot = new Vector2(0f, 0.5f);
        sliderRect.offsetMin = new Vector2(78f, 3f);
        sliderRect.offsetMax = new Vector2(-62f, -3f);

        GameObject bgObj = CreateUIObject("Background", sliderObj.transform, typeof(Image));
        bgObj.GetComponent<Image>().color = new Color(0.20f, 0.25f, 0.34f, 1f);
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

        GameObject fillObj = CreateUIObject("Fill", fillAreaObj.transform, typeof(Image));
        fillObj.GetComponent<Image>().color = new Color(0.20f, 0.80f, 1.00f, 1f);
        Stretch(fillObj.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

        GameObject handleAreaObj = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleAreaObj.transform.SetParent(sliderObj.transform, false);
        Stretch(handleAreaObj.GetComponent<RectTransform>(), new Vector2(5f, 0f), new Vector2(-5f, 0f));

        GameObject handleObj = CreateUIObject("Handle", handleAreaObj.transform, typeof(Image));
        Image handleImg = handleObj.GetComponent<Image>();
        handleImg.color = Color.white;
        handleObj.GetComponent<RectTransform>().sizeDelta = new Vector2(10f, 16f);

        Slider slider = sliderObj.GetComponent<Slider>();
        slider.targetGraphic = handleImg;
        slider.fillRect = fillObj.GetComponent<RectTransform>();
        slider.handleRect = handleObj.GetComponent<RectTransform>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.wholeNumbers = wholeNumbers;
        slider.onValueChanged.AddListener(onValueChanged);

        valueText = CreateText("Value", rowObj.transform, uiFont, 11, new Color(0.85f, 0.92f, 1f), "");
        valueText.alignment = TextAnchor.MiddleRight;
        RectTransform valRect = valueText.GetComponent<RectTransform>();
        valRect.anchorMin = new Vector2(1f, 0f);
        valRect.anchorMax = Vector2.one;
        valRect.pivot = new Vector2(1f, 0.5f);
        valRect.anchoredPosition = Vector2.zero;
        valRect.sizeDelta = new Vector2(56f, 0f);

        return slider;
    }

    private void OnControlSliderChanged()
    {
        if (isSyncingSliders) return;
        UpdateControlSliderLabels();
        owner.RecalculateAll(logResult: owner.logChangesToConsole, syncInputField: false);
    }

    private void SyncSlidersFromOwner()
    {
        if (azimuthSlider == null) return;

        isSyncingSliders = true;
        hourSlider.SetValueWithoutNotify(Mathf.Clamp(owner.hourOfDay, hourSlider.minValue, hourSlider.maxValue));
        daySlider.SetValueWithoutNotify(Mathf.Clamp(owner.dayOfYear, daySlider.minValue, daySlider.maxValue));
        latSlider.SetValueWithoutNotify(Mathf.Clamp(owner.latitude, latSlider.minValue, latSlider.maxValue));
        lngSlider.SetValueWithoutNotify(Mathf.Clamp(owner.longitude, lngSlider.minValue, lngSlider.maxValue));
        azimuthSlider.SetValueWithoutNotify(Mathf.Clamp(owner.roofAzimuth, azimuthSlider.minValue, azimuthSlider.maxValue));
        tiltSlider.SetValueWithoutNotify(Mathf.Clamp(owner.roofTilt, tiltSlider.minValue, tiltSlider.maxValue));
        oppTiltSlider.SetValueWithoutNotify(Mathf.Clamp(owner.oppositeRoofTilt, oppTiltSlider.minValue, oppTiltSlider.maxValue));
        ridgeHeightSlider.SetValueWithoutNotify(Mathf.Clamp(owner.ridgeHeight, ridgeHeightSlider.minValue, ridgeHeightSlider.maxValue));
        slopeLengthSlider.SetValueWithoutNotify(Mathf.Clamp(owner.roofSlopeLength, slopeLengthSlider.minValue, slopeLengthSlider.maxValue));
        effSlider.SetValueWithoutNotify(Mathf.Clamp(owner.panelEfficiency, effSlider.minValue, effSlider.maxValue));
        prSlider.SetValueWithoutNotify(Mathf.Clamp(owner.performanceRatio, prSlider.minValue, prSlider.maxValue));
        albedoSlider.SetValueWithoutNotify(Mathf.Clamp(owner.groundAlbedo, albedoSlider.minValue, albedoSlider.maxValue));
        transSlider.SetValueWithoutNotify(Mathf.Clamp(owner.atmosphericTransmittance, transSlider.minValue, transSlider.maxValue));
        isSyncingSliders = false;

        UpdateControlSliderLabels();
    }

    private void UpdateControlSliderLabels()
    {
        if (hourVal != null) hourVal.text = SolarIrradianceCalculator.FormatHour(owner.hourOfDay);
        if (dayVal != null) dayVal.text = $"{owner.dayOfYear}";
        if (latVal != null) latVal.text = $"{owner.latitude:F1}°";
        if (lngVal != null) lngVal.text = $"{owner.longitude:F1}°";
        if (azimuthVal != null) azimuthVal.text = $"{owner.roofAzimuth:F0}°";
        if (tiltVal != null) tiltVal.text = $"{owner.roofTilt:F0}°";
        if (oppTiltVal != null) oppTiltVal.text = $"{owner.oppositeRoofTilt:F0}°";
        if (ridgeHeightVal != null) ridgeHeightVal.text = $"{owner.ridgeHeight:F1}m";
        if (slopeLengthVal != null) slopeLengthVal.text = $"{owner.roofSlopeLength:F1}m";
        if (effVal != null) effVal.text = $"{owner.panelEfficiency * 100f:F1}%";
        if (prVal != null) prVal.text = $"{owner.performanceRatio:F2}";
        if (albedoVal != null) albedoVal.text = $"{owner.groundAlbedo:F2}";
        if (transVal != null) transVal.text = $"{owner.atmosphericTransmittance:F2}";
    }

    private void OnRoofAreaInputChanged(string rawText)
    {
        if (float.TryParse(rawText, out float parsedArea) && parsedArea >= 0.1f)
        {
            owner.roofAreaSquareMeters = parsedArea;
            owner.RecalculateAll(logResult: owner.logChangesToConsole, syncInputField: false);
        }
        else if (roofAreaInputField != null)
        {
            roofAreaInputField.text = owner.roofAreaSquareMeters.ToString("0.##");
        }
    }

    private static GameObject CreateUIObject(string name, Transform parent, params Type[] components)
    {
        Type[] allTypes = new Type[components.Length + 2];
        allTypes[0] = typeof(RectTransform);
        allTypes[1] = typeof(CanvasRenderer);
        Array.Copy(components, 0, allTypes, 2, components.Length);

        GameObject go = new GameObject(name, allTypes);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static Text CreateText(string name, Transform parent, Font font, int size, Color color, string content, FontStyle style = FontStyle.Normal)
    {
        GameObject go = CreateUIObject(name, parent, typeof(Text));
        Text txt = go.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.color = color;
        txt.text = content;
        return txt;
    }

    private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}