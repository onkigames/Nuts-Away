using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Minimal SVG path reader (absolute M L H V Q T C S A Z, plus implicit repeats).
/// Lines keep only their end points (sharp corners stay sharp), curves are sampled every 'step' units.
/// Output is in SVG coordinates (y down).
/// </summary>
public static class SvgPath
{
    public static List<Vector2> Sample(string d, float step = 4f)
    {
        var pts = new List<Vector2>();
        var r = new Reader(Tokenize(d));
        char cmd = ' ';
        Vector2 cur = Vector2.zero, start = Vector2.zero, lastCtrl = Vector2.zero;
        char lastCurve = ' ';   // 'C' or 'Q' when the previous segment can be mirrored by S / T
        Action<Vector2> Add = p =>
        {
            if (pts.Count == 0 || (pts[pts.Count - 1] - p).sqrMagnitude > 1e-6f) pts.Add(p);
        };

        while (!r.End)
        {
            if (r.PeekIsCommand) cmd = r.Command();
            char prevCurve = lastCurve;
            lastCurve = ' ';
            switch (cmd)
            {
                case 'M':
                    cur = start = r.Pt();
                    Add(cur);
                    cmd = 'L'; // following pairs are line-to
                    break;
                case 'L':
                    cur = r.Pt();
                    Add(cur);
                    break;
                case 'H':
                    cur = new Vector2(r.Num(), cur.y);
                    Add(cur);
                    break;
                case 'V':
                    cur = new Vector2(cur.x, r.Num());
                    Add(cur);
                    break;
                case 'T':
                case 'Q':
                {
                    var c = cmd == 'T' ? (prevCurve == 'Q' ? 2f * cur - lastCtrl : cur) : r.Pt();
                    var p = r.Pt();
                    lastCtrl = c; lastCurve = 'Q';
                    int n = Steps(Vector2.Distance(cur, c) + Vector2.Distance(c, p), step);
                    for (int k = 1; k <= n; k++)
                    {
                        float t = k / (float)n, u = 1f - t;
                        Add(u * u * cur + 2f * u * t * c + t * t * p);
                    }
                    cur = p;
                    break;
                }
                case 'S':
                {
                    var c1 = prevCurve == 'C' ? 2f * cur - lastCtrl : cur;
                    var c2 = r.Pt(); var p = r.Pt();
                    lastCtrl = c2; lastCurve = 'C';
                    int n = Steps(Vector2.Distance(cur, c1) + Vector2.Distance(c1, c2) + Vector2.Distance(c2, p), step);
                    for (int k = 1; k <= n; k++)
                    {
                        float t = k / (float)n, u = 1f - t;
                        Add(u * u * u * cur + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * p);
                    }
                    cur = p;
                    break;
                }
                case 'C':
                {
                    var c1 = r.Pt(); var c2 = r.Pt(); var p = r.Pt();
                    lastCtrl = c2; lastCurve = 'C';
                    int n = Steps(Vector2.Distance(cur, c1) + Vector2.Distance(c1, c2) + Vector2.Distance(c2, p), step);
                    for (int k = 1; k <= n; k++)
                    {
                        float t = k / (float)n, u = 1f - t;
                        Add(u * u * u * cur + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * p);
                    }
                    cur = p;
                    break;
                }
                case 'A':
                {
                    float rx = r.Num(), ry = r.Num(), rot = r.Num();
                    bool large = r.Num() != 0f, sweep = r.Num() != 0f;
                    var p = r.Pt();
                    Arc(cur, p, rx, ry, rot, large, sweep, step, Add);
                    cur = p;
                    break;
                }
                case 'Z':
                case 'z':
                    cur = start;
                    Add(cur);
                    cmd = ' ';
                    break;
                default:
                    throw new FormatException("Unsupported SVG path command '" + cmd + "' in: " + d);
            }
        }
        return pts;
    }

