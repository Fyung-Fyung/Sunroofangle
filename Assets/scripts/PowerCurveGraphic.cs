using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public class PowerCurveGraphic : MaskableGraphic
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