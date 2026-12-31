using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    /// <summary>
    /// 출혈 중인 생존자가 바닥에 남기는 핏자국(A-07).
    /// 걸으면 일정 걸음마다 작은 방울이, 멈춰 서 있으면 같은 자리에 조금 더 큰 방울이 떨어진다.
    /// 시간이 지나면 갈색으로 마르고, 가장자리부터 땅에 스며들며 사라진다(12-31, 모양은 BloodDrop 셰이더).
    /// 핏방울마다 오브젝트를 만들지 않고 메시 하나에 모아 한 번에 그린다(방울이 많아도 드로우콜 1개).
    /// 지금은 화면 표시용이다. 짐승이 냄새로 따라오는 규칙 같은 것을 붙일 때는 Drops 위치를 읽으면 된다.
    /// </summary>
    public sealed class BloodTrail
    {
        // 수치는 아직 기획 확정 전이라 임시값. 확정되면 SurvivalTuning으로 옮긴다.
        const int MaxDrops = 160;
        // 12-31 플레이테스트: 보이는 시간을 120 → 60초로 줄였다.
        const float DefaultLifeSeconds = 60f;
        // 늑대가 맡는 냄새는 눈에 안 보이게 된 뒤에도 예전만큼 남는다(보이는 시간만 줄이고 늑대 추적은 그대로 두려고).
        const float ScentSeconds = 120f;
        // 보이는 시간 가운데 갈색으로 다 마르는 때와 스며들기 시작하는 때(비율).
        const float DriedAt = .6f, SoakFrom = .55f;
        // 셰이더의 큰 얼룩은 사각형의 일부라, 방울 크기가 예전과 비슷해 보이게 사각형을 키운다(BloodDrop의 EXTENT와 짝).
        const float QuadScale = 2.7f;
        const float WalkSpacing = .7f;
        const float IdleInterval = 2.2f;
        const float RefreshInterval = .5f;

        struct Drop
        {
            public Vector3 Position;
            public Transform Surface;
            public Matrix4x4 SurfacePose;
            public bool Attached;
            public Vector3 Normal;
            public float Angle;
            public float Size;
            public float Seed;
            public float Age;
        }

        readonly List<Drop> drops = new List<Drop>(MaxDrops);
        readonly List<Vector3> vertices = new List<Vector3>(MaxDrops * 4);
        readonly List<Vector2> uvs = new List<Vector2>(MaxDrops * 4);
        readonly List<Color> colors = new List<Color>(MaxDrops * 4);
        readonly List<Vector3> normals = new List<Vector3>(MaxDrops * 4);
        readonly int[] triangles = new int[MaxDrops * 6];
        readonly int groundMask;
        // 방울이 보이는 시간(초). 손질한 자리 피 웅덩이(CarcassRemains)처럼 더 오래 남길 때 생성자에서 바꾼다.
        readonly float lifeSeconds;
        readonly GameObject holder;
        readonly Mesh mesh;
        readonly Material material;

        Vector3 lastPosition;
        Transform lastSurface;
        bool hasLast;
        float walked;
        float idle;
        float refresh;
        bool dirty;

        public BloodTrail(int groundMask, float lifeSeconds = DefaultLifeSeconds)
        {
            this.groundMask = groundMask;
            this.lifeSeconds = Mathf.Max(1f, lifeSeconds);
            // 이미 판 자리는 지울 것이 없다(새로 생긴 핏자국이 옛 구덩이 바닥에 있어도 그대로 둔다).
            seenDigs = TerrainDig.Current?.Digs?.Count ?? 0;
            for (int i = 0; i < MaxDrops; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            mesh = new Mesh { name = "BloodTrail" };
            mesh.MarkDynamic();
            var shader = Resources.Load<Shader>("Hunting/Shaders/BloodDrop");
            if (shader == null) Debug.LogWarning("BloodTrail: Resources/Hunting/Shaders/BloodDrop 셰이더를 찾지 못해 핏자국을 그리지 않습니다.");
            material = shader != null ? new Material(shader) : null;
            holder = new GameObject("BloodTrail");
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = material != null;
        }

        /// <summary>바닥에 남은 핏방울 수(보이지 않고 냄새만 남은 것 포함).</summary>
        public int Count => drops.Count;

        /// <summary>
        /// around에서 평면 거리 range 안, 떨어진 지 youngerThan초보다 덜 된 방울 중 가장 새로운 방울(짐승이 냄새로 따라올 때).
        /// 방울은 떨어진 순서대로 쌓이므로 뒤에서부터 본다.
        /// </summary>
        public bool Freshest(Vector3 around, float range, float youngerThan, out Vector3 position, out float age)
        {
            float range2 = range * range;
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                if (d.Age >= youngerThan) continue;
                if (d.Attached && d.Surface == null) continue;
                var point = d.Attached ? d.Surface.TransformPoint(d.Position) : d.Position;
                float dx = point.x - around.x, dz = point.z - around.z;
                if (dx * dx + dz * dz > range2) continue;
                position = point;
                age = d.Age;
                return true;
            }
            position = default;
            age = 0;
            return false;
        }

        /// <summary>
        /// 매 프레임 부른다. feet는 발 위치, canDrop이 false면(헤엄·잠수 중 등) 떨어뜨리지 않고 있는 자국만 흐려진다.
        /// </summary>
        public void Tick(float dt, Vector3 feet, bool bleeding, bool canDrop, Transform surface = null, float surfaceHeight = 0f)
        {
            if (drops.Count > 0) Age(dt);
            WipeDug();

            var position = surface != null ? surface.InverseTransformPoint(feet) : feet;
            if (lastSurface != surface) walked = idle = 0f;
            Vector3 step = hasLast && lastSurface == surface ? position - lastPosition : Vector3.zero;
            lastSurface = surface;
            lastPosition = position;
            hasLast = true;
            if (!bleeding || !canDrop)
            {
                walked = 0;
                idle = 0;
                return;
            }

            step.y = 0;
            // 넉백·순간이동처럼 한 번에 크게 옮겨지면 그 사이를 채우지 않는다.
            if (step.sqrMagnitude < 4f) walked += step.magnitude;
            idle += dt;
            if (walked >= WalkSpacing)
            {
                walked = Random.Range(-.2f, .1f);
                idle = 0;
                Spill(feet, .2f, Random.Range(.07f, .14f), surface, surfaceHeight);
            }
            else if (idle >= IdleInterval)
            {
                // 가만히 있으면 같은 자리에 고여 웅덩이처럼 커진다.
                idle = Random.Range(-.4f, 0f);
                Spill(feet, .12f, Random.Range(.13f, .22f), surface, surfaceHeight);
            }
        }

        /// <summary>
        /// point 둘레 spread(m) 안 바닥에 크기 size(m)인 방울 하나를 바로 떨어뜨린다(걸음과 상관없이).
        /// 손질한 자리에 피 웅덩이를 남길 때 쓴다. 바닥이 없거나 너무 가파르면 떨어뜨리지 않는다.
        /// </summary>
        public void Splash(Vector3 point, float spread, float size) => Spill(point, spread, size);

        // 삽으로 판 자리의 핏자국은 지운다(12-11). 그대로 두면 구덩이 위에 떠 보인다. 판 자리는 모든 PC가 같아 PC마다 따로 지워도 같다.
        int seenDigs;

        void WipeDug()
        {
            var digs = TerrainDig.Current?.Digs;
            int count = digs?.Count ?? 0;
            // 판 땅을 통째로 다시 맞췄으면(늦게 들어옴·저장본) 처음부터 다시 본다.
            if (count < seenDigs) seenDigs = 0;
            if (count == seenDigs) return;
            const float reach = TerrainDig.Radius + .2f;
            int before = drops.Count;
            // 핏자국이 없을 때도 본 수는 올려 둔다(나중에 구덩이 바닥에 떨어진 피를 지우지 않게).
            for (int d = seenDigs; d < count && drops.Count > 0; d++)
            {
                var at = digs[d].At;
                drops.RemoveAll(drop => !drop.Attached && (new Vector2(drop.Position.x, drop.Position.z) - at).sqrMagnitude < reach * reach);
            }
            seenDigs = count;
            if (drops.Count != before)
            {
                dirty = true;
                Rebuild();
            }
        }

        /// <summary>핏자국을 모두 지운다(다시 시작할 때 등).</summary>
        public void Clear()
        {
            drops.Clear();
            hasLast = false;
            dirty = true;
            Rebuild();
        }

        public void Dispose()
        {
            if (holder != null) Object.Destroy(holder);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
        }

        void Spill(Vector3 feet, float spread, float size, Transform surface = null, float surfaceHeight = 0f)
        {
            var offset = Random.insideUnitCircle * spread;
            Vector3 point, normal;
            if (surface != null)
            {
                point = surface.InverseTransformPoint(feet);
                point.y = surfaceHeight;
                normal = Vector3.up;
            }
            else
            {
                var from = feet + new Vector3(offset.x, .6f, offset.y);
                if (!Physics.Raycast(from, Vector3.down, out var hit, 1.6f, groundMask, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < .55f) return;
                point = hit.point;
                normal = hit.normal;
            }
            if (drops.Count >= MaxDrops) drops.RemoveAt(0);
            drops.Add(new Drop
            {
                Position = point,
                Normal = normal,
                Surface = surface,
                Attached = surface != null,
                Angle = Random.Range(0f, 360f),
                Size = size,
                Seed = Random.value,
            });
            dirty = true;
            Rebuild();
        }

        void Age(float dt)
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                if (d.Attached && d.Surface == null)
                {
                    drops.RemoveAt(i);
                    dirty = true;
                    continue;
                }
                if (d.Attached && d.Age < lifeSeconds && d.Surface.localToWorldMatrix != d.SurfacePose) dirty = true;
                d.Age += dt;
                if (d.Age >= Mathf.Max(lifeSeconds, ScentSeconds))
                {
                    // 오래된 것이 앞에 있으므로 여기서부터 앞쪽은 모두 지운다.
                    drops.RemoveRange(0, i + 1);
                    dirty = true;
                    break;
                }
                drops[i] = d;
            }
            // 마르고 스며드는 정도는 자주 바꿀 필요가 없어 0.5초마다 메시를 다시 만든다.
            refresh -= dt;
            if (dirty || refresh <= 0f) Rebuild();
        }

        void Rebuild()
        {
            refresh = RefreshInterval;
            dirty = false;
            vertices.Clear();
            uvs.Clear();
            colors.Clear();
            normals.Clear();
            int seen = 0;
            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                if (d.Age >= lifeSeconds) continue;
                seen++;
                var pose = d.Attached ? d.Surface.localToWorldMatrix : Matrix4x4.identity;
                d.SurfacePose = pose;
                drops[i] = d;
                var rotation = Quaternion.FromToRotation(Vector3.up, d.Normal) * Quaternion.Euler(0, d.Angle, 0);
                var right = rotation * Vector3.right * (d.Size * QuadScale);
                var forward = rotation * Vector3.forward * (d.Size * QuadScale);
                var center = d.Position + d.Normal * .015f;
                float old = d.Age / lifeSeconds;
                var color = new Color(Mathf.Clamp01(old / DriedAt), Mathf.InverseLerp(SoakFrom, 1, old), d.Seed, 1);
                var normal = pose.MultiplyVector(d.Normal).normalized;
                vertices.Add(pose.MultiplyPoint3x4(center - right - forward));
                vertices.Add(pose.MultiplyPoint3x4(center - right + forward));
                vertices.Add(pose.MultiplyPoint3x4(center + right + forward));
                vertices.Add(pose.MultiplyPoint3x4(center + right - forward));
                uvs.Add(new Vector2(0, 0));
                uvs.Add(new Vector2(0, 1));
                uvs.Add(new Vector2(1, 1));
                uvs.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++)
                {
                    colors.Add(color);
                    normals.Add(normal);
                }
            }
            mesh.Clear();
            if (seen == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetIndices(triangles, 0, seen * 6, MeshTopology.Triangles, 0);
        }
    }
}
