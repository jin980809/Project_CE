using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Shared.UI
{
    /// <summary>
    /// 화면 알림 한 곳(12-21 피드백: 생존·채집·건설·시설·지도 동기화 알림이 모양과 자리가 제각각이었다).
    /// 기능마다 Post(글자)만 부르면 모두 같은 알약(GameUi.Prompt)으로 같은 자리에 뜬다.
    /// 최대 3줄까지 위로 쌓이고(새 알림이 맨 아래), 같은 글자가 다시 오면 줄을 늘리지 않고 시간만 새로 센다.
    /// </summary>
    public static class GameNotice
    {
        /// <summary>보통 알림이 떠 있는 시간(초).</summary>
        public const float Seconds = 2.5f;

        const int MaxLines = 3;
        // 끝나기 전 이 시간 동안 흐려진다.
        const float FadeSeconds = .4f;

        struct Entry
        {
            public string Text, Key;
            public float Until;
        }

        static readonly List<Entry> entries = new List<Entry>();
        static Host host;

        /// <summary>
        /// 알림 한 줄을 띄운다. seconds를 비우면 2.5초.
        /// key를 주면 같은 key의 줄을 새 글자로 바꾼다(채집 "돌 +1" → "돌 +2"처럼 숫자만 바뀌는 알림이 줄을 늘리지 않게).
        /// </summary>
        public static void Post(string text, float seconds = Seconds, string key = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            EnsureHost();
            float until = Time.unscaledTime + Mathf.Max(.5f, seconds);
            for (int i = 0; i < entries.Count; i++)
            {
                bool same = entries[i].Text == text || (key != null && entries[i].Key == key);
                if (!same) continue;
                // 같은 알림이 이어서 오면(가방이 가득 찼어요 등) 맨 아래로 옮기고 시간만 늘린다.
                entries.RemoveAt(i);
                break;
            }
            entries.Add(new Entry { Text = text, Key = key, Until = until });
            while (entries.Count > MaxLines) entries.RemoveAt(0);
        }

        /// <summary>떠 있는 알림을 모두 지운다(씬을 나갈 때 등).</summary>
        public static void Clear() => entries.Clear();

        static void EnsureHost()
        {
            if (host != null) return;
            var go = new GameObject("GameNotice");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            host = go.AddComponent<Host>();
        }

        static void Hold(float seconds)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                entry.Until += seconds;
                entries[i] = entry;
            }
        }

        static void Draw()
        {
            float now = Time.unscaledTime;
            entries.RemoveAll(e => e.Until <= now);
            if (entries.Count == 0) return;
            float s = GameUi.Scale, size = 13, step = (size + 14) * s + 6 * s;
            // 캐릭터 발밑 조금 아래(예전 생존 알림 자리). 새 알림이 맨 아래, 예전 것은 위로 밀린다.
            float y = Screen.height * .64f + 15 * s;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                float alpha = Mathf.Clamp01((entries[i].Until - now) / FadeSeconds);
                GameUi.Prompt(new Vector2(Screen.width * .5f, y), entries[i].Text, size, alpha);
                y -= step;
            }
        }

        // 알림을 그릴 OnGUI가 필요해 처음 Post할 때 숨은 오브젝트를 하나 만든다(씬이 바뀌어도 유지).
        sealed class Host : MonoBehaviour
        {
            void OnGUI()
            {
                if (GameUi.Covered)
                {
                    // 로딩 화면에 가린 동안은 시간을 세지 않고, 걷힌 뒤에 보여 준다.
                    if (Event.current.type == EventType.Repaint) Hold(Time.unscaledDeltaTime);
                    return;
                }
                // 다른 HUD 위에 그린다.
                GUI.depth = -50;
                Draw();
            }
        }
    }
}
