using UnityEngine;

namespace ProjectCE.Features.UI
{
    // 생존 HUD 그림(시안 "생존 상태 HUD 시안" 분리안과 같은 모양).
    // 그라데이션·아이콘은 처음 한 번, 링과 체온계는 값이 바뀔 때만 픽셀로 다시 그린다(2x2 슈퍼샘플링).
    // 좌표는 시안의 SVG viewBox(링 100x100, 체온계 36x128, 위가 0)를 그대로 쓴다.
    internal sealed class SurvivalHudArt : System.IDisposable
    {
        public const float TempLow = 33, TempHigh = 40, TempNormal = 36.5f;

        // 링: 12시 5분(30°)에서 시작해 11시 55분(330°)까지 300°만 쓴다. 틈에는 아이콘이 들어간다.
        const float ArcStart = 30, ArcSweep = 300;
        const float OuterR = 40, InnerR = 26, RingW = 10, TrackW = 11, GlossW = 1.6f, GlossOut = 3;

        static readonly Color HungerTop = Hex("#d4f2b0"), HungerMid = Hex("#86c460"), HungerLow = Hex("#457c27");
        static readonly Color ThirstTop = Hex("#b3e0ff"), ThirstMid = Hex("#4aa3e0"), ThirstLow = Hex("#1d5f92");
        static readonly Color TrackTop = Hex("#050706"), TrackLow = Hex("#2a2f2c");
        static readonly Color Cold = Hex("#3d6bff"), Hot = Hex("#ff3b2f"), Neutral = Hex("#d8d2c2");

        public static readonly Color HungerIcon = Hex("#b8e690"), ThirstIcon = Hex("#8ccaf3");
        public static readonly Color HeartColor = Hex("#ff6b5e"), BoltColor = Hex("#f2c94c");

        public readonly Texture2D Panel, HpTrack, HpFill, StaminaTrack, StaminaFill;
        public readonly Texture2D Heart, Bolt, Meat, Drop;

        Texture2D rings, thermo;
        Color32[] ringPixels, thermoPixels;
        int ringKey = int.MinValue, thermoKey = int.MinValue;

        public SurvivalHudArt()
        {
            Panel = Vertical(new Color(46 / 255f, 52 / 255f, 48 / 255f, .9f), new Color(29 / 255f, 33 / 255f, 30 / 255f, .9f), new Color(12 / 255f, 15 / 255f, 13 / 255f, .9f));
            HpTrack = Vertical(Hex("#120a09"), Hex("#261716"), Hex("#3a2422"));
            HpFill = Vertical(Hex("#ff9a8f"), Hex("#e2483b"), Hex("#a3241b"));
            StaminaTrack = Vertical(Hex("#100e06"), Hex("#252113"), Hex("#3a3420"));
            StaminaFill = Vertical(Hex("#fff0a8"), Hex("#f2c94c"), Hex("#b18a1e"));
            Heart = Icon(HeartShape);
            Bolt = Icon(BoltShape);
            Meat = Icon(MeatShape);
            Drop = Icon(DropShape);
        }

        public void Dispose()
        {
            foreach (var t in new[] { Panel, HpTrack, HpFill, StaminaTrack, StaminaFill, Heart, Bolt, Meat, Drop, rings, thermo })
                if (t) Object.Destroy(t);
        }

        // ---- 링 (바깥 허기, 안쪽 수분)

