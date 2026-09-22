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
        internal bool HasValidPlot { get; private set; }
        internal void Initialize(EasingChoice value)
        {
            choice = value; minimum = 0; maximum = 1;
            HasValidPlot = choice?.Function != null;
            for (int i = 0; HasValidPlot && i < samples.Length; i++) {
                if (!TrySample((double)i / (samples.Length - 1), out samples[i])) { HasValidPlot = false; break; }
                minimum = Mathf.Min(minimum, samples[i]); maximum = Mathf.Max(maximum, samples[i]);
            }
            if (!Finite(maximum - minimum)) HasValidPlot = false;
            SetVerticesDirty();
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
            vh.Clear(); if (!HasValidPlot) return;
            var axis = new Color(.48f, .55f, .61f, .65f);
            Line(vh, Point(0, 0), Point(1, 0), axis, .6f);
            Line(vh, Point(0, 1), Point(1, 1), axis, .6f);
            Line(vh, Point(0, 0), Point(0, 1), axis, .6f);
            for (int i = 1; i < samples.Length; i++) {
                bool outside = samples[i] < 0 || samples[i] > 1 || samples[i - 1] < 0 || samples[i - 1] > 1;
                Line(vh, Point((float)(i - 1) / (samples.Length - 1), samples[i - 1]), Point((float)i / (samples.Length - 1), samples[i]),
                    outside ? new Color(1, .69f, .25f) : new Color(.45f, .87f, 1), 1.2f);
            }
            if (hovered) {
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
