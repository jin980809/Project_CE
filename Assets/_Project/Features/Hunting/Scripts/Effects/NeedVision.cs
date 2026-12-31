using ProjectCE.Features.Survival;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 탈수는 흐린 시야로, 허기는 어지러운 화면으로 보여 준다(12-23 사용자). 이 PC 생존자에게만 보인다.
    /// 60(NeedVisionBelow)에서 0으로 시작해 수치가 0에 가까울수록 점점 심해진다. 단계가 바뀔 때 갑자기 세지지 않게 단계가 아니라 수치로 정한다.
    /// 화면 위 글자·아이콘(HUD)은 카메라 뒤에 따로 그려지므로 흐려지지 않는다.
    /// </summary>
    internal sealed class NeedVision : System.IDisposable
    {
        // 가장 심할 때(수치 0)의 세기. 앞이 안 보이거나 조준을 못 할 만큼 세게 두지 않는다.
        const float BlurMost = .8f, BlurRadiusMin = .5f, BlurRadiusMost = 1.2f;
        const float RollMost = 3f, LensMost = .16f, DriftMost = .025f, FringeMost = .5f, ZoomMost = .04f;
        // 심해지는 것은 천천히, 먹거나 마시면 조금 빨리 돌아온다(초당).
        const float WorsenRate = .08f, RecoverRate = .4f;
        // 카메라에서 생존자까지가 이보다(m) 가까우면(1인칭 등) 이 거리로 본다.
        const float NearestFocus = 3f;

        readonly GameObject root;
        readonly VolumeProfile profile;
        readonly DepthOfField blur;
        readonly LensDistortion lens;
        readonly ChromaticAberration fringe;
        float thirst, hunger, sway;

        public NeedVision(Transform parent)
        {
            root = new GameObject("Need vision");
            root.transform.SetParent(parent, false);
            // 카메라가 보는 볼륨 레이어는 기본 레이어(0)다. 부모 레이어를 따라가지 않게 정해 둔다.
            root.layer = 0;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            blur = profile.Add<DepthOfField>(true);
            lens = profile.Add<LensDistortion>(true);
            fringe = profile.Add<ChromaticAberration>(true);
            var volume = root.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50;
            volume.sharedProfile = profile;
            Apply(0, 0, 0);
        }

        /// <summary>수치가 begin 아래로 얼마나 내려갔는지(0~1). 처음에는 거의 티가 나지 않게 제곱으로 키운다.</summary>
        internal static float Severity(float value, float begin)
        {
            float t = Mathf.InverseLerp(begin, 0, value);
            return t * t;
        }

        /// <summary>카메라가 자리를 잡은 뒤 매 프레임 부른다. show가 false면(기절·연출) 서서히 걷힌다.</summary>
        public void Tick(float dt, SurvivorVitals vitals, Camera view, Vector3 player, bool show)
        {
            float begin = vitals.Tuning.NeedVisionBelow;
            thirst = Approach(thirst, show ? Severity(vitals.Thirst.Current, begin) : 0, dt);
            hunger = Approach(hunger, show ? Severity(vitals.Hunger.Current, begin) : 0, dt);
            // 심할수록 조금 더 빨리 휘청인다. 박자가 다른 물결을 겹쳐 똑같이 되풀이되는 느낌을 없앤다.
            sway += dt * Mathf.Lerp(.6f, 1.1f, hunger);
            Apply(thirst, hunger, Vector3.Distance(view.transform.position, player));
            if (show && hunger > 0)
                view.transform.rotation *= Quaternion.Euler(0, 0, RollMost * hunger * (Mathf.Sin(sway) * .7f + Mathf.Sin(sway * 1.7f + 1.3f) * .3f));
        }

        static float Approach(float now, float want, float dt) => Mathf.MoveTowards(now, want, (want > now ? WorsenRate : RecoverRate) * dt);

        void Apply(float dry, float dizzy, float distance)
        {
            // 흐림: 생존자가 선 거리에서 BlurMost * dry만큼 흐려지고, 먼 곳은 더 흐리다. 쓰지 않을 때는 꺼서 비용을 없앤다.
            bool dim = dry > .001f;
            blur.active = dim;
            if (dim)
            {
                blur.mode.value = DepthOfFieldMode.Gaussian;
                blur.gaussianStart.value = 0;
                blur.gaussianEnd.value = Mathf.Max(distance, NearestFocus) / (BlurMost * dry);
                blur.gaussianMaxRadius.value = Mathf.Lerp(BlurRadiusMin, BlurRadiusMost, dry);
            }
            bool spin = dizzy > .001f;
            lens.active = fringe.active = spin;
            if (!spin) return;
            lens.intensity.value = LensMost * dizzy * Mathf.Sin(sway * .9f);
            lens.xMultiplier.value = .75f + .25f * Mathf.Sin(sway * 1.3f);
            lens.yMultiplier.value = .75f - .25f * Mathf.Sin(sway * 1.3f);
            lens.center.value = new Vector2(.5f + DriftMost * dizzy * Mathf.Sin(sway * .8f), .5f + DriftMost * dizzy * Mathf.Cos(sway * 1.1f));
            // 휘어지며 화면 가장자리 밖이 보이지 않게 조금 당긴다.
            lens.scale.value = 1 + ZoomMost * dizzy;
            fringe.intensity.value = FringeMost * dizzy * (.7f + .3f * Mathf.Sin(sway * 1.5f));
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root);
            if (profile == null) return;
            foreach (var part in profile.components) Object.Destroy(part);
            Object.Destroy(profile);
        }
    }
}