        public Texture2D Rings(int size, float hunger, float thirst)
        {
            size = Mathf.Max(16, size);
            hunger = Mathf.Clamp01(hunger);
            thirst = Mathf.Clamp01(thirst);
            // 1/300 단위(링 1°)로만 다시 그린다.
            int key = (size * 401 + Mathf.RoundToInt(hunger * 300)) * 401 + Mathf.RoundToInt(thirst * 300);
            if (rings && key == ringKey) return rings;
            ringKey = key;
            bool fresh = !rings || rings.width != size || ringBase == null || ringBase.Length != size * size * 4;
            Prepare(ref rings, ref ringPixels, size, size);
            if (fresh) BakeRings(size);
            float hungerEnd = ArcStart + ArcSweep * hunger, thirstEnd = ArcStart + ArcSweep * thirst;

            // 예전에는 값이 바뀔 때마다 모든 픽셀을 Atan2로 처음부터 다시 그려(1~2초마다 수십 ms) 화면이 끊겼습니다.
            // 이제 변하지 않는 홈·그림자는 크기가 바뀔 때 한 번만 굽고, 채움 끝이 움직인 각도 근처 픽셀만 다시 그립니다.
            // 다시 그리는 픽셀의 계산 순서는 예전과 같아 결과 색도 같습니다.
            float lo = 360, hi = -1;
            if (fresh || hungerEnd != ringHungerEnd) Widen(ref lo, ref hi, ringHungerEnd, hungerEnd, fresh);
            if (fresh || thirstEnd != ringThirstEnd) Widen(ref lo, ref hi, ringThirstEnd, thirstEnd, fresh);
            ringHungerEnd = hungerEnd;
            ringThirstEnd = thirstEnd;
            if (hi < lo) return rings;
            // 끝의 둥근 마개는 각도 바깥으로 조금 나옵니다(안쪽 링 26, 반폭 5 → asin(5/21) ≈ 14°).
            lo -= RingCapMargin;
            hi += RingCapMargin;

            var hungerCap = CapPoint(OuterR, hungerEnd);
            var thirstCap = CapPoint(InnerR, thirstEnd);
            var hungerGlossCap = CapPoint(OuterR + GlossOut, hungerEnd);
            var thirstGlossCap = CapPoint(InnerR + GlossOut, thirstEnd);
            for (int i = 0, count = size * size; i < count; i++)
            {
                if (!ringDynamic[i]) continue;
                if (!fresh && (ringAngleMax[i] < lo || ringAngleMin[i] > hi)) continue;
                var sum = new Color(0, 0, 0, 0);
                for (int k = 0; k < 4; k++)
                {
                    int s = i * 4 + k;
                    var c = ringBase[s];
                    float u = ringU[s], v = ringV[s], angle = ringAngle[s], dist = ringDist[s];
                    // 채움(위 밝게 → 아래 어둡게).
                    if (hunger > 0 && FastBand(u, v, angle, dist, OuterR, RingW, hungerEnd, hungerCap, ringStartCap[s * 4])) c = Over(c, Grad3(HungerTop, HungerMid, HungerLow, v, OuterR));
                    if (thirst > 0 && FastBand(u, v, angle, dist, InnerR, RingW, thirstEnd, thirstCap, ringStartCap[s * 4 + 1])) c = Over(c, Grad3(ThirstTop, ThirstMid, ThirstLow, v, InnerR));
                    // 광택: 채운 만큼 바깥 가장자리를 따라 얇은 흰 띠.
                    if (hunger > 0 && FastBand(u, v, angle, dist, OuterR + GlossOut, GlossW, hungerEnd, hungerGlossCap, ringStartCap[s * 4 + 2])) c = Over(c, new Color(1, 1, 1, .45f));
                    if (thirst > 0 && FastBand(u, v, angle, dist, InnerR + GlossOut, GlossW, thirstEnd, thirstGlossCap, ringStartCap[s * 4 + 3])) c = Over(c, new Color(1, 1, 1, .45f));
                    sum += Premultiply(c);
                }
                ringPixels[i] = Unpremultiply(sum * .25f);
            }
            rings.SetPixels32(ringPixels);
            rings.Apply(false);
            return rings;
        }

        const float RingCapMargin = 15;
        // 크기별 캐시: 표본(픽셀당 2x2)마다 좌표·각도·중심 거리, 홈·그림자까지 합성한 색, 시작 마개 안인지.
        Color[] ringBase;
        float[] ringU, ringV, ringAngle, ringDist, ringAngleMin, ringAngleMax;
        bool[] ringStartCap, ringDynamic;
        float ringHungerEnd, ringThirstEnd;

