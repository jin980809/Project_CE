using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 불 옆에 놓인 요리 앞에서 E를 누르면 뜨는 먹기 창(12-29 사용자): 요리 그림이 크게 보이고, 「먹기」를 누르면 먹는 만큼 음식이 줄어든다.
    /// 먹는 동작과 효과는 IslandField.Stew가 하고, 이 창은 누르기와 보이기만 한다. 멀티에서 남이 먹은 것도 그림이 같이 줄어든다.
    /// </summary>
    public sealed class DishWindow : MonoBehaviour
    {
        // 그림이 줄어드는 빠르기(1초에 전체의 몇 배). 멀티에서 남은 그릇 수가 답보다 먼저 와도 툭 끊기지 않는다.
        private const float ShrinkSpeed = .8f;
        // 다 먹은 빈 그릇을 보여 주고 닫는 시간(초).
        private const float EmptySeconds = 1.2f;
        // 멀티에서 방장의 답을 기다리는 동안 연달아 눌러 두 그릇을 뜨지 않게 막는 시간(초).
        private const float AskSeconds = 1f;

        private IslandField _field;
        private InventoryWindow _bag;
        private IServedDish _dish;
        // 열 때 있던 요리. 다 먹으면 자리에서 없어지므로 그림과 이름을 따로 들고 있는다.
        private Meal _meal;
        private int _bowls, _openedFrame, _lastLeft;
        private float _shown, _emptyTime, _askedUntil;

        public bool IsOpen { get; private set; }

        internal static DishWindow Create(IslandField field)
        {
            var window = field.gameObject.AddComponent<DishWindow>();
            window._field = field;
            window.enabled = false;
            return window;
        }

        internal void Open(IServedDish dish)
        {
            _dish = dish;
            _meal = dish.Meal;
            _lastLeft = _meal.Left;
            _bowls = Mathf.Max(1, _meal.Bowls);
            _shown = _meal.Left / (float)_bowls;
            _emptyTime = 0f;
            _openedFrame = Time.frameCount;
            if (_bag == null) _bag = FindFirstObjectByType<InventoryWindow>();
            IsOpen = true;
            enabled = true;
            PlayerFocus.CursorNeeded = true;
        }

        internal void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            enabled = false;
            // 가방 키로 닫혔으면 막 열린 가방 창의 커서를 빼앗지 않는다.
            PlayerFocus.CursorNeeded = _bag != null && _bag.IsOpen;
        }

        private void OnDisable() => Close();

        // 남은 그릇 수. 다 비워졌거나 다른 요리로 바뀌었으면 0.
        private int Left
        {
            get
            {
                // 멀티에서는 상태를 받을 때마다 새로 만들어지므로 같은 요리인지 이름과 별로 본다.
                var meal = _dish.Meal;
                return meal != null && meal.Name == _meal.Name && meal.Stars == _meal.Stars ? meal.Left : 0;
            }
        }

        private void Update()
        {
            if (!IsOpen) return;
            var keys = Keyboard.current;
            bool fresh = Time.frameCount == _openedFrame;
            if (_dish.Gone || Taken() || !_field.CanStayAtDish || _bag != null && _bag.IsOpen
                || !fresh && keys != null && !PlayerFocus.Typing && (keys.escapeKey.wasPressedThisFrame || GameKeys.Pressed(GameAction.Bag) || HuntInput.MovePressed))
            {
                Close();
                return;
            }

            if (_dish.Meal != null) _field.WatchDish(_dish);
            // 지금 먹는 그릇은 이미 요리에서 떠냈으므로, 씹는 만큼만 줄어들게 더해 준다.
            float left = (Left + (1f - _field.BiteProgress)) / _bowls;
            if (left < _shown) _shown = Mathf.MoveTowards(_shown, left, ShrinkSpeed * Time.deltaTime);
            if (Left == 0 && !_field.EatingDish)
            {
                _emptyTime += Time.deltaTime;
                if (_emptyTime >= EmptySeconds) Close();
                return;
            }

            _emptyTime = 0f;
            if (!fresh && keys != null && !PlayerFocus.Typing && GameKeys.Pressed(GameAction.Interact)) Eat();
        }

        // 여러 그릇이 남아 있다가 한꺼번에 없어졌으면 다 먹은 것이 아니라 누가 들고 간 것이다.
        private bool Taken()
        {
            int left = Left;
            bool taken = left == 0 && _lastLeft > 1;
            _lastLeft = left;
            return taken;
        }

        private void Eat()
        {
            if (Left <= 0 || Time.unscaledTime < _askedUntil || _field.WhyNotStew() != null) return;
            _askedUntil = Time.unscaledTime + AskSeconds;
            _field.EatDish(_dish);
        }

        private void OnGUI()
        {
            if (!IsOpen || GameUi.Covered) return;
            GUI.depth = -8;
            float s = GameUi.Scale, w = 330 * s, h = 404 * s, pad = 18 * s;
            // 앉아 먹는 캐릭터와 요리가 가리지 않게 화면 오른쪽에 둔다.
            var box = new Rect(Screen.width * .5f + 110 * s, (Screen.height - h) * .42f, w, h);
            box.x = Mathf.Min(box.x, Screen.width - w - 12 * s);
            GameUi.Panel(box);
            float x = box.x + pad, cw = w - pad * 2, y = box.y + pad;
            GameUi.Text(new Rect(x, y, cw, 26 * s), _meal.Name, 17, _meal.Dish != null ? GameUi.Gold : GameUi.Paper, TextAnchor.MiddleCenter, true);
            y += 28 * s;

            float d = 214 * s;
            var picture = new Rect(box.center.x - d * .5f, y, d, d);
            if (Event.current.type == EventType.Repaint) DishIcons.DrawEaten(picture, _meal.ArtId, _shown);
            y += d + 4 * s;

            Dots(new Rect(x, y, cw, 14 * s), s);
            y += 20 * s;
            int left = Left;
            string line = "다 먹었어요";
            if (left > 0)
            {
                _meal.PerBowl(out float hunger, out float thirst);
                line = _meal.HasPoisonBerry && BerryLore.Known ? "독 열매가 들어 있다"
                    : "한 그릇에 체력 +" + Mathf.RoundToInt(_meal.Heal) + " 포만감 +" + Mathf.RoundToInt(hunger) + " 수분 +" + Mathf.RoundToInt(thirst);
            }
            else if (_field.EatingDish) line = "마지막 그릇이에요";
            GameUi.Text(new Rect(x, y, cw, 18 * s), line, 11, GameUi.Muted, TextAnchor.MiddleCenter);
            y += 26 * s;

            string no = _field.WhyNotStew();
            var button = new Rect(x, y, cw, 36 * s);
            if (_field.EatingDish) GameUi.ProgressBar(new Rect(x, y + 8 * s, cw, 20 * s), _field.BiteProgress, Color.white);
            else if (GameUi.Button(button, left > 0 && no != null ? no : "먹기", GameUi.ButtonKind.Primary, left > 0 && no == null)) Eat();
            GameUi.Text(new Rect(x, y + 38 * s, cw, 16 * s), "[E] 먹기   [Esc] 닫기", 10, GameUi.Muted, TextAnchor.MiddleCenter);
        }


        // 그릇마다 점 하나. 남은 그릇은 금색이다.
        private void Dots(Rect area, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            float d = 11 * s, gap = 7 * s, x = area.center.x - (_bowls * d + (_bowls - 1) * gap) * .5f;
            for (int i = 0; i < _bowls; i++)
                GameUi.Rounded(new Rect(x + i * (d + gap), area.y, d, d), i < Left ? GameUi.Gold : new Color(0, 0, 0, .45f), d * .5f);
        }
    }
}
