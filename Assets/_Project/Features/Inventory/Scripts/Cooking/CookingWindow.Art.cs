using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    // 조리 화면의 큰 냄비·프라이팬 그림(Resources/Cooking, Tools/Blender/cooking_art.py).
    // 모든 그림이 같은 카메라라 도구 위에 같은 자리로 겹쳐 그린다. 고기는 날것 그림에서 익은 그림으로 서서히 바뀌고, 재료는 넣는 순간 떨어진다.
    public sealed partial class CookingWindow
    {
        private static readonly Dictionary<string, Texture2D> Pictures = new Dictionary<string, Texture2D>();
        private static readonly Color WaterColor = new Color(.60f, .80f, .88f);
        // 대표 요리 국물 색(meat_models.py의 국물 색을 화면 색으로).
        private static readonly Dictionary<string, Color> Broths = new Dictionary<string, Color>
        {
            { "RabbitBerryStew", new Color(.70f, .34f, .22f) }, { "WolfHotpot", new Color(.50f, .30f, .19f) }, { "BirdBananaSoup", new Color(.96f, .74f, .31f) },
            { "CoconutChickenStew", new Color(.95f, .90f, .78f) }, { "CrabPot", new Color(.86f, .70f, .46f) }, { "CoconutPikeSoup", new Color(.95f, .90f, .78f) },
            { SignatureDishes.PlainId, new Color(.72f, .50f, .31f) },
        };
        // 그림 속 음식의 가운데와 너비(그림 크기 1 기준).
        private static readonly Vector2 PanMiddle = new Vector2(.340f, .420f), PotMiddle = new Vector2(.5f, .455f);
        private const float FoodWidth = .5f;
        // 프라이팬 손잡이의 자리와, 누르는 동그라미의 반지름(그림 크기 1 기준).
        private static readonly Vector2 PanHandle = new Vector2(.795f, .663f);
        private const float HandleRadius = .09f, PanFoodRadius = .15f, PotFoodRadius = .2f;
        private const float DropSeconds = .35f, FlipSeconds = .5f, StirSeconds = .7f, GradeSeconds = .9f;

        private readonly HashSet<CookingStep.Act> _in = new HashSet<CookingStep.Act>();
        private CookingStep.Act _act;
        private CookingRun.Grade _grade;
        // 마지막 단계가 끝난 뒤 지난 시간을 재는 시각. 0이면 아직 아무것도 하지 않았다.
        private float _actAt;
        private float _cooked;

        private static Texture2D Picture(string name)
        {
            if (!Pictures.TryGetValue(name, out var picture)) Pictures[name] = picture = Resources.Load<Texture2D>("Cooking/" + name);
            return picture;
        }

        private void ResetArt()
        {
            _in.Clear();
            _actAt = _cooked = 0f;
        }

        private void ShowStep(CookingStep step, CookingRun.Grade grade)
        {
            _in.Add(step.Do);
            _act = step.Do;
            _grade = grade;
            _actAt = Time.time;
        }

        // 고기를 넣은 다음부터 마지막 단계까지 고르게 익는다.
        private float CookTarget()
        {
            if (_run == null || !_in.Contains(CookingStep.Act.Main) && !_in.Contains(CookingStep.Act.Side)) return 0f;
            int start = 0;
            while (start < _run.Steps.Count - 1 && _run.Steps[start].Do != CookingStep.Act.Main) start++;
            if (_run.Steps[start].Do != CookingStep.Act.Main) start = 0;
            return Mathf.Clamp01((_run.Index - 1 - start + _run.At) / Mathf.Max(1, _run.Steps.Count - 1 - start));
        }

        // 방금 한 일이 act면 그 뒤 지난 정도(0~1), 아니면 1.
        private float Since(CookingStep.Act act, float seconds) => _actAt > 0f && _act == act ? Mathf.Clamp01((Time.time - _actAt) / seconds) : 1f;

        // 조리하는 동안의 그림 자리. 프라이팬 그림은 손잡이 때문에 팬이 작아 더 키우고, 팬이 가운데에 오게 옮긴다.
        private Rect CookingRect(Rect area)
        {
            const float panScale = 1.6f;
            if (Tool != SignatureDishes.Tool.Pan) return new Rect(area.center.x - area.height * .5f, area.y, area.height, area.height);
            float size = area.height * panScale;
            return new Rect(area.center.x - size * .51f, area.center.y - size * .467f, size, size);
        }

        private void DrawTool(Rect rect, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool pan = Tool == SignatureDishes.Tool.Pan, cooking = ShowsCook;
            var middle = pan ? PanMiddle : PotMiddle;
            var center = new Vector2(rect.x + rect.width * middle.x, rect.y + rect.height * middle.y);
            DrawFire(center, rect.width);
            // 젓거나 볶으면 재료가 둥글게 흔들린다. 프라이팬은 손잡이를 잡고 흔드는 것이라 팬째 흔들리고, 재료는 그 위에서 조금 더 흔들린다.
            float stir = cooking ? Since(CookingStep.Act.Stir, StirSeconds) : 1f, swing = Mathf.Sin(stir * Mathf.PI) * 9f * s;
            var shake = new Vector2(Mathf.Cos(stir * Mathf.PI * 4f), Mathf.Sin(stir * Mathf.PI * 4f) * .6f) * swing;
            if (pan)
            {
                rect = Shift(rect, shake * 1.4f);
                center += shake * 1.4f;
            }
            Layer(rect, pan ? "Pan" : _kind == ResourceType.TinPot ? "TinPot" : "StonePot", Color.white);
            if (!cooking) return;
            // 단계가 넘어갈 때 익은 정도가 툭 뛰지 않게 따라간다.
            _cooked = Mathf.MoveTowards(_cooked, CookTarget(), Time.deltaTime * .5f);

            string id = _meal.ArtId;
            if (_in.Contains(CookingStep.Act.Water))
            {
                var color = Color.Lerp(WaterColor, Broths.TryGetValue(id, out var broth) ? broth : Broths[SignatureDishes.PlainId], _cooked);
                color.a = Since(CookingStep.Act.Water, DropSeconds);
                Layer(rect, "Soup", color);
            }
            float hop = _cooked > 0f ? Mathf.Abs(Mathf.Sin(Time.time * 8f)) * 1.2f * s : 0f;
            shake.y -= hop;
            if (_meal.Dish != null) DrawDish(Shift(rect, shake), id, center.y - rect.y, s);
            else DrawMix(center + shake, rect.width, s);
            DrawEffects(rect, center, pan, s);
        }

        private void DrawDish(Rect rect, string id, float middle, float s)
        {
            if (_in.Contains(CookingStep.Act.Side)) Layer(rect, id + "_Sauce", new Color(1f, 1f, 1f, Since(CookingStep.Act.Side, DropSeconds)));
            if (_in.Contains(CookingStep.Act.Main))
            {
                var at = Dropped(rect, CookingStep.Act.Main, s, out float alpha);
                // 뒤집기: 위로 튀어 오르며 납작해졌다가 돌아온다.
                float flip = Since(CookingStep.Act.Flip, FlipSeconds);
                if (flip < 1f)
                {
                    float tall = Mathf.Max(.08f, Mathf.Abs(Mathf.Cos(flip * Mathf.PI)));
                    at = new Rect(at.x, at.y + middle * (1f - tall) - Mathf.Sin(flip * Mathf.PI) * 46f * s, at.width, at.height * tall);
                }
                // 익은 그림을 위에 겹치면서 날것 그림을 남겨 두면 비쳐 보이지 않는다.
                Layer(at, id + "_Raw", new Color(1f, 1f, 1f, alpha));
                if (_cooked > 0f) Layer(at, id + "_Done", new Color(1f, 1f, 1f, alpha * _cooked));
            }
            if (_in.Contains(CookingStep.Act.Side)) Layer(Dropped(rect, CookingStep.Act.Side, s, out float side), id + "_Side", new Color(1f, 1f, 1f, side));
        }

        // 대표 요리가 아닌 냄비 요리: 전용 그림이 없어 넣은 재료의 아이콘을 국물에 띄운다.
        private void DrawMix(Vector2 center, float width, float s)
        {
            float size = width * .2f;
            int n = 0, total = 0;
            for (int i = 0; i < Meal.Ingredients; i++)
                if (_plan[Meal.FirstIngredient + i].HasValue) total++;
            for (int i = 0; i < Meal.Ingredients; i++)
            {
                if (!(_plan[Meal.FirstIngredient + i] is ResourceType type)) continue;
                var act = StewRules.IsFruit(type) ? CookingStep.Act.Side : CookingStep.Act.Main;
                float turn = n++ * Mathf.PI * 2f / total - Mathf.PI * .5f, far = total > 1 ? width * .12f : 0f;
                if (!_in.Contains(act)) continue;
                var at = Dropped(new Rect(center.x + Mathf.Cos(turn) * far - size * .5f, center.y + Mathf.Sin(turn) * far * .8f - size * .5f, size, size), act, s, out float alpha);
                ItemIcons.Draw(at, type, 1f, new Color(1f, 1f, 1f, alpha));
                if (RawMeats.Is(type) && _cooked > 0f) ItemIcons.Draw(at, RawMeats.Roasted(type), 1f, new Color(1f, 1f, 1f, alpha * _cooked));
            }
        }

        private Rect Dropped(Rect rect, CookingStep.Act act, float s, out float alpha)
        {
            float t = Since(act, DropSeconds);
            alpha = Mathf.Clamp01(t * 2.5f);
            return Shift(rect, new Vector2(0f, -(1f - t * t) * 70f * s));
        }

        private static Rect Shift(Rect rect, Vector2 by) => new Rect(rect.position + by, rect.size);

        private static void Layer(Rect rect, string name, Color color)
        {
            var picture = Picture(name);
            if (picture == null || color.a <= 0f) return;
            var old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTexture(rect, picture, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        // 도구 뒤에서 일렁이는 불.
        private static void DrawFire(Vector2 center, float width)
        {
            float t = Time.unscaledTime, flicker = .5f + .25f * Mathf.Sin(t * 7.3f) + .25f * Mathf.Sin(t * 11.9f + 1.3f), r = width * .56f;
            ProcessStationWindow.Glow(new Rect(center.x - r, center.y - r, r * 2f, r * 2f), new Color(1f, .5f, .12f, .4f + .12f * flicker));
            var flames = GameSkin.Get("Station/Flames");
            for (int i = 0; i < 3; i++)
            {
                float w = width * .42f, h = width * (.62f + .05f * (i % 2));
                ProcessStationWindow.Flame(flames, new Rect(center.x + (i - 1) * width * .22f - w * .5f, center.y + width * .30f - h, w, h), i * 13);
            }
        }

        // 끓고 튀는 것, 거품, 소금, 기름, 탄 연기.
        private void DrawEffects(Rect rect, Vector2 center, bool pan, float s)
        {
            float t = Time.time, half = rect.width * FoodWidth * .5f;
            bool hot = _in.Contains(pan ? CookingStep.Act.Main : CookingStep.Act.Water);
            if (hot)
                for (int i = 0; i < 12; i++)
                {
                    float turn = t * (.9f + .11f * i) + i * .37f, k = Mathf.Repeat(turn, 1f);
                    float a = Noise(turn, i) * Mathf.PI * 2f, far = Mathf.Sqrt(Noise(turn, i + 40)) * half;
                    var at = center + new Vector2(Mathf.Cos(a) * far, Mathf.Sin(a) * far * .75f);
                    if (pan) at.y -= k * (1f - k) * 60f * s;
                    Dot(at, (pan ? 3f : 5f) * s * Mathf.Sin(k * Mathf.PI), pan ? new Color(1f, .88f, .55f, .9f) : new Color(1f, 1f, 1f, .4f));
                }
            // 거품은 걷기 바로 앞 단계부터 끼었다가, 걷으면 사라진다.
            bool foamNow = _run.Now != null && _run.Now.Do == CookingStep.Act.Skim;
            float foam = foamNow ? 1f : _act == CookingStep.Act.Skim ? 1f - Since(CookingStep.Act.Skim, DropSeconds) : 0f;
            if (foam > 0f)
                for (int i = 0; i < 14; i++)
                {
                    float a = i * 2.4f, far = half * (.45f + .5f * Noise(i, 7));
                    Dot(center + new Vector2(Mathf.Cos(a) * far, Mathf.Sin(a) * far * .75f), (9f + 5f * Noise(i, 3) + Mathf.Sin(t * 3f + i)) * s, new Color(1f, .97f, .9f, .8f * foam));
                }
            Fall(CookingStep.Act.Salt, center, half, new Color(1f, 1f, 1f, 1f), 2.2f * s, s);
            Fall(CookingStep.Act.Baste, center, half * .8f, new Color(1f, .8f, .3f, .9f), 5f * s, s);
            // 김. 때를 놓치면 검은 연기가 섞인다.
            float smoke = _actAt > 0f && _grade == CookingRun.Grade.Bad ? 1f - Mathf.Clamp01((Time.time - _actAt) / 1.6f) : 0f;
            for (int i = 0; hot && i < 7; i++)
            {
                float k = Mathf.Repeat(t * .35f + i / 7f, 1f), r = (16f + 26f * k) * s;
                var at = center + new Vector2((i - 3) * half * .28f + Mathf.Sin(t * 1.3f + i * 2f) * 8f * s, -k * 110f * s);
                var color = Color.Lerp(new Color(1f, .97f, .92f, .16f), new Color(.12f, .1f, .1f, .75f), smoke);
                color.a *= Mathf.Sin(k * Mathf.PI);
                Dot(at, r, color);
            }
        }

        // 위에서 흩뿌려 떨어지는 알갱이.
        private void Fall(CookingStep.Act act, Vector2 center, float half, Color color, float size, float s)
        {
            float t = Since(act, .8f);
            if (t >= 1f) return;
            for (int i = 0; i < 26; i++)
            {
                float k = Mathf.Clamp01(t * 1.8f - Noise(i, 11) * .8f), a = Noise(i, 5) * Mathf.PI * 2f, far = Mathf.Sqrt(Noise(i, 9)) * half;
                if (k <= 0f) continue;
                var fade = color;
                fade.a *= 1f - Mathf.Clamp01((t - .75f) * 4f);
                Dot(center + new Vector2(Mathf.Cos(a) * far, Mathf.Sin(a) * far * .75f - (1f - k) * 120f * s), size, fade);
            }
        }

        private static void Dot(Vector2 at, float half, Color color) => ProcessStationWindow.Glow(new Rect(at.x - half, at.y - half, half * 2f, half * 2f), color);

        // 정해진 자리의 0~1 값. 같은 turn의 정수 부분에서는 늘 같다.
        private static float Noise(float turn, int i) => Mathf.Repeat(Mathf.Sin((Mathf.Floor(turn) + i * 17f) * 12.99f) * 437.5f, 1f);

        // 손질 단계의 클릭 안내: 누를 곳에 동그라미가 뜨고, 바깥 고리가 줄어들어 동그라미에 딱 맞는 순간이 가장 좋은 때다(막대의 바늘과 같은 때).
        private void DrawGuide(Rect rect, float s)
        {
            var step = _run.Now;
            if (step == null || !step.ByHand) return;
            bool pan = Tool == SignatureDishes.Tool.Pan, handle = pan && step.Do == CookingStep.Act.Stir;
            var middle = handle ? PanHandle : pan ? PanMiddle : PotMiddle;
            var at = new Vector2(rect.x + rect.width * middle.x, rect.y + rect.height * middle.y);
            float radius = rect.width * (handle ? HandleRadius : pan ? PanFoodRadius : PotFoodRadius);
            var e = Event.current;
            bool over = (e.mousePosition - at).sqrMagnitude <= radius * radius;
            if (e.type == EventType.Repaint)
            {
                var color = GuideColor();
                Ring(at, radius, color, (over ? 5f : 3f) * s);
                if (!_run.Resting) Ring(at, radius * Mathf.Max(.3f, 1f + (_run.Center - _run.At) * 1.2f), color, 2f * s);
                // 어두운 팬이나 밝은 국물 위에서도 읽히게 판을 깐다.
                string text = step.Text + " · 클릭";
                float w = GameUi.TextWidth(text, 12, true) + 20 * s;
                var label = new Rect(at.x - w * .5f, at.y + radius + 6 * s, w, 22 * s);
                GameUi.Rounded(label, new Color(.07f, .035f, .015f, .85f), 11 * s);
                GameUi.Text(label, text, 12, color, TextAnchor.MiddleCenter, true);
            }
            if (!over || e.type != EventType.MouseDown || e.button != 0) return;
            e.Use();
            Press(step);
        }

        // 지금 누르면 받을 점수의 색. 단계 사이에 쉬는 동안은 흐리다.
        private Color GuideColor()
        {
            float off = Mathf.Abs(_run.At - _run.Center);
            return _run.Resting ? new Color(1f, .95f, .85f, .45f)
                : off <= CookingRun.PerfectHalf ? GameUi.Gold : off <= CookingRun.GoodHalf ? GameUi.Good : GameUi.Paper;
        }

        // 넣을 차례인 재료 카드의 클릭 안내. 그림 위 동그라미와 같이, 바깥 테두리가 카드에 딱 맞는 순간이 가장 좋은 때다.
        private void DrawCardGuide(Rect card, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            var color = GuideColor();
            GameUi.Rounded(card, Texture2D.whiteTexture, color, 7 * s, 3 * s);
            if (!_run.Resting)
            {
                float by = (_run.Center - _run.At) * 32f * s;
                GameUi.Rounded(new Rect(card.x - by, card.y - by, card.width + by * 2f, card.height + by * 2f), Texture2D.whiteTexture, color, Mathf.Max(3f * s, 7f * s + by), 2 * s);
            }
            var label = new Rect(card.xMax - 40 * s, card.y + 4 * s, 36 * s, 17 * s);
            GameUi.Rounded(label, new Color(.07f, .035f, .015f, .85f), 8 * s);
            GameUi.Text(label, "클릭", 10.5f, color, TextAnchor.MiddleCenter, true);
        }

        private static void Ring(Vector2 at, float radius, Color color, float width) =>
            GameUi.Rounded(new Rect(at.x - radius, at.y - radius, radius * 2f, radius * 2f), Texture2D.whiteTexture, color, radius, width);

        private void DrawGrade(Rect rect, float s)
        {
            if (_actAt <= 0f || Event.current.type != EventType.Repaint) return;
            float t = (Time.time - _actAt) / GradeSeconds;
            if (t >= 1f) return;
            var color = GradeColor(_grade);
            color.a = 1f - Mathf.Clamp01((t - .6f) / .4f);
            GameUi.Text(new Rect(rect.x, rect.y + (24f - 22f * t) * s, rect.width, 40 * s), GradeText(_grade), 26, color, TextAnchor.MiddleCenter, true);
        }

        private static Texture2D _star;

        // 글꼴에 별 글자가 없을 수 있어 다섯 갈래 별을 직접 만든다.
        private static Texture2D Star
        {
            get
            {
                if (_star != null) return _star;
                const int size = 64;
                _star = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[size * size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float x = (i % size + .5f) / size * 2f - 1f, y = (i / size + .5f) / size * 2f - 1f + .08f;
                    // 위쪽 꼭짓점에서 한 갈래의 절반(36도)만 재고 나머지는 접는다.
                    float a = Mathf.Abs(Mathf.Repeat(Mathf.Atan2(x, y) + Mathf.PI / 5f, Mathf.PI * 2f / 5f) - Mathf.PI / 5f), r = Mathf.Sqrt(x * x + y * y);
                    const float outer = .95f, inner = .42f;
                    var tip = new Vector2(0f, outer);
                    var notch = new Vector2(Mathf.Sin(Mathf.PI / 5f), Mathf.Cos(Mathf.PI / 5f)) * inner;
                    var edge = notch - tip;
                    var p = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r - tip;
                    float inside = (edge.y * p.x - edge.x * p.y) / edge.magnitude;
                    pixels[i] = new Color(1f, 1f, 1f, Mathf.Clamp01(inside * size * .5f + .5f));
                }
                _star.SetPixels(pixels);
                _star.Apply(false, true);
                return _star;
            }
        }
    }
}