        void BakeRings(int size)
        {
            int count = size * size;
            ringBase = new Color[count * 4];
            ringU = new float[count * 4];
            ringV = new float[count * 4];
            ringAngle = new float[count * 4];
            ringDist = new float[count * 4];
            ringStartCap = new bool[count * 16];
            ringAngleMin = new float[count];
            ringAngleMax = new float[count];
            ringDynamic = new bool[count];
            for (int py = 0; py < size; py++)
            for (int px = 0; px < size; px++)
            {
                int i = py * size + px;
                var sum = new Color(0, 0, 0, 0);
                bool dynamic = false;
                float min = 360, max = 0;
                for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                {
                    int s = i * 4 + sy * 2 + sx;
                    float u = (px + .25f + .5f * sx) / size * 100;
                    float v = (1 - (py + .25f + .5f * sy) / size) * 100;
                    var c = new Color(0, 0, 0, 0);
                    // 그림자: 아래로 2만큼 내린 홈 모양.
                    if (Band(u, v - 2, OuterR, TrackW, ArcStart, ArcStart + ArcSweep) || Band(u, v - 2, InnerR, TrackW, ArcStart, ArcStart + ArcSweep))
                        c = Over(c, new Color(0, 0, 0, .5f));
                    // 홈(안으로 파인 느낌: 위가 더 어둡다).
                    if (Band(u, v, OuterR, TrackW, ArcStart, ArcStart + ArcSweep)) c = Over(c, Grad2(TrackTop, TrackLow, v, OuterR));
                    if (Band(u, v, InnerR, TrackW, ArcStart, ArcStart + ArcSweep)) c = Over(c, Grad2(TrackTop, TrackLow, v, InnerR));
                    float dx = u - 50, dy = v - 50;
                    float angle = Mathf.Atan2(dx, -dy) * Mathf.Rad2Deg;
                    if (angle < 0) angle += 360;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    ringBase[s] = c;
                    ringU[s] = u;
                    ringV[s] = v;
                    ringAngle[s] = angle;
                    ringDist[s] = dist;
                    ringStartCap[s * 4] = DistToAngle(u, v, OuterR, ArcStart) <= RingW * .5f;
                    ringStartCap[s * 4 + 1] = DistToAngle(u, v, InnerR, ArcStart) <= RingW * .5f;
                    ringStartCap[s * 4 + 2] = DistToAngle(u, v, OuterR + GlossOut, ArcStart) <= GlossW * .5f;
                    ringStartCap[s * 4 + 3] = DistToAngle(u, v, InnerR + GlossOut, ArcStart) <= GlossW * .5f;
                    // 채움·광택 띠는 (마개 포함) 중심 거리가 반지름 ± 반폭 안에서만 생깁니다. 그 밖 픽셀은 늘 같은 색입니다.
                    if (Mathf.Abs(dist - OuterR) <= RingW * .5f || Mathf.Abs(dist - InnerR) <= RingW * .5f ||
                        Mathf.Abs(dist - (OuterR + GlossOut)) <= GlossW * .5f || Mathf.Abs(dist - (InnerR + GlossOut)) <= GlossW * .5f)
                        dynamic = true;
                    min = Mathf.Min(min, angle);
                    max = Mathf.Max(max, angle);
                    sum += Premultiply(c);
                }
                ringDynamic[i] = dynamic;
                ringAngleMin[i] = min;
                ringAngleMax[i] = max;
                // 채움이 닿지 않는 픽셀은 여기서 최종 색을 정합니다.
                ringPixels[i] = Unpremultiply(sum * .25f);
            }
        }

        static void Widen(ref float lo, ref float hi, float a, float b, bool all)
        {
            if (all) { lo = 0; hi = 360; return; }
            lo = Mathf.Min(lo, Mathf.Min(a, b));
            hi = Mathf.Max(hi, Mathf.Max(a, b));
        }

        static Vector2 CapPoint(float r, float angle)
        {
            float a = angle * Mathf.Deg2Rad;
            return new Vector2(50 + r * Mathf.Sin(a), 50 - r * Mathf.Cos(a));
        }

        // Band와 같은 판정을 미리 구한 각도·거리로 합니다(Atan2 없음). 시작 마개는 크기별로 미리 구해 둡니다.
        static bool FastBand(float u, float v, float angle, float dist, float r, float w, float to, Vector2 cap, bool startCap)
        {
            if (to <= ArcStart) return false;
            float d;
            if (angle >= ArcStart && angle <= to) d = Mathf.Abs(dist - r);
            else
            {
                if (startCap) return true;
                d = Mathf.Sqrt((u - cap.x) * (u - cap.x) + (v - cap.y) * (v - cap.y));
            }
            return d <= w * .5f;
        }

        // 링 텍스처 안에서 아이콘 자리(0~1, 위가 0). 위쪽 틈 가운데.
        public static Vector2 HungerIconAt => new Vector2(.5f, (50 - OuterR) / 100);
        public static Vector2 ThirstIconAt => new Vector2(.5f, (50 - InnerR) / 100);
        public const float HungerIconSize = .13f, ThirstIconSize = .12f;

        // ---- 체온계 (33~40°C, 36.5°C에 검은 기준선)

        public static float ThermoAspect => 36f / 128f;

