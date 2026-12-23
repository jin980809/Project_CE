using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대에게 깔림(제압). 늑대가 덮치면 생존자는 쓰러진 자세로 눕고, 시점이 1인칭(누운 머리에서 늑대 얼굴을 올려다봄)으로 바뀌며
    // 화면 가장자리가 붉게 맥박친다. 늑대는 생존자 몸 위에서 얼굴 쪽을 보며 계속 물어뜯고, 스페이스바를 연타해 게이지를 채우면 밀쳐낸다.
    // 연타를 멈추면 게이지가 조금씩 줄어든다. 밀쳐진 늑대는 잠깐 휘청이다 다시 으르렁거리며 달려든다.
    //
    // 로컬 멀티: 늑대는 방장 PC에서만 판정한다.
    // - 방장 자신이 깔리면 여기서 바로 처리한다.
    // - 참가자가 깔리면 PeerPinChanged로 그 참가자 PC에 알리고(ApplyPeerPin), 물 때마다 PeerGored(밀기 없음)로 피해를 보낸다.
    //   참가자가 연타로 빠져나오면 PinEscapeRequested → 방장의 ApplyPinEscape가 늑대를 밀쳐낸다.
    // - 깔린 사람의 누운 자세는 활동(Faint) 동기화로, 늑대 동작은 AnimalPoses의 동작 값으로 다른 사람 화면에도 보인다.
    public sealed partial class IslandField
    {
        // 밀쳐내는 데 필요한 연타 수, 손을 놓았을 때 게이지가 줄어드는 속도(초당), 빠져나온 뒤 일어나는 동안 조작이 안 되는 시간.
        const int PinMashCount = 12;
        const float PinMashDecay = .3f, PinEscapeStun = .5f;
        // 1인칭 시점: 바뀌는 데 걸리는 시간, 머리 뼈에서 눈까지 높이, 화각, 물릴 때 흔들림 세기(도).
        const float PinViewSeconds = .3f, PinEyeLift = .1f, PinFov = 70, PinShakeDegrees = 3;

        /// <summary>방장 → 참가자: 이 자리(slot)의 참가자를 늑대(번호)가 깔았다(true) / 풀었다(false).</summary>
        public event Action<int, long, bool> PeerPinChanged;
        /// <summary>참가자 → 방장: 깔고 있던 늑대(번호)를 연타로 밀쳐냈다.</summary>
        public event Action<long> PinEscapeRequested;

        FieldWolf pinner;
        float pinFree, pinView, pinShake, pinMashFlash;
        Vector3 pinLook;
        // 방장: 참가자를 깔고 있는 늑대 → 그 참가자 자리.
        readonly Dictionary<FieldWolf, int> peerPins = new Dictionary<FieldWolf, int>();
        readonly List<FieldWolf> pinScratch = new List<FieldWolf>();
        // 1인칭 동안 숨기는 내 몸·손에 든 물건(그림자만 남김).
        Renderer[] selfRenderers;
        UnityEngine.Rendering.ShadowCastingMode[] selfShadows;
        bool selfHidden;
        Transform selfHead, selfHips;
        // 다 누웠을 때 머리·엉덩이 뼈 위치(생존자 기준 좌표). 기절 자세는 늘 같아서 한 번 재 두면, 다음부터는 쓰러지는 첫 순간부터
        // 카메라와 늑대가 최종 자리로 바로 간다. 처음 깔릴 때는 몸이 쓰러지는 정도(lying)를 따라 카메라가 내려간다.
        Vector3 lyingHead, lyingHips;
        bool lyingKnown;
        // 머리 뼈가 발에서 이 높이(m) 아래로 내려오면 다 누운 것으로 본다. LyingStart보다 높으면 아직 서 있는 것.
        const float LyingDone = .45f, LyingStart = 1.1f;
        static GUIStyle pinStyle;

        bool Pinned => pinner != null;

        /// <summary>
        /// 방장(혼자)의 늑대가 물기 직전에 부른다. target이 이 PC의 생존자거나 깔려 있지 않은 참가자면 제압을 시작하고 true.
        /// </summary>
        internal bool TryPin(FieldWolf wolf, Vector3 target)
        {
            if (RemoteWildlife || PinnedBy(wolf) || WallBetween(wolf.Body.position, target)) return false;
            if ((target - _player.position).sqrMagnitude < 1e-6f)
            {
                if (!CanBePinned()) return false;
                BeginPinned(wolf);
                return true;
            }
            foreach (var p in peers)
            {
                if ((p.Position - target).sqrMagnitude > 1e-6f) continue;
                if (p.Down || peerPins.ContainsValue(p.Slot)) return false;
                peerPins[wolf] = p.Slot;
                PeerPinChanged?.Invoke(p.Slot, wolf.NetId, true);
                return true;
            }
            return false;
        }

        bool CanBePinned() => !Pinned && !Health.Fainted && !swimming && !Airborne && !Picking;

        void BeginPinned(FieldWolf wolf)
        {
            pinner = wolf;
            pinFree = 0;
            pinShake = 1;
            pinLook = wolf.Nose;
            knock = Vector3.zero;
            stunned = 0;
            if (aiming) SetAiming(false);
            butchering = false;
            // 움찔 동작(IP_hit)은 틀지 않는다(12-16 사용자). 덮친 순간은 화면 흔들림(pinShake)으로 보인다.
        }

        /// <summary>이 늑대가 지금 누군가(나 또는 참가자)를 깔고 있으면 true.</summary>
        internal bool PinnedBy(FieldWolf wolf) => pinner == wolf || peerPins.ContainsKey(wolf);

        /// <summary>
        /// 늑대가 올라설 자리: face는 깔린 사람 얼굴 바로 아래 지면, body는 엉덩이 → 머리 방향(수평).
        /// 뼈를 모르면 false(늑대가 덮친 방향을 그대로 쓴다).
        /// </summary>
        internal bool PinTarget(FieldWolf wolf, out Vector3 feet, out Vector3 face, out Vector3 bodyAxis)
        {
            feet = face = bodyAxis = Vector3.zero;
            if (pinner == wolf)
            {
                feet = _player.position;
                if (lyingKnown)
                    return BodyAxis(_player.TransformPoint(lyingHead), _player.TransformPoint(lyingHips), feet, out face, out bodyAxis);
                return BodyAxis(SelfHead(), SelfHips(), feet, out face, out bodyAxis);
            }
            if (!peerPins.TryGetValue(wolf, out int slot)) return false;
            foreach (var p in peers)
                if (p.Slot == slot)
                {
                    feet = p.Position;
                    return p.Head != Vector3.zero && p.Hips != Vector3.zero && BodyAxis(p.Head, p.Hips, feet, out face, out bodyAxis);
                }
            return false;
        }

        static bool BodyAxis(Vector3 head, Vector3 hips, Vector3 feet, out Vector3 face, out Vector3 axis)
        {
            face = axis = Vector3.zero;
            var d = head - hips; d.y = 0;
            if (d.sqrMagnitude < .04f) return false;
            axis = d.normalized;
            face = new Vector3(head.x, feet.y, head.z);
            return true;
        }

        static bool BodyAxis(Transform head, Transform hips, Vector3 feet, out Vector3 face, out Vector3 axis)
        {
            face = axis = Vector3.zero;
            return head && hips && BodyAxis(head.position, hips.position, feet, out face, out axis);
        }

        Transform SelfHead() => selfHead ? selfHead : selfHead = SurvivorBody.Bone(_player.GetChild(0), "Head");
        Transform SelfHips() => selfHips ? selfHips : selfHips = SurvivorBody.Bone(_player.GetChild(0), "Hips");

        /// <summary>깔린 사람을 물어뜯음: 넉백 없이 피해와 흔들림만. 참가자면 그 PC에 피해를 보낸다.</summary>
        internal void PinBite(FieldWolf wolf, float damage)
        {
            if (pinner == wolf)
            {
                pinShake = 1;
                bool wasBleeding = Vitals.Bleeding;
                if (!Vitals.TakeDamage(damage, wolf.Body.position, canBleed: true)) return;
                RememberHurt("늑대(깔고 물어뜯음)", damage);
                if (!wasBleeding && Vitals.Bleeding) camp.Notify("피를 흘리고 있어요! " + TreatHint().Trim());
            }
            else if (peerPins.TryGetValue(wolf, out int slot))
                PeerGored?.Invoke(slot, wolf.Body.position, Vector3.zero, damage);
        }

        /// <summary>참가자: 방장이 늑대(번호)가 나를 깔았다고/풀었다고 알려 왔다.</summary>
        public void ApplyPeerPin(long wolfId, bool on)
        {
            if (!on)
            {
                if (pinner != null && pinner.NetId == wolfId) ClearPin();
                return;
            }
            if (!netAnimals.TryGetValue(wolfId, out var animal) || !(animal is FieldWolf wolf) || wolf.Dead) return;
            if (Pinned || Health.Fainted)
            {
                // 이미 깔려 있거나 기절했으면 바로 빠져나온 것으로 알린다(방장 쪽 늑대가 붙잡혀 있지 않게).
                PinEscapeRequested?.Invoke(wolfId);
                return;
            }
            BeginPinned(wolf);
        }

        /// <summary>방장: 참가자(slot)가 늑대(번호)를 연타로 밀쳐냈다.</summary>
        public void ApplyPinEscape(int slot, long wolfId)
        {
            if (!netAnimals.TryGetValue(wolfId, out var animal) || !(animal is FieldWolf wolf)) return;
            if (!peerPins.TryGetValue(wolf, out int pinnedSlot) || pinnedSlot != slot) return;
            peerPins.Remove(wolf);
            var away = wolf.Body.position;
            foreach (var p in peers)
                if (p.Slot == slot) away -= p.Position;
            wolf.ReleasePin(true, Flat(away));
        }

        void ClearPin()
        {
            pinner = null;
            pinFree = 0;
        }

        // 방장: 깔린 참가자가 기절했거나 나갔거나, 늑대가 죽었으면 푼다.
        void UpdatePeerPins()
        {
            if (peerPins.Count == 0) return;
            pinScratch.Clear();
            foreach (var pair in peerPins)
            {
                bool present = false, down = false;
                foreach (var p in peers)
                    if (p.Slot == pair.Value)
                    {
                        present = true;
                        down = p.Down;
                    }
                if (pair.Key.Dead || !wolves.Contains(pair.Key) || !present || down) pinScratch.Add(pair.Key);
            }
            foreach (var wolf in pinScratch)
            {
                int slot = peerPins[wolf];
                peerPins.Remove(wolf);
                PeerPinChanged?.Invoke(slot, wolf.NetId, false);
                if (!wolf.Dead && wolves.Contains(wolf)) wolf.ReleasePin(false, Vector3.zero);
            }
        }

        // Update에서 조작을 막기 전에 부른다.
        void UpdatePin(float dt)
        {
            if (!RemoteWildlife) UpdatePeerPins();
            pinView = Mathf.MoveTowards(pinView, Pinned ? 1 : 0, dt / PinViewSeconds);
            pinShake = Mathf.MoveTowards(pinShake, 0, dt * 4);
            pinMashFlash = Mathf.MoveTowards(pinMashFlash, 0, dt * 6);
            if (!Pinned) return;
            LearnLying();
            var wolf = pinner;
            // 늑대가 죽었거나(다른 사람이 쐈음) 사라졌거나, 생존자가 기절하면 풀린다.
            if (wolf.Dead || !wolves.Contains(wolf) || Health.Fainted)
            {
                ClearPin();
                if (RemoteWildlife) PinEscapeRequested?.Invoke(wolf.NetId);
                else if (!wolf.Dead && wolves.Contains(wolf)) wolf.ReleasePin(false, Vector3.zero);
                return;
            }
            // 늑대의 눈(주둥이 조금 위)을 본다.
            pinLook = Vector3.Lerp(pinLook, wolf.Nose + Vector3.up * .08f, 1 - Mathf.Exp(-10 * dt));

            pinFree = Mathf.Max(0, pinFree - PinMashDecay * dt);
            if (Application.isFocused && HuntInput.JumpPressed)
            {
                pinFree += 1f / PinMashCount;
                pinMashFlash = 1;
            }
            if (pinFree < 1) return;
            ClearPin();
            stunned = PinEscapeStun;
            if (RemoteWildlife) PinEscapeRequested?.Invoke(wolf.NetId);
            else wolf.ReleasePin(true, Flat(wolf.Body.position - _player.position));
            camp.Notify("늑대를 밀쳐냈어요!");
        }

        // 깔려서 다 누웠으면 그 자세의 머리·엉덩이 위치를 기억한다(기절 자세는 늘 같다).
        void LearnLying()
        {
            var head = SelfHead();
            var hips = SelfHips();
            if (!head || !hips || head.position.y - _player.position.y > LyingDone) return;
            var d = head.position - hips.position; d.y = 0;
            if (d.sqrMagnitude < .04f) return;
            lyingHead = _player.InverseTransformPoint(head.position);
            lyingHips = _player.InverseTransformPoint(hips.position);
            lyingKnown = true;
        }

        // 몸이 얼마나 누웠는지(0 서 있음 ~ 1 다 누움). 누운 자세를 이미 알면 1.
        float Lying(Transform head)
        {
            if (lyingKnown) return 1;
            if (!head) return 1;
            return Mathf.InverseLerp(LyingStart, LyingDone, head.position.y - _player.position.y);
        }

        // LateUpdate에서 평소 카메라를 정한 뒤 부른다. 깔린 정도(pinView)만큼 누운 머리(눈) 위치로 옮겨 늑대 얼굴을 본다.
        void ApplyPinView(float dt)
        {
            if (pinView <= 0 || cam == null)
            {
                HideSelf(false);
                return;
            }
            var view = cam.View.transform;
            var head = SelfHead();
            // 서 있는 머리 높이에서 내려다보지 않게: 몸이 누운 만큼만 3인칭에서 눈 위치로 옮긴다.
            float k = Mathf.SmoothStep(0, 1, pinView) * Mathf.SmoothStep(0, 1, Lying(head));
            // 카메라가 눈 쪽으로 반 넘게 왔을 때부터 몸을 숨긴다(3인칭에서 쓰러지는 모습은 보이게).
            HideSelf(k > .5f);
            if (k <= 0) return;
            Vector3 eye, top;
            if (lyingKnown)
            {
                eye = _player.TransformPoint(lyingHead) + Vector3.up * PinEyeLift;
                BodyAxis(_player.TransformPoint(lyingHead), _player.TransformPoint(lyingHips), _player.position, out _, out top);
            }
            else
            {
                eye = head ? head.position + Vector3.up * PinEyeLift : _player.position + Vector3.up * .35f;
                if (!BodyAxis(head, SelfHips(), _player.position, out _, out top)) top = Flat(_player.forward);
            }
            var look = pinLook - eye;
            if (look.sqrMagnitude < 1e-4f) look = Vector3.up;
            // 누워서 위를 보므로 화면 위쪽은 머리 너머(엉덩이 → 머리) 방향. 세계 위쪽을 쓰면 거의 수직으로 볼 때 화면이 마구 돈다.
            if (Vector3.Cross(look, top).sqrMagnitude < 1e-4f) top = Vector3.up;
            var rotation = Quaternion.LookRotation(look, top);
            if (pinShake > 0)
            {
                float a = PinShakeDegrees * pinShake;
                rotation *= Quaternion.Euler(UnityEngine.Random.Range(-a, a), UnityEngine.Random.Range(-a, a), UnityEngine.Random.Range(-a, a) * .5f);
            }
            view.SetPositionAndRotation(Vector3.Lerp(view.position, eye, k), Quaternion.Slerp(view.rotation, rotation, k));
            cam.View.fieldOfView = Mathf.Lerp(cam.View.fieldOfView, PinFov, k);
        }

        // 1인칭 동안 내 몸과 손에 든 것을 그리지 않는다(그림자는 남김). 눈이 몸 안에 있어서 팔·창이 화면을 가리기 때문.
        void HideSelf(bool hide)
        {
            if (hide == selfHidden) return;
            if (hide)
            {
                selfRenderers = _player.GetComponentsInChildren<Renderer>();
                selfShadows = new UnityEngine.Rendering.ShadowCastingMode[selfRenderers.Length];
                for (int i = 0; i < selfRenderers.Length; i++)
                {
                    selfShadows[i] = selfRenderers[i].shadowCastingMode;
                    selfRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                }
            }
            else if (selfRenderers != null)
            {
                for (int i = 0; i < selfRenderers.Length; i++)
                    if (selfRenderers[i]) selfRenderers[i].shadowCastingMode = selfShadows[i];
                selfRenderers = null;
            }
            selfHidden = hide;
        }

        // 깔린 동안: 붉게 맥박치는 화면 가장자리, 가운데 아래 연타 안내와 밀쳐내기 게이지.
        void DrawPinOverlay(float unit)
        {
            if (pinView <= .001f) return;
            if (blurEdge == null) blurEdge = MakeEdgeTexture(64);
            var before = GUI.color;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            float pulse = .5f + .5f * Mathf.Sin(Time.time * 7);
            GUI.color = new Color(.7f, 0, 0, pinView * (.3f + .2f * pulse));
            GUI.DrawTexture(screen, blurEdge);
            // 물리는 순간 화면 전체가 살짝 붉게 번쩍인다.
            if (pinShake > 0)
            {
                GUI.color = new Color(.8f, 0, 0, pinView * .12f * pinShake);
                GUI.DrawTexture(screen, Texture2D.whiteTexture);
            }
            if (!Pinned)
            {
                GUI.color = before;
                return;
            }

            if (pinStyle == null) pinStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, font = ProjectCE.Shared.UI.GameUi.BoldFont };
            pinStyle.fontSize = Mathf.RoundToInt(24 * unit * (1 + .12f * pinMashFlash));
            float width = 320 * unit, height = 16 * unit;
            var bar = new Rect((Screen.width - width) * .5f, Screen.height * .7f, width, height);
            var label = new Rect(0, bar.y - 42 * unit, Screen.width, 34 * unit);
            const string Text = "[스페이스바] 연타해서 밀쳐내기!";
            GUI.color = before;
            pinStyle.normal.textColor = new Color(0, 0, 0, .8f);
            GUI.Label(new Rect(label.x + 2 * unit, label.y + 2 * unit, label.width, label.height), Text, pinStyle);
            pinStyle.normal.textColor = Color.Lerp(new Color(1, .88f, .82f), Color.white, pinMashFlash);
            GUI.Label(label, Text, pinStyle);

            float edge = 3 * unit;
            GUI.color = new Color(0, 0, 0, .75f);
            GUI.DrawTexture(new Rect(bar.x - edge, bar.y - edge, bar.width + edge * 2, bar.height + edge * 2), Texture2D.whiteTexture);
            GUI.color = new Color(.25f, .05f, .05f, .9f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = Color.Lerp(new Color(1, .55f, .2f), Color.white, pinMashFlash * .6f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(pinFree), bar.height), Texture2D.whiteTexture);
            GUI.color = before;
        }
    }
}
