using System;
using ChroMapper_CameraMovement.Util;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.Component
{
    // UI geometry only: no camera render, generation job or texture allocation on hover.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class EasingCurveGraphic : MaskableGraphic, IPointerEnterHandler, IPointerExitHandler
    {
        private EasingChoice choice;
        private readonly float[] samples = new float[97];
        private float minimum, maximum = 1, hoverStart;
        private bool hovered;
        private bool showControlPoint;
        private double controlX, controlY;
        internal bool HasValidPlot { get; private set; }
        internal void SetControlPoint(bool show, double x, double y)
        {
            showControlPoint = show; controlX = x; controlY = y; SetVerticesDirty();
        }
        internal void Initialize(EasingChoice value)
        {
            choice = value; minimum = 0; maximum = 1;
            HasValidPlot = choice?.Function != null;
            for (int i = 0; HasValidPlot && i < samples.Length; i++) {
                if (!TrySample((double)i / (samples.Length - 1), out samples[i])) { HasValidPlot = false; break; }
                minimum = Mathf.Min(minimum, samples[i]); maximum = Mathf.Max(maximum, samples[i]);
            }
            if (!Finite(maximum - minimum)) HasValidPlot = false;
            if (!HasValidPlot) { minimum = 0; maximum = 1; }
            SetVerticesDirty();
        }
        internal bool TryGetValue(Vector2 screenPoint, Camera eventCamera, out Vector2 value)
        {
            value = Vector2.zero;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var point)) return false;
            var r = rectTransform.rect;
            value = new Vector2((point.x - r.xMin - 3) / Mathf.Max(1, r.width - 6),
                minimum + (point.y - r.yMin - 3) / Mathf.Max(1, r.height - 6) * (maximum - minimum));
            return Finite(value.x) && Finite(value.y);
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private bool TrySample(double time, out float value)
        {
            value = 0;
            try { value = (float)choice.Function(time); return Finite(value); }
            catch (ArithmeticException) { return false; }
        }
        public void OnPointerEnter(PointerEventData eventData) { hovered = true; hoverStart = Time.realtimeSinceStartup; SetVerticesDirty(); }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; SetVerticesDirty(); }
        protected override void OnDisable() { hovered = false; base.OnDisable(); }
        private void Update() { if (hovered) SetVerticesDirty(); }
        private Vector2 Point(float t, float value)
        {
            var r = rectTransform.rect;
            return new Vector2(r.xMin + 3 + t * Mathf.Max(1, r.width - 6),
                r.yMin + 3 + (value - minimum) / (maximum - minimum) * Mathf.Max(1, r.height - 6));
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (!HasValidPlot && !showControlPoint) return;
            var axis = new Color(.48f, .55f, .61f, .65f);
            Line(vh, Point(0, 0), Point(1, 0), axis, .6f);
            Line(vh, Point(0, 1), Point(1, 1), axis, .6f);
            Line(vh, Point(0, 0), Point(0, 1), axis, .6f);
            for (int i = 1; HasValidPlot && i < samples.Length; i++) {
                bool outside = samples[i] < 0 || samples[i] > 1 || samples[i - 1] < 0 || samples[i - 1] > 1;
                Line(vh, Point((float)(i - 1) / (samples.Length - 1), samples[i - 1]), Point((float)i / (samples.Length - 1), samples[i]),
                    outside ? new Color(1, .69f, .25f) : new Color(.45f, .87f, 1), 1.2f);
            }
            if (hovered && HasValidPlot) {
                float t = (Time.realtimeSinceStartup - hoverStart) % 1.6f / 1.6f;
                if (!TrySample(t, out float value)) { HasValidPlot = false; vh.Clear(); return; }
                Vector2 p = Point(t, value);
                for (int i = 0; i < 12; i++) {
                    int index = vh.currentVertCount;
                    vh.AddVert(p, Color.white, Vector2.zero);
                    vh.AddVert(p + new Vector2(Mathf.Cos(i * Mathf.PI / 6), Mathf.Sin(i * Mathf.PI / 6)) * 2.4f, Color.white, Vector2.zero);
                    vh.AddVert(p + new Vector2(Mathf.Cos((i + 1) * Mathf.PI / 6), Mathf.Sin((i + 1) * Mathf.PI / 6)) * 2.4f, Color.white, Vector2.zero);
                    vh.AddTriangle(index, index + 1, index + 2);
                }
            }
            if (showControlPoint && controlX >= 0 && controlX <= 1 && controlY >= minimum && controlY <= maximum) {
                var p = Point((float)controlX, (float)controlY);
                var guide = new Color(.5f, .8f, .9f, .5f);
                Line(vh, Point((float)controlX, minimum), p, guide, .7f);
                Line(vh, Point(0, (float)controlY), p, guide, .7f);
                for (int i = 0; i < 16; i++) {
                    int index = vh.currentVertCount;
                    vh.AddVert(p, Color.white, Vector2.zero);
                    vh.AddVert(p + new Vector2(Mathf.Cos(i * Mathf.PI / 8), Mathf.Sin(i * Mathf.PI / 8)) * 4, Color.white, Vector2.zero);
                    vh.AddVert(p + new Vector2(Mathf.Cos((i + 1) * Mathf.PI / 8), Mathf.Sin((i + 1) * Mathf.PI / 8)) * 4, Color.white, Vector2.zero);
                    vh.AddTriangle(index, index + 1, index + 2);
                }
            }
        }
        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, Color color, float width)
        {
            var d = b - a; var n = new Vector2(-d.y, d.x).normalized * width * .5f;
            int index = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector2.zero); vh.AddVert(a + n, color, Vector2.zero);
            vh.AddVert(b + n, color, Vector2.zero); vh.AddVert(b - n, color, Vector2.zero);
            vh.AddTriangle(index, index + 1, index + 2); vh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