        public Texture2D Thermometer(int height, float celsius)
        {
            height = Mathf.Max(32, height);
            int width = Mathf.Max(8, Mathf.RoundToInt(height * ThermoAspect));
            celsius = Mathf.Clamp(celsius, TempLow, TempHigh);
            int key = height * 1000 + Mathf.RoundToInt((celsius - TempLow) * 100);
            if (thermo && key == thermoKey) return thermo;
            thermoKey = key;
            bool fresh = !thermo || thermo.width != width || thermo.height != height || thermoBase == null || thermoBase.Length != width * height * 4;
            Prepare(ref thermo, ref thermoPixels, width, height);
            if (fresh) BakeThermometer(width, height);
            float top = 104 - (celsius - TempLow) / (TempHigh - TempLow) * 98;
            var liquid = LiquidColor(celsius);

            // 링과 같은 이유로, 유리·그림자는 크기별로 한 번만 굽고 액체가 닿을 수 있는 픽셀만 다시 그립니다.
            // 액체 색이 그대로면 기둥 꼭대기가 움직인 줄 근처(둥근 끝 반지름 4)만 바뀝니다.
            float start = Mathf.Min(top + 4, 104);
            bool all = fresh || liquid != thermoLiquid;
            float vLo = Mathf.Min(start, thermoStart) - 4.5f, vHi = Mathf.Max(start, thermoStart) + 4.5f;
            thermoLiquid = liquid;
            thermoStart = start;
            for (int py = 0; py < height; py++)
            {
                if (!all)
                {
                    // 이 줄 표본의 v 범위(위가 0인 좌표).
                    float vTop = (1 - (py + .25f) / height) * 128, vBottom = (1 - (py + .75f) / height) * 128;
                    if (vTop < vLo || vBottom > vHi) continue;
                }
                for (int px = 0; px < width; px++)
                {
                    int i = py * width + px;
                    if (!thermoDynamic[i]) continue;
                    var sum = new Color(0, 0, 0, 0);
                    for (int k = 0; k < 4; k++)
                    {
                        int s = i * 4 + k;
                        float u = thermoU[s], v = thermoV[s];
                        var c = thermoBase[s];
                        bool inBulb = thermoBulb[s];
                        bool inColumn = Segment(u, v, 18, start, 18, 104) <= 4;
                        if (inColumn || inBulb)
                        {
                            c = Over(c, liquid);
                            if (inBulb)
                            {
                                // 구부: 왼쪽 위가 밝은 공 모양.
                                float d = Vector2.Distance(new Vector2(u, v), new Vector2(15.7f, 109.2f)) / 13.3f;
                                c = Over(c, d < .45f ? new Color(1, 1, 1, .5f * (1 - d / .45f)) : new Color(0, 0, 0, .4f * Mathf.Clamp01((d - .45f) / .55f)));
                            }
                            else
                            {
                                // 액체 기둥: 왼쪽 밝고 오른쪽 어두운 원통 음영.
                                float t = Mathf.InverseLerp(14, 22, u);
                                c = Over(c, t < .5f ? new Color(1, 1, 1, .35f * (1 - t * 2)) : new Color(0, 0, 0, .35f * (t * 2 - 1)));
                            }
                        }
                        c = ThermoTopLayers(c, u, v);
                        sum += Premultiply(c);
                    }
                    thermoPixels[i] = Unpremultiply(sum * .25f);
                }
            }
            thermo.SetPixels32(thermoPixels);
            thermo.Apply(false);
            return thermo;
        }

        // 크기별 캐시: 표본마다 좌표, 그림자·유리까지 합성한 색, 구부 안인지. 액체가 닿을 수 있는 픽셀 표시.
        Color[] thermoBase;
        float[] thermoU, thermoV;
        bool[] thermoBulb, thermoDynamic;
        Color thermoLiquid;
        float thermoStart;

