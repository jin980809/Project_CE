using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 섬의 덤불(지형 나무로 심은 Bush 프로토타입)에서 열매를 딴 기록과 가지·풀을 꺾은 기록(12-10).
    /// 맨손으로 좌클릭하면 IslandField가 조준점이 열매 송이(AimsAtBerries)·덤불 몸통(AimsAtBush) 중 무엇을 가리키는지 묻는다.
    /// 덤불은 지형 나무라 콜라이더도 오브젝트도 없어서, 지형 데이터에서 위치를 읽고 크기는 프리팹 모델에서 잰다.
    /// 딴 덤불은 RegrowSeconds 뒤에 다시 열린다. 저장하지 않으므로 씬을 다시 열면 모두 열려 있다.
    ///
    /// 열매가 열리는 덤불(12-08): 모든 덤불이 아니라 FruitChance만큼만 열린다. 어느 덤불인지는 덤불 위치로 정하는데,
    /// 덤불 위치는 섬 시드로 정해지므로 같은 시드면 모든 PC에서 같은 덤불이 열린다(따로 보내지 않음).
    /// 열린 덤불에는 빨간 열매 모양을 얹고, 따면 사라졌다가 다시 열릴 때 보인다.
    /// 로컬 멀티에서 누가 땄는지는 IslandField(Net)가 방장에게 물어서 맞춘다(PickKey로 적용).
    ///
    /// 흰 아웃라인(12-10, Highlight): 가리킨 덤불은 같은 프리팹 사본 두 벌(가림막·윤곽, Hunting/Outline 셰이더)을 그 자리에 겹쳐
    /// 바깥 테두리만 그린다. 가리킨 열매는 열매 렌더러에 같은 두 재질을 덧붙인다.
    /// </summary>
    public sealed class BerryBushes
    {
        // 다시 열리는 시간과 열매가 열리는 덤불 비율. 기획 수치표에 없는 값이라 IslandField 인스펙터에서 정한다(12-08 "우선 60%·5분").
        public readonly float RegrowSeconds, FruitChance;

        public BerryBushes(float fruitChance = .6f, float regrowSeconds = 300f)
        {
            FruitChance = Mathf.Clamp01(fruitChance);
            RegrowSeconds = Mathf.Max(1f, regrowSeconds);
        }
        // 열매 모양을 다시 맞추는 간격(초). 다시 열리는 것은 분 단위라 자주 볼 필요가 없다.
        const float ShowInterval = .5f;
        static readonly Color BerryColor = new Color(.72f, .08f, .12f), BerryShine = new Color(.9f, .2f, .22f);
        // 열매 한 알 크기(m). 덤불 크기와 상관없이 같다.
        const float BerrySize = .08f, BerrySmall = .065f;
        // 모델을 못 잴 때의 덤불 반지름·높이 = 지형 나무 크기 × 이 값(m).
        const float FallbackRadius = .45f, FallbackHeight = .9f;
        // 모델에서 잰 가로 크기 중 이만큼을 덤불 몸통으로 본다. 잎은 네모 판에 그린 그림이라 판 끝은 비어 있다(12-10 화면으로 맞춤).
        const float RadiusShare = .6f;
        // 프리팹 이름이 이것으로 시작하는 지형 나무를 덤불로 본다(WorldGen의 Bush1~3).
        const string BushPrefix = "Bush";

        struct Bush
        {
            public Vector3 center;
            public float radius, height, yaw;
            public int prototype;
            public Vector3 scale;
        }

        readonly List<Bush> list = new List<Bush>();
        // 덤불 위치(반올림) → 다시 열리는 시각. 섬을 다시 만들어 순서가 바뀌어도 같은 덤불을 찾게 위치로 기억한다.
        readonly Dictionary<Vector3Int, float> pickedUntil = new Dictionary<Vector3Int, float>();
        Terrain source;
        int sourceCount = -1;
        GameObject[] prototypePrefabs = new GameObject[0];
        // 열매 모양(열리는 덤불마다 하나, 덤불 번호 순서. 열리지 않는 덤불은 null).
        readonly List<GameObject> fruit = new List<GameObject>();
        readonly Dictionary<Vector3Int, int> indexOf = new Dictionary<Vector3Int, int>();
        // 덤불 크기(반지름·높이 0.1m 단위)마다 열매 송이 모양 하나.
        readonly Dictionary<Vector2Int, Mesh> berryMeshes = new Dictionary<Vector2Int, Mesh>();
        Transform fruitRoot;
        float nextShow;
        bool shapesDirty;

        /// <summary>position에서 덤불 가장자리까지 reach(m) 안인 가장 가까운 덤불 번호. 없으면 -1.</summary>
        public int Find(Vector3 position, float reach)
        {
            Refresh();
            int best = -1;
            float bestGap = reach;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (position.y < b.center.y - 3f || position.y > b.center.y + b.height + 3f) continue;
                float dx = b.center.x - position.x, dz = b.center.z - position.z;
                float gap = Mathf.Sqrt(dx * dx + dz * dz) - b.radius;
                if (gap > bestGap) continue;
                bestGap = gap;
                best = i;
            }
            return best;
        }

        public Vector3 Center(int bush) => list[bush].center;
        public float Radius(int bush) => list[bush].radius;
        public bool Ready(int bush) => Bears(bush) && RegrowLeft(bush) <= 0;

        /// <summary>이 덤불에 열매가 열리는지(덤불 위치로 정해서 모든 PC가 같다).</summary>
        public bool Bears(int bush) => Hash01(Key(bush)) < FruitChance;

        /// <summary>네트워크로 주고받는 덤불 이름(위치를 반올림한 값).</summary>
        public Vector3Int KeyOf(int bush) => Key(bush);

        /// <summary>그 이름의 덤불 번호. 없으면 -1.</summary>
        public int IndexOf(Vector3Int key)
        {
            Refresh();
            return indexOf.TryGetValue(key, out int i) ? i : -1;
        }

        /// <summary>다른 PC에서 딴 덤불을 적용한다(left초 뒤 다시 열림).</summary>
        public void PickKey(Vector3Int key, float left)
        {
            pickedUntil[key] = Time.time + Mathf.Max(0, left);
            nextShow = 0;
        }

        /// <summary>지금 비어 있는 덤불과 다시 열리기까지 남은 시간(늦게 들어온 사람에게 보냄).</summary>
        public void CollectPicked(List<Vector3Int> keys, List<float> lefts)
        {
            keys.Clear();
            lefts.Clear();
            foreach (var pair in pickedUntil)
            {
                float left = pair.Value - Time.time;
                if (left <= 0) continue;
                keys.Add(pair.Key);
                lefts.Add(left);
            }
        }

        /// <summary>매 프레임: 섬이 바뀌었으면 열매 모양을 다시 만들고, 가끔 딴 덤불·다시 열린 덤불의 모양을 맞춘다.</summary>
        public void Tick(Transform parent, Material paint)
        {
            Refresh();
            if (shapesDirty) BuildShapes(parent, paint);
            if (Time.time < nextShow) return;
            nextShow = Time.time + ShowInterval;
            for (int i = 0; i < fruit.Count; i++)
            {
                var shape = fruit[i];
                if (shape == null) continue;
                bool show = RegrowLeft(i) <= 0;
                if (shape.activeSelf != show) shape.SetActive(show);
            }
        }

        public void Dispose()
        {
            Highlight(-1, false);
            ClearShapes();
            foreach (var mesh in berryMeshes.Values) if (mesh) Object.Destroy(mesh);
            berryMeshes.Clear();
            if (fruitRoot) Object.Destroy(fruitRoot.gameObject);
            DisposeOutline();
        }

        // 그 크기 덤불의 열매 송이(위쪽 바깥에 빙 둘러 붙임). 알 크기는 덤불 크기와 상관없이 같다.
        Mesh BerryMesh(float radius, float height)
        {
            var size = new Vector2Int(Mathf.RoundToInt(radius * 10), Mathf.RoundToInt(height * 10));
            if (berryMeshes.TryGetValue(size, out var mesh) && mesh) return mesh;
            var s = new TreeCritters.Sculpt();
            var stretch = new Vector3(size.x * .1f, size.y * .1f, size.x * .1f);
            for (int i = 0; i < 9; i++)
            {
                var at = Vector3.Scale(BerryPoint(i), stretch);
                s.Blob(at, Vector3.one * BerrySize, i % 3 == 0 ? BerryShine : BerryColor, 5, 3);
                s.Blob(at + new Vector3(.06f, -.035f, .025f), Vector3.one * BerrySmall, BerryColor, 5, 3);
            }
            mesh = s.Build("Berries");
            berryMeshes[size] = mesh;
            return mesh;
        }

        static Quaternion BerryTurn(int bush) => Quaternion.Euler(0, (bush * 47) % 360, 0);

        void BuildShapes(Transform parent, Material paint)
        {
            shapesDirty = false;
            Highlight(-1, false);
            ClearShapes();
            if (paint == null) return;
            if (fruitRoot == null)
            {
                fruitRoot = new GameObject("Berries").transform;
                fruitRoot.SetParent(parent, false);
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (!Bears(i))
                {
                    fruit.Add(null);
                    continue;
                }
                var b = list[i];
                var go = new GameObject("Berries " + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(fruitRoot, false);
                go.transform.SetPositionAndRotation(b.center, BerryTurn(i));
                go.GetComponent<MeshFilter>().sharedMesh = BerryMesh(b.radius, b.height);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = paint;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(RegrowLeft(i) <= 0);
                fruit.Add(go);
            }
        }

        void ClearShapes()
        {
            foreach (var go in fruit) if (go) Object.Destroy(go);
            fruit.Clear();
        }

        // 덤불 이름 → 0~1. 같은 덤불이면 어느 PC에서나 같은 값.
        static float Hash01(Vector3Int k)
        {
            unchecked
            {
                uint h = (uint)k.x * 73856093u ^ (uint)k.y * 19349663u ^ (uint)k.z * 83492791u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        // ---- 조준 (12-10): 맨손 좌클릭은 열매 송이를 가리키면 열매 따기, 덤불 몸통을 가리키면 가지·풀 꺾기.

        // 열매 송이 하나를 가리킨 것으로 보는 거리(m). 알 크기(.08)보다 넉넉하게.
        const float BerryAim = .3f;
        // 덤불 몸통(타원체)을 이만큼 키워서 본다(가장자리를 겨눠도 되게).
        const float BodyMargin = 1.15f;

        Vector3 BerryAt(int bush, int i)
        {
            var b = list[bush];
            return b.center + BerryTurn(bush) * Vector3.Scale(BerryPoint(i), new Vector3(b.radius, b.height, b.radius));
        }

        /// <summary>ray가 이 덤불의 열매 송이를 가리키는지(열매가 보일 때만). 가리키면 그 거리(m)를 돌려준다.</summary>
        public bool AimsAtBerries(int bush, Ray ray, float range, out float distance)
        {
            distance = float.MaxValue;
            if (!Ready(bush)) return false;
            for (int i = 0; i < 9; i++)
            {
                var at = BerryAt(bush, i);
                float along = Vector3.Dot(at - ray.origin, ray.direction);
                if (along < 0 || along > range) continue;
                if ((ray.GetPoint(along) - at).sqrMagnitude > BerryAim * BerryAim) continue;
                distance = Mathf.Min(distance, along);
            }
            return distance < float.MaxValue;
        }

        /// <summary>ray가 이 덤불 몸통(땅 위 반쪽 타원체로 봄)을 지나는지. 지나면 들어가는 거리(m).</summary>
        public bool AimsAtBush(int bush, Ray ray, float range, out float distance)
        {
            distance = float.MaxValue;
            var b = list[bush];
            // 높이를 반지름에 맞춰 눌러 공으로 바꿔 잰다.
            float rx = b.radius * BodyMargin, ry = Mathf.Max(.3f, b.height * .6f) * BodyMargin;
            var squash = new Vector3(1, rx / ry, 1);
            var center = b.center + Vector3.up * (b.height * .4f);
            var origin = Vector3.Scale(ray.origin - center, squash);
            var dir = Vector3.Scale(ray.direction, squash);
            float scale = dir.magnitude;
            if (scale < 1e-5f) return false;
            dir /= scale;
            float along = -Vector3.Dot(origin, dir);
            float gap2 = (origin + dir * along).sqrMagnitude;
            if (gap2 > rx * rx) return false;
            float enter = (along - Mathf.Sqrt(rx * rx - gap2)) / scale;
            float leave = (along + Mathf.Sqrt(rx * rx - gap2)) / scale;
            if (leave < 0 || enter > range) return false;
            distance = Mathf.Max(0, enter);
            return true;
        }

        // 열매 송이 자리(덤불 반지름·높이 1 기준, 덤불이 돌기 전). 높이의 35~80%, 그 높이의 덤불 겉면 근처.
        static Vector3 BerryPoint(int i)
        {
            float a = i * 2.39996f, h = .35f + .45f * ((i * 37) % 9) / 8f;
            float r = Mathf.Sqrt(Mathf.Max(0, 1 - h * h * .6f)) * .9f;
            return new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
        }

        // ---- 흰 아웃라인 (12-10)

        // 윤곽 두께(1080p 기준 픽셀)와 색.
        const float OutlineWidth = 3f;
        static readonly Color OutlineColor = new Color(1, 1, 1, .95f);
        // Hunting/Outline 셰이더의 상태 값(UnityEngine.Rendering.CompareFunction·StencilOp·ColorWriteMask).
        const int CompareAlways = 8, CompareNotEqual = 6, CompareLessEqual = 4, StencilReplace = 2, StencilKeep = 0;
        // 가림막을 먼저(모든 가림막이 다 그려진 뒤에) 윤곽을 그리도록 큐를 나눈다.
        const int MaskQueue = 3049, LineQueue = 3050;
        static readonly int CenterId = Shader.PropertyToID("_Center");

        Shader outlineShader;
        bool outlineMissing;
        Material berryMask, berryLine;
        // 원래 재질(잎 텍스처·잘라내기 값) → 가림막·윤곽 재질.
        readonly Dictionary<Material, Material[]> leafOutline = new Dictionary<Material, Material[]>();
        Material[] plainOutline;
        GameObject maskCopy, lineCopy;
        int outlinedBush = -1, outlinedBerries = -1;
        Material berryPaint;
        MaterialPropertyBlock block;

        /// <summary>
        /// 가리킨 것에 흰 아웃라인을 그린다. berries면 그 덤불의 열매를, 아니면 덤불을. bush가 음수면 모두 끈다.
        /// 매 프레임 불러도 바뀔 때만 일한다.
        /// </summary>
        public void Highlight(int bush, bool berries)
        {
            if (bush >= list.Count) bush = -1;
            int wantBush = bush >= 0 && !berries ? bush : -1;
            int wantBerries = bush >= 0 && berries && bush < fruit.Count && fruit[bush] != null && fruit[bush].activeSelf ? bush : -1;
            if (wantBush != outlinedBush)
            {
                DestroyCopies();
                outlinedBush = -1;
                if (wantBush >= 0 && MakeCopies(wantBush)) outlinedBush = wantBush;
            }
            if (wantBerries != outlinedBerries)
            {
                SetBerryOutline(outlinedBerries, false);
                outlinedBerries = -1;
                if (wantBerries >= 0 && SetBerryOutline(wantBerries, true)) outlinedBerries = wantBerries;
            }
        }

        bool OutlineReady()
        {
            if (outlineShader) return true;
            if (outlineMissing) return false;
            outlineShader = Resources.Load<Shader>("Hunting/Shaders/Outline");
            if (outlineShader == null)
            {
                outlineMissing = true;
                Debug.LogWarning("[BerryBushes] Hunting/Shaders/Outline 셰이더를 찾지 못해 아웃라인을 그리지 않습니다.");
                return false;
            }
            block = new MaterialPropertyBlock();
            return true;
        }

        Material NewOutline(bool mask, Texture leaves, float cutoff)
        {
            var m = new Material(outlineShader) { name = mask ? "Outline mask" : "Outline line" };
            m.SetColor("_Color", OutlineColor);
            m.SetFloat("_Width", mask ? 0 : OutlineWidth);
            if (leaves != null) m.SetTexture("_BaseMap", leaves);
            m.SetFloat("_Cutoff", leaves != null ? cutoff : 0);
            m.SetFloat("_StencilComp", mask ? CompareAlways : CompareNotEqual);
            m.SetFloat("_StencilPass", mask ? StencilReplace : StencilKeep);
            m.SetFloat("_ColorMask", mask ? 0 : 15);
            m.SetFloat("_ZTest", mask ? CompareAlways : CompareLessEqual);
            m.renderQueue = mask ? MaskQueue : LineQueue;
            return m;
        }

        // 잎 재질의 텍스처(알파로 잎 모양을 잘라 냄)를 그대로 쓰는 가림막·윤곽 재질.
        Material[] LeafOutline(Material original)
        {
            if (original == null) return plainOutline ??= new[] { NewOutline(true, null, 0), NewOutline(false, null, 0) };
            if (leafOutline.TryGetValue(original, out var pair)) return pair;
            var leaves = LeafTexture(original);
            float cutoff = .5f;
            foreach (var name in CutoffNames)
                if (original.HasProperty(name)) { cutoff = original.GetFloat(name); break; }
            pair = new[] { NewOutline(true, leaves, cutoff), NewOutline(false, leaves, cutoff) };
            leafOutline[original] = pair;
            return pair;
        }

        // 잎 모양(알파)이 든 텍스처 칸 이름(앞쪽이 먼저). PureNature 덤불은 _MainTex·_Albedo가 없는 텍스처를 가리키고 _Diffuse에 잎이 있다.
        static readonly string[] LeafNames = { "_Diffuse", "_BaseMap", "_MainTex", "_Albedo", "_BaseColorMap", "_AlbedoMap" };
        // 잎을 잘라 내는 값 칸 이름. PureNature는 _AlphaCutoff(0.5)를 쓰고 _Cutoff는 다른 값이 남아 있다.
        static readonly string[] CutoffNames = { "_AlphaCutoff", "_AlphaClippingTreshold", "_Cutoff" };

        // 재질에 실제로 붙어 있는 잎 텍스처. 이름으로 못 찾으면 알파가 있는 첫 텍스처(잡음·노멀 같은 것은 뺌).
        static Texture LeafTexture(Material material)
        {
            foreach (var name in LeafNames)
                if (material.HasProperty(name) && material.GetTexture(name) is Texture found && found != null) return found;
            foreach (var name in material.GetTexturePropertyNames())
            {
                var lower = name.ToLowerInvariant();
                if (lower.Contains("noise") || lower.Contains("normal") || lower.Contains("bump") || lower.Contains("mask") || lower.Contains("occlusion")) continue;
                if (material.GetTexture(name) is Texture2D t && t != null && GraphicsFormatUtility.HasAlphaChannel(t.graphicsFormat)) return t;
            }
            return null;
        }

        bool MakeCopies(int bush)
        {
            var b = list[bush];
            if (!OutlineReady() || b.prototype < 0 || b.prototype >= prototypePrefabs.Length || prototypePrefabs[b.prototype] == null) return false;
            maskCopy = MakeCopy(bush, true);
            lineCopy = MakeCopy(bush, false);
            return maskCopy != null;
        }

        // 지형 나무와 같은 자리·방향·크기로 프리팹 사본을 놓고, 가까운 LOD 렌더러만 남겨 재질을 가림막(또는 윤곽)으로 바꾼다.
        GameObject MakeCopy(int bush, bool mask)
        {
            var b = list[bush];
            var go = Object.Instantiate(prototypePrefabs[b.prototype], b.center, Quaternion.Euler(0, b.yaw, 0));
            go.name = mask ? "Bush outline mask" : "Bush outline";
            go.transform.localScale = Vector3.Scale(go.transform.localScale, b.scale);
            var near = NearRenderers(go);
            foreach (var lod in go.GetComponentsInChildren<LODGroup>()) Object.Destroy(lod);
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            foreach (var behaviour in go.GetComponentsInChildren<MonoBehaviour>()) Object.Destroy(behaviour);
            var middle = b.center + Vector3.up * (b.height * .5f);
            block.Clear();
            block.SetVector(CenterId, middle);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (near != null && !near.Contains(r))
                {
                    r.enabled = false;
                    continue;
                }
                var originals = r.sharedMaterials;
                var swapped = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++) swapped[i] = LeafOutline(originals[i])[mask ? 0 : 1];
                r.sharedMaterials = swapped;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.SetPropertyBlock(block);
            }
            return go;
        }

        // LODGroup이 있으면 가장 가까운 LOD의 렌더러들, 없으면 null(모두 씀).
        static HashSet<Renderer> NearRenderers(GameObject go)
        {
            var group = go.GetComponentInChildren<LODGroup>();
            if (group == null) return null;
            var lods = group.GetLODs();
            if (lods.Length == 0) return null;
            var set = new HashSet<Renderer>();
            foreach (var r in lods[0].renderers) if (r) set.Add(r);
            return set;
        }

        bool SetBerryOutline(int bush, bool on)
        {
            if (bush < 0 || bush >= fruit.Count || fruit[bush] == null) return false;
            var renderer = fruit[bush].GetComponent<MeshRenderer>();
            if (on)
            {
                if (!OutlineReady()) return false;
                if (berryMask == null)
                {
                    berryMask = NewOutline(true, null, 0);
                    berryLine = NewOutline(false, null, 0);
                }
                berryPaint = renderer.sharedMaterial;
                // 메시가 한 덩어리라 덧붙인 재질은 같은 메시를 한 번 더 그린다(가림막 → 윤곽).
                renderer.sharedMaterials = new[] { berryPaint, berryMask, berryLine };
                block.Clear();
                block.SetVector(CenterId, renderer.bounds.center);
                renderer.SetPropertyBlock(block);
                return true;
            }
            if (berryPaint) renderer.sharedMaterials = new[] { berryPaint };
            renderer.SetPropertyBlock(null);
            return true;
        }

        void DestroyCopies()
        {
            if (maskCopy) Object.Destroy(maskCopy);
            if (lineCopy) Object.Destroy(lineCopy);
            maskCopy = lineCopy = null;
        }

        void DisposeOutline()
        {
            DestroyCopies();
            foreach (var pair in leafOutline.Values)
                foreach (var m in pair) if (m) Object.Destroy(m);
            leafOutline.Clear();
            if (berryMask) Object.Destroy(berryMask);
            if (berryLine) Object.Destroy(berryLine);
            if (plainOutline != null) foreach (var m in plainOutline) if (m) Object.Destroy(m);
            plainOutline = null;
        }

        // ---- 가지·풀 꺾기 (12-10)
        // 덤불마다 StripsPerBush번 꺾으면 다 꺾인 것으로 보고, RegrowSeconds 뒤에 다시 꺾을 수 있다.
        // PC마다 따로 센다(열매처럼 방장에게 묻지 않음: 같은 덤불을 여럿이 꺾어도 큰일이 아니라서).
        public const int StripsPerBush = 3;
        readonly Dictionary<Vector3Int, int> strips = new Dictionary<Vector3Int, int>();
        readonly Dictionary<Vector3Int, float> strippedUntil = new Dictionary<Vector3Int, float>();

        /// <summary>지금 이 덤불에서 가지·풀을 꺾을 수 있는지.</summary>
        public bool CanStrip(int bush) => StripLeft(bush) <= 0;

        /// <summary>다 꺾인 덤불이 다시 자라기까지 남은 시간(초). 꺾을 수 있으면 0.</summary>
        public float StripLeft(int bush)
        {
            var key = Key(bush);
            if (!strippedUntil.TryGetValue(key, out var until)) return 0;
            if (until > Time.time) return until - Time.time;
            strippedUntil.Remove(key);
            strips.Remove(key);
            return 0;
        }

        /// <summary>한 번 꺾는다. StripsPerBush번째면 다 꺾여 RegrowSeconds 동안 쉰다.</summary>
        public void Strip(int bush)
        {
            var key = Key(bush);
            strips.TryGetValue(key, out int done);
            done++;
            if (done < StripsPerBush) strips[key] = done;
            else
            {
                strips.Remove(key);
                strippedUntil[key] = Time.time + RegrowSeconds;
            }
        }

        public float RegrowLeft(int bush) =>
            pickedUntil.TryGetValue(Key(bush), out var until) ? Mathf.Max(0, until - Time.time) : 0;

        public void Pick(int bush) => pickedUntil[Key(bush)] = Time.time + RegrowSeconds;

        Vector3Int Key(int bush) => Vector3Int.RoundToInt(list[bush].center * 4f);

        // 지형이 바뀌었거나(섬을 다시 만듦) 나무 수가 바뀌었을 때만 다시 읽는다.
        void Refresh()
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null)
            {
                if (list.Count > 0) shapesDirty = true;
                list.Clear();
                indexOf.Clear();
                source = null;
                return;
            }
            var data = terrain.terrainData;
            if (terrain == source && data.treeInstanceCount == sourceCount) return;
            source = terrain;
            sourceCount = data.treeInstanceCount;
            Highlight(-1, false);
            list.Clear();
            indexOf.Clear();
            shapesDirty = true;

            var prototypes = data.treePrototypes;
            prototypePrefabs = new GameObject[prototypes.Length];
            var sizes = new Vector2[prototypes.Length];
            for (int p = 0; p < prototypes.Length; p++)
            {
                var prefab = prototypes[p].prefab;
                if (prefab == null || !prefab.name.StartsWith(BushPrefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                prototypePrefabs[p] = prefab;
                sizes[p] = MeasurePrefab(prefab);
            }

            var origin = terrain.GetPosition();
            var size = data.size;
            foreach (var tree in data.treeInstances)
            {
                int p = tree.prototypeIndex;
                if (p < 0 || p >= prototypePrefabs.Length || prototypePrefabs[p] == null) continue;
                var center = origin + Vector3.Scale(tree.position, size);
                var measured = sizes[p];
                indexOf[Vector3Int.RoundToInt(center * 4f)] = list.Count;
                list.Add(new Bush
                {
                    center = center,
                    radius = (measured.x > 0 ? measured.x * RadiusShare : FallbackRadius) * tree.widthScale,
                    height = (measured.y > 0 ? measured.y : FallbackHeight) * tree.heightScale,
                    yaw = tree.rotation * Mathf.Rad2Deg,
                    prototype = p,
                    scale = new Vector3(tree.widthScale, tree.heightScale, tree.widthScale),
                });
            }
        }

        // 프리팹(크기 1)의 가로 반지름(뿌리에서 가장 먼 곳)과 높이. 가장 가까운 LOD 메시로 잰다. 못 재면 0.
        static Vector2 MeasurePrefab(GameObject prefab)
        {
            var root = prefab.transform;
            var group = prefab.GetComponentInChildren<LODGroup>();
            var lods = group != null ? group.GetLODs() : null;
            var near = new HashSet<Renderer>();
            if (lods != null && lods.Length > 0) foreach (var r in lods[0].renderers) if (r) near.Add(r);
            float radius = 0, height = 0;
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (near.Count > 0 && (renderer == null || !near.Contains(renderer))) continue;
                var toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var b = mesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    var at = toRoot.MultiplyPoint3x4(corner);
                    // 상자 모서리까지 재면 대각선만큼 커지므로 x·z 중 큰 쪽만 본다.
                    radius = Mathf.Max(radius, Mathf.Max(Mathf.Abs(at.x), Mathf.Abs(at.z)));
                    height = Mathf.Max(height, at.y);
                }
            }
            return new Vector2(radius, height);
        }
    }
}