    private class Reader
    {
        private readonly List<string> _t;
        private int _i;
        public Reader(List<string> t) { _t = t; }
        public bool End { get { return _i >= _t.Count; } }
        public bool PeekIsCommand { get { return char.IsLetter(_t[_i][0]); } }
        public char Command() { return _t[_i++][0]; }
        public float Num()
        {
            if (End) throw new FormatException("SVG path ended early");
            return float.Parse(_t[_i++], NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        public Vector2 Pt() { float x = Num(); float y = Num(); return new Vector2(x, y); }
    }

    private static int Steps(float approxLength, float step)
    {
        return Mathf.Max(2, Mathf.CeilToInt(approxLength / Mathf.Max(0.1f, step)));
    }

    // SVG spec F.6.5: endpoint -> center parameterisation
    private static void Arc(Vector2 p1, Vector2 p2, float rx, float ry, float rotDeg, bool large, bool sweep, float step, Action<Vector2> add)
    {
        rx = Mathf.Abs(rx); ry = Mathf.Abs(ry);
        if (rx < 1e-4f || ry < 1e-4f) { add(p2); return; }
        float phi = rotDeg * Mathf.Deg2Rad, cos = Mathf.Cos(phi), sin = Mathf.Sin(phi);
        float dx = (p1.x - p2.x) * 0.5f, dy = (p1.y - p2.y) * 0.5f;
        float x1 = cos * dx + sin * dy, y1 = -sin * dx + cos * dy;

        float lambda = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
        if (lambda > 1f) { float s = Mathf.Sqrt(lambda); rx *= s; ry *= s; }

        float num = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1;
        float den = rx * rx * y1 * y1 + ry * ry * x1 * x1;
        float coef = (large == sweep ? -1f : 1f) * Mathf.Sqrt(Mathf.Max(0f, num / Mathf.Max(den, 1e-9f)));
        float cxp = coef * rx * y1 / ry, cyp = -coef * ry * x1 / rx;
        float cx = cos * cxp - sin * cyp + (p1.x + p2.x) * 0.5f;
        float cy = sin * cxp + cos * cyp + (p1.y + p2.y) * 0.5f;

        var u = new Vector2((x1 - cxp) / rx, (y1 - cyp) / ry);
        var v = new Vector2((-x1 - cxp) / rx, (-y1 - cyp) / ry);
        float theta1 = Angle(new Vector2(1f, 0f), u);
        float delta = Angle(u, v);
        if (!sweep && delta > 0f) delta -= 2f * Mathf.PI;
        else if (sweep && delta < 0f) delta += 2f * Mathf.PI;

        int n = Steps(Mathf.Abs(delta) * Mathf.Max(rx, ry), step);
        for (int k = 1; k <= n; k++)
        {
            float th = theta1 + delta * k / n;
            float ct = Mathf.Cos(th), st = Mathf.Sin(th);
            add(new Vector2(cx + rx * cos * ct - ry * sin * st, cy + rx * sin * ct + ry * cos * st));
        }
    }

    private static float Angle(Vector2 a, Vector2 b)
    {
        return Mathf.Atan2(a.x * b.y - a.y * b.x, a.x * b.x + a.y * b.y);
    }

    private static List<string> Tokenize(string d)
    {
        var list = new List<string>();
        int i = 0;
        while (i < d.Length)
        {
            char c = d[i];
            if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
            if (char.IsLetter(c) && c != 'e' && c != 'E') { list.Add(c.ToString()); i++; continue; }
            int s = i;
            if (c == '-' || c == '+') i++;
            bool dot = false, exp = false;
            while (i < d.Length)
            {
                char ch = d[i];
                if (char.IsDigit(ch)) { i++; continue; }
                if (ch == '.' && !dot && !exp) { dot = true; i++; continue; }
                if ((ch == 'e' || ch == 'E') && !exp) { exp = true; i++; if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++; continue; }
                break;
            }
            if (i == s) throw new FormatException("Bad SVG path near: " + d.Substring(s));
            list.Add(d.Substring(s, i - s));
        }
        return list;
    }
}