        void BakeThermometer(int width, int height)
        {
            int count = width * height;
            thermoBase = new Color[count * 4];
            thermoU = new float[count * 4];
            thermoV = new float[count * 4];
            thermoBulb = new bool[count * 4];
            thermoDynamic = new bool[count];
            for (int py = 0; py < height; py++)
            for (int px = 0; px < width; px++)
            {
                int i = py * width + px;
                var sum = new Color(0, 0, 0, 0);
                bool dynamic = false;
                for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                {
                    int s = i * 4 + sy * 2 + sx;
                    float u = (px + .25f + .5f * sx) / width * 36;
                    float v = (1 - (py + .25f + .5f * sy) / height) * 128;
                    var c = new Color(0, 0, 0, 0);
                    if (Glass(u, v - 2) < 0) c = Over(c, new Color(0, 0, 0, .5f));
                    float glass = Glass(u, v);
                    if (glass < 0)
                    {
                        // 유리: 좌우 가장자리가 빛난다. 테두리는 조금 더 밝게.
                        float t = Mathf.InverseLerp(11, 25, u);
                        float a = t < .35f ? Mathf.Lerp(.34f, .08f, t / .35f) : Mathf.Lerp(.08f, .22f, (t - .35f) / .65f);
                        if (glass > -1) a = Mathf.Max(a, .25f);
                        c = Over(c, new Color(1, 1, 1, a));
                    }
                    bool inBulb = Vector2.Distance(new Vector2(u, v), new Vector2(18, 112)) <= 9.5f;
                    thermoBase[s] = c;
                    thermoU[s] = u;
                    thermoV[s] = v;
                    thermoBulb[s] = inBulb;
                    // 기둥은 시작점이 아무리 내려와도(top ≥ 6) 가운데 세로줄에서 4 안, v 6~108 안에만 생깁니다.
                    if (inBulb || (Mathf.Abs(u - 18) <= 4 && v >= 6 - 4 && v <= 104 + 4)) dynamic = true;
                    sum += Premultiply(ThermoTopLayers(c, u, v));
                }
                thermoDynamic[i] = dynamic;
                // 액체가 닿지 않는 픽셀은 여기서 최종 색을 정합니다.
                thermoPixels[i] = Unpremultiply(sum * .25f);
            }
        }

        // 액체 위에 덮는 유리 반사광과 36.5°C 기준선.
        static Color ThermoTopLayers(Color c, float u, float v)
        {
            if (u >= 13 && u <= 15 && v >= 7 && v <= 99) c = Over(c, new Color(1, 1, 1, .45f));
            if (Vector2.Distance(new Vector2(u, v), new Vector2(14, 108)) <= 2.6f) c = Over(c, new Color(1, 1, 1, .7f));
            // 36.5°C 기준선: 밝은 테두리 위에 검은 선.
            if (Segment(u, v, 5, 55, 31, 55) <= 2.5f) c = Over(c, new Color(242 / 255f, 238 / 255f, 227 / 255f, .55f));
            if (Segment(u, v, 6, 55, 30, 55) <= 1.25f) c = Over(c, Color.black);
            return c;
        }

        // 36.5에서 0.3°C 안쪽이면 옅은 회색, 낮으면 파랑, 높으면 빨강.
        static Color LiquidColor(float celsius)
        {
            if (celsius < TempNormal - .3f) return Cold;
            if (celsius > TempNormal + .3f) return Hot;
            return Neutral;
        }

        // 유리관(세로 캡슐) + 구부의 SDF. 0보다 작으면 안쪽.
        static float Glass(float u, float v)
        {
            float tube = Segment(u, v, 18, 10, 18, 100) - 7;
            float bulb = Vector2.Distance(new Vector2(u, v), new Vector2(18, 112)) - 13;
            return Mathf.Min(tube, bulb);
        }

        // ---- 도형 도우미

        // (u,v)가 반지름 r, 두께 w인 호(시계 방향 각도 from~to, 12시 = 0°, 끝은 둥글게) 안에 있는지.
        static bool Band(float u, float v, float r, float w, float from, float to)
        {
            if (to <= from) return false;
            float dx = u - 50, dy = v - 50;
            float angle = Mathf.Atan2(dx, -dy) * Mathf.Rad2Deg;
            if (angle < 0) angle += 360;
            float d;
            if (angle >= from && angle <= to) d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r);
            else d = Mathf.Min(DistToAngle(u, v, r, from), DistToAngle(u, v, r, to));
            return d <= w * .5f;
        }

        static float DistToAngle(float u, float v, float r, float angle)
        {
            float a = angle * Mathf.Deg2Rad;
            float x = 50 + r * Mathf.Sin(a), y = 50 - r * Mathf.Cos(a);
            return Mathf.Sqrt((u - x) * (u - x) + (v - y) * (v - y));
        }

