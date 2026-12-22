using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Core
{
    /// <summary>
    /// <see cref="GimmickCutscene"/> 장면을 실제로 재생한다. 게임 카메라(사냥 FollowCamera)가 매 프레임 자기 상태로 자리를 잡은 뒤
    /// 이 컴포넌트가 가장 늦게(LateUpdate, 실행 순서 32000) 카메라를 덮어쓴다. 게임 카메라는 카메라 자리를 읽지 않고 자기 값으로 다시 놓으므로
    /// 연출이 끝나면 그대로 돌아온다. 들어가고 나올 때는 BlendSeconds 동안 부드럽게 옮긴다.
    /// 시간은 멈춰 있을 수 있어 늘 unscaledDeltaTime으로 센다.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class GimmickCutscenePlayer : MonoBehaviour
    {
        // 게임 카메라 ↔ 연출, 컷 ↔ 컷 사이를 옮기는 시간(초).
        const float BlendSeconds = .7f, CutBlendSeconds = .5f;
        // 화면 위아래 검은 띠 높이(화면 높이 비율).
        const float BarShare = .09f;

        static GimmickCutscenePlayer instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        readonly Queue<(GimmickCutscene.Shot[] shots, bool skippable)> queue = new Queue<(GimmickCutscene.Shot[], bool)>();
        GimmickCutscene.Shot[] shots;
        bool skippable;
        int index;
        float shotTime, outTime = -1, bars;
        float savedScale = 1, savedFov;
        Vector3 fromPos, lastPos, shotSide;
        Quaternion fromRot, lastRot;
        float fromFov;
        GUIStyle captionStyle, hintStyle;

        internal static GimmickCutscenePlayer Ensure()
        {
            if (instance != null) return instance;
            instance = new GameObject("Gimmick cutscene").AddComponent<GimmickCutscenePlayer>();
            return instance;
        }

        internal void Enqueue(GimmickCutscene.Shot[] list, bool canSkip) => queue.Enqueue((list, canSkip));

        const float SkipGrace = .4f;
        float beganAt;

        void Begin()
        {
            var (list, canSkip) = queue.Dequeue();
            shots = list;
            skippable = canSkip;
            index = 0;
            beganAt = Time.unscaledTime;
            shotTime = 0;
            outTime = -1;
            GimmickCutscene.Playing = true;
            // 혼자면 시간을 멈춰 짐승·출혈로부터 지킨다. 멀티면 멈추지 않는다(방장이 멈추면 모두의 짐승이 멈춤). 대신 Protecting으로 나만 보호.
            GimmickCutscene.Frozen = !GimmickCutscene.Online;
            if (GimmickCutscene.Frozen)
            {
                savedScale = Time.timeScale;
                Time.timeScale = 0;
            }
            var cam = Camera.main;
            if (cam != null)
            {
                fromPos = lastPos = cam.transform.position;
                fromRot = lastRot = cam.transform.rotation;
                fromFov = savedFov = cam.fieldOfView;
            }
            shotSide = SideOf(shots[0]);
        }

        void End()
        {
            shots = null;
            GimmickCutscene.Playing = false;
            if (GimmickCutscene.Frozen) Time.timeScale = savedScale;
            GimmickCutscene.Frozen = false;
        }

        // 컷을 보는 쪽(수평 단위 벡터): 정한 쪽이 있으면 그쪽, 없으면 내 생존자(없으면 지금 카메라) 쪽에서.
        Vector3 SideOf(GimmickCutscene.Shot shot)
        {
            Vector3 side;
            if (shot.From.HasValue) side = shot.From.Value;
            else
            {
                var focus = shot.Focus != null ? shot.Focus() : Vector3.zero;
                var viewer = GimmickCutscene.PlayerPosition ?? lastPos;
                side = viewer - focus;
            }
            side.y = 0;
            return side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.back;
        }

        void Update()
        {
            if (shots == null && outTime < 0 && queue.Count > 0) Begin();
            if (shots == null) return;
            // 막 시작한 순간 눌린 Space(뛰던 중)로 바로 건너뛰지 않게 잠깐은 받지 않는다.
            if (skippable && Time.unscaledTime - beganAt > SkipGrace && Keyboard.current != null && (GameKeys.Pressed(GameAction.Jump) || Keyboard.current.escapeKey.wasPressedThisFrame))
                index = shots.Length;
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var cam = Camera.main;
            bars = Mathf.MoveTowards(bars, shots != null ? 1 : 0, dt / BlendSeconds);
            if (shots == null)
            {
                // 게임 카메라로 돌아가는 중: 게임 카메라가 이번 프레임 잡은 자리로 부드럽게.
                if (outTime < 0 || cam == null) return;
                outTime += dt;
                float back = Smooth(outTime / BlendSeconds);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(lastPos, cam.transform.position, back), Quaternion.Slerp(lastRot, cam.transform.rotation, back));
                cam.fieldOfView = Mathf.Lerp(fromFov, cam.fieldOfView, back);
                if (back >= 1) outTime = -1;
                return;
            }
            if (index >= shots.Length)
            {
                End();
                outTime = 0;
                fromFov = cam != null ? cam.fieldOfView : savedFov;
                return;
            }
            var shot = shots[index];
            shotTime += dt;
            if (shotTime >= shot.Seconds)
            {
                // 다음 컷: 지금 자리에서 옮겨 간다.
                index++;
                shotTime = 0;
                fromPos = lastPos;
                fromRot = lastRot;
                if (index < shots.Length) shotSide = SideOf(shots[index]);
                return;
            }
            if (cam == null) return;
            float progress = shotTime / Mathf.Max(.01f, shot.Seconds);
            // 좁혀 들어가는 컷: 시선·거리·높이를 처음 값에서 끝 값으로 부드럽게 옮긴다.
            float push = Smooth(progress);
            var focus = shot.Focus != null ? shot.Focus() : lastPos;
            if (shot.FocusEnd != null) focus = Vector3.Lerp(focus, shot.FocusEnd(), push);
            float distance = shot.DistanceEnd > 0 ? Mathf.Lerp(shot.Distance, shot.DistanceEnd, push) : shot.Distance;
            float height = shot.HeightEnd > 0 ? Mathf.Lerp(shot.Height, shot.HeightEnd, push) : shot.Height;
            float turn = shot.Orbit * (progress - .5f);
            var side = Quaternion.Euler(0, turn, 0) * shotSide;
            var eye = shot.Eye != null
                ? (shot.EyeEnd != null ? Vector3.Lerp(shot.Eye(), shot.EyeEnd(), push) : shot.Eye())
                : focus + side * distance + Vector3.up * height;
            var look = Quaternion.LookRotation(focus - eye, Vector3.up);
            float blend = Smooth(shotTime / (index == 0 ? BlendSeconds : CutBlendSeconds));
            lastPos = Vector3.Lerp(fromPos, eye, blend);
            lastRot = Quaternion.Slerp(fromRot, look, blend);
            cam.transform.SetPositionAndRotation(lastPos, lastRot);
            cam.fieldOfView = Mathf.Lerp(fromFov, 50f, blend);
        }

        static float Smooth(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));

        void OnGUI()
        {
            if (bars <= 0 || Event.current.type != EventType.Repaint) return;
            // HUD보다 위에 그린다.
            GUI.depth = -100;
            float h = Screen.height * BarShare * Smooth(bars);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, h), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - h, Screen.width, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (shots == null || index >= shots.Length) return;
            float unit = Mathf.Max(1, Screen.height / 720f);
            captionStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            hintStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight };
            captionStyle.fontSize = Mathf.RoundToInt(20 * unit);
            hintStyle.fontSize = Mathf.RoundToInt(14 * unit);
            var caption = shots[index].Caption;
            if (!string.IsNullOrEmpty(caption)) GUI.Label(new Rect(0, Screen.height - h, Screen.width, h), caption, captionStyle);
            if (skippable) GUI.Label(new Rect(0, Screen.height - h, Screen.width - 24 * unit, h), "[" + GameKeys.Name(GameAction.Jump) + "] 건너뛰기", hintStyle);
        }

        void OnDestroy()
        {
            // 장면이 바뀌어 사라지면 멈춘 시간을 되돌린다.
            if (instance == this) instance = null;
            if (shots != null) End();
        }
    }
}