        // 점과 선분 사이 거리.
        static float Segment(float u, float v, float ax, float ay, float bx, float by)
        {
            float px = u - ax, py = v - ay, qx = bx - ax, qy = by - ay;
            float len = qx * qx + qy * qy;
            float t = len > 0 ? Mathf.Clamp01((px * qx + py * qy) / len) : 0;
            float dx = px - qx * t, dy = py - qy * t;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // 링 하나의 세로 범위 안에서 위→아래 그라데이션.
        static Color Grad3(Color top, Color mid, Color low, float v, float r)
        {
            float t = Mathf.InverseLerp(50 - r - 5, 50 + r + 5, v);
            return t < .45f ? Color.Lerp(top, mid, t / .45f) : Color.Lerp(mid, low, (t - .45f) / .55f);
        }

        static Color Grad2(Color top, Color low, float v, float r) => Color.Lerp(top, low, Mathf.InverseLerp(50 - r - 5, 50 + r + 5, v));

        // 아래 위에 a를 덮는다(보통 알파 합성).
        static Color Over(Color under, Color a)
        {
            float alpha = a.a + under.a * (1 - a.a);
            if (alpha <= 0) return new Color(0, 0, 0, 0);
            var rgb = ((Vector4)a * a.a + (Vector4)under * under.a * (1 - a.a)) / alpha;
            return new Color(rgb.x, rgb.y, rgb.z, alpha);
        }

        static Color Premultiply(Color c) => new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);

        static Color32 Unpremultiply(Color c)
        {
            if (c.a <= 0) return new Color32(0, 0, 0, 0);
            return new Color(c.r / c.a, c.g / c.a, c.b / c.a, c.a);
        }

        static void Prepare(ref Texture2D tex, ref Color32[] pixels, int width, int height)
        {
            if (!tex || tex.width != width || tex.height != height)
            {
                if (tex) Object.Destroy(tex);
                tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                pixels = new Color32[width * height];
            }
        }

        // 세로 그라데이션 1x32(위·가운데·아래). GUI는 텍스처 아래쪽 줄을 화면 아래에 그린다.
        static Texture2D Vertical(Color top, Color mid, Color low)
        {
            const int H = 32;
            var tex = new Texture2D(1, H, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < H; y++)
            {
                float t = 1 - (y + .5f) / H;
                tex.SetPixel(0, y, t < .5f ? Color.Lerp(top, mid, t * 2) : Color.Lerp(mid, low, t * 2 - 1));
            }
            tex.Apply(false);
            return tex;
        }

        // 흰색 아이콘 64x64(4x4 슈퍼샘플링). 색은 그릴 때 입힌다. 도형 좌표는 -1~1, 아래가 +.
        static Texture2D Icon(System.Func<float, float, bool> inside)
        {
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[S * S];
            for (int py = 0; py < S; py++)
            for (int px = 0; px < S; px++)
            {
                int hits = 0;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                {
                    float x = (px + (sx + .5f) / 4) / S * 2 - 1;
                    float y = 1 - (py + (sy + .5f) / 4) / S * 2;
                    if (inside(x * 1.08f, y * 1.08f)) hits++;
                }
                pixels[py * S + px] = new Color32(255, 255, 255, (byte)(hits * 255 / 16));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        static bool Circle(float x, float y, float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

        static bool Polygon(float x, float y, params float[] p)
        {
            bool inside = false;
            for (int i = 0, j = p.Length - 2; i < p.Length; j = i, i += 2)
            {
                float xi = p[i], yi = p[i + 1], xj = p[j], yj = p[j + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }

        static bool HeartShape(float x, float y) =>
            Circle(x, y, -.42f, -.25f, .45f) || Circle(x, y, .42f, -.25f, .45f) || Polygon(x, y, -.86f, -.08f, .86f, -.08f, 0, .88f);

        static bool BoltShape(float x, float y) =>
            Polygon(x, y, .18f, -.95f, -.6f, .12f, -.06f, .12f, -.22f, .95f, .6f, -.18f, .05f, -.18f);

        // 고기: 비스듬한 살코기 덩어리 + 뼈 + 뼈 끝 두 혹.
        static bool MeatShape(float x, float y)
        {
            float a = -45 * Mathf.Deg2Rad, dx = x - .22f, dy = y + .22f;
            float ex = dx * Mathf.Cos(a) - dy * Mathf.Sin(a), ey = dx * Mathf.Sin(a) + dy * Mathf.Cos(a);
            if (ex * ex / (.66f * .66f) + ey * ey / (.48f * .48f) <= 1) return true;
            if (Segment(x, y, -.1f, .1f, -.6f, .6f) <= .14f) return true;
            return Circle(x, y, -.78f, .55f, .18f) || Circle(x, y, -.55f, .78f, .18f);
        }

        static bool DropShape(float x, float y) =>
            Circle(x, y, 0, .3f, .58f) || Polygon(x, y, 0, -.98f, -.55f, .16f, .55f, .16f);

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
