using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 생존 기능이 섬에 묻는 것: 근처에 뜰 수 있는 물이 있는지(IWaterMap), 미니맵에 그릴 섬 그림(IIslandMap).
    /// 생성 코드(IslandWorld.cs)와 나눠 두려고 partial로 분리했습니다.
    /// 연못(필수 구조물 민물 수원) 근처는 민물, 그 밖의 물은 바다(짠물)입니다.
    /// </summary>
    public sealed partial class IslandWorld : IWaterMap, IIslandMap
    {
        // 물을 뜰 수 있는 수면 아래 깊이(m). 젖은 모래 정도로는 뜨지 못한다.
        private const float ScoopDepth = 0.05f;
        private static readonly Vector2[] WaterProbes =
            { Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down, new Vector2(.7f, .7f), new Vector2(-.7f, .7f), new Vector2(.7f, -.7f), new Vector2(-.7f, -.7f) };

        private Texture2D _mapTexture;
        private IslandMap _mapTextureSource;
        private Texture2D _blankTexture;
        private IslandMap _blankSource;

        /// <summary>해수면은 y = 0. 둘레 몇 군데를 찍어 물가에서도 뜰 수 있게 합니다.</summary>
        public WaterKind WaterNear(Vector3 position, float reach)
        {
            if (Map == null) return WaterKind.None;
            if (FreshWaterNear(position, reach)) return WaterKind.Fresh;
            var f = Map.Field;
            foreach (var probe in WaterProbes)
            {
                float x = position.x + probe.x * reach, z = position.z + probe.y * reach;
                if (f.Contains(x, z) && f.SampleHeight(x, z) < -ScoopDepth) return WaterKind.Sea;
            }
            return WaterKind.None;
        }

        public bool TryGetWaterColumn(Vector3 position, out float surfaceY, out float depth)
        {
            surfaceY = 0f;
            depth = 0f;
            if (Map == null || !Map.Field.Contains(position.x, position.z)) return false;
            depth = surfaceY - Map.Field.SampleHeight(position.x, position.z);
            return depth > 0f;
        }

        public bool TryGetPondColumn(Vector3 position, out float surfaceY, out float depth)
        {
            surfaceY = 0f;
            depth = 0f;
            if (Map == null || !Map.Field.Contains(position.x, position.z)) return false;
            foreach (var pond in PondShapes())
            {
                if (position.y >= pond.Center.y + 2f || !pond.Contains(position.x, position.z)) continue;
                surfaceY = pond.Center.y;
                depth = surfaceY - Map.Field.SampleHeight(position.x, position.z);
                return depth > 0f;
            }
            if (!RiverAt(position.x, position.z, position.y, out surfaceY, out float centre)) return false;
            float bed = Map.Field.SampleHeight(position.x, position.z);
            // 하구 쪽 깊은 구간만 헤엄치고 나머지는 걸어서 건넌다. 폭포 턱에서는 지형 칸이 물보다 급하게 꺼져 깊게 재이므로, 떨어지는 물에서 헤엄치지 않게 막는다.
            depth = Mathf.Min(surfaceY - bed, centre > IslandLandmarks.RiverWadeDepth ? centre * 1.3f : 1.1f);
            surfaceY = bed + depth;
            return depth > 0f;
        }

        public bool InStillWater(Vector3 position)
        {
            if (Map == null) return false;
            foreach (var pond in PondShapes())
                if (position.y < pond.Center.y + 2f && pond.Contains(position.x, position.z)) return true;
            return false;
        }

        // (x, z)가 강물 위면 그 자리의 수면 높이. 강은 위에서 아래로 기울어 자리마다 수면이 다르다.
        private bool RiverAt(float x, float z, float nearY, out float surface, out float centre)
        {
            surface = centre = 0f;
            if (Map.River == null || !Map.River.Near(x, z, 0f, out surface, out float edge, out centre)) return false;
            // 급류에서는 물을 땅에 붙여 그린다(BuildRiverWater). 보이는 물에서 마시고 뜰 수 있게 판정도 강바닥보다 낮아지지 않게 한다.
            if (edge < -0.4f) surface = Mathf.Max(surface, Map.Field.SampleHeight(x, z) + 0.22f);
            return nearY < surface + 2f;
        }

        // 물가 찾기: 둘레를 ShoreRays 방향으로 나눠 ShoreStep 간격으로 걸어 나가며, 처음 물이 나오는 곳 중 가장 가까운 것을 고른다.
        private const int ShoreRays = 32;
        private const float ShoreStep = 0.1f;

        public bool TryFindShore(Vector3 position, float reach, out Vector3 edge, out Vector3 toWater)
        {
            edge = position;
            toWater = Vector3.forward;
            if (Map == null) return false;
            float best = float.MaxValue;
            for (int i = 0; i < ShoreRays; i++)
            {
                float a = i * 2f * Mathf.PI / ShoreRays;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (float r = ShoreStep; r <= reach && r < best; r += ShoreStep)
                {
                    if (!WaterAt(position.x + dir.x * r, position.z + dir.z * r, position.y)) continue;
                    best = r;
                    toWater = dir;
                    break;
                }
            }
            if (best == float.MaxValue) return false;
            edge = position + toWater * best;
            edge.y = Map.Field.SampleHeight(edge.x, edge.z);
            return true;
        }

        // (x, z)가 물 위인지. 연못은 수면보다 땅이 낮은 곳(BuildPondSurface가 물을 그리는 곳), 바다는 해수면보다 ScoopDepth 넘게 낮은 곳.
        // 연못은 높이 차가 큰 다른 연못을 잘못 잡지 않게 서 있는 높이(nearY) 근처의 연못만 본다.
        // 연못 둑 너머 낮은 땅이 물로 잡히지 않게, 수면 메시가 그리는 물가 모양(PondShape) 안만 본다.
        private bool WaterAt(float x, float z, float nearY)
        {
            var f = Map.Field;
            if (!f.Contains(x, z)) return false;
            float ground = f.SampleHeight(x, z);
            if (ground < -ScoopDepth) return true;
            foreach (var pond in PondShapes())
            {
                if (Mathf.Abs(nearY - pond.Center.y) > 2f) continue;
                if (ground < pond.Center.y - ScoopDepth && pond.Contains(x, z)) return true;
            }
            return RiverAt(x, z, nearY, out float river, out _) && nearY > river - 2f && ground < river - ScoopDepth;
        }

        /// <summary>섬 지도 그림. 섬을 새로 만들면 다음에 읽을 때 다시 그립니다.</summary>
        public Texture2D MapTexture
        {
            get
            {
                if (Map == null) return null;
                if (_mapTexture == null || _mapTextureSource != Map)
                {
                    ReleaseMapTexture();
                    _mapTexture = IslandMapPainter.Paint(Map);
                    _mapTextureSource = Map;
                }
                return _mapTexture;
            }
        }

        /// <summary>밝히지 않은 곳에 보여 줄 빈 양피지(지도 그림과 같은 크기).</summary>
        public Texture2D BlankTexture
        {
            get
            {
                if (Map == null) return null;
                if (_blankTexture == null || _blankSource != Map)
                {
                    if (_blankTexture != null) Remove(_blankTexture);
                    _blankTexture = IslandMapPainter.PaintBlank(Map);
                    _blankSource = Map;
                }
                return _blankTexture;
            }
        }

        /// <summary>
        /// 밝힌 곳 격자(Core MapReveal)를 이 섬에 맞추고, 절벽 고원 꼭대기를 넓게 밝히는 전망대로 등록합니다(기획서 9-3).
        /// 고원은 7단이라, 꼭대기 단(약 74m)에 올랐을 때만 밝힙니다.
        /// </summary>
        private void ConfigureMapReveal()
        {
            if (Map == null || !Application.isPlaying) return;
            MapReveal.Configure(MapArea, Seed);
            foreach (var l in Map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.Mountain) MapReveal.AddLookout(l.Position, SummitLookoutReach, l.Position.y - SummitLookoutDrop, SummitLookoutRadius);
                if (l.Kind != IslandLandmarkKind.Plateau) continue;
                float ground = Map.Field.SampleHeight(l.Position.x, l.Position.z);
                MapReveal.AddLookout(l.Position, PlateauLookoutReach, ground + PlateauLookoutRise, PlateauLookoutRadius);
            }
        }

        private const float PlateauLookoutReach = 28f, PlateauLookoutRise = IslandLandmarks.PlateauTop - 4f, PlateauLookoutRadius = 150f;

        // 정상에 서면 둘레 300m가 그 사람 지도에 밝혀진다(동료에게는 모닥불에서 보여 준다).
        private const float SummitLookoutReach = 10f, SummitLookoutDrop = 4f, SummitLookoutRadius = 300f;

        public Vector3? Summit
        {
            get
            {
                if (Map == null) return null;
                foreach (var l in Map.Landmarks)
                    if (l.Kind == IslandLandmarkKind.Mountain) return l.Position;
                return null;
            }
        }

        /// <summary>지도 그림이 덮는 월드 XZ 영역. 높이 격자는 월드 (0,0)이 가운데입니다.</summary>
        public Rect MapArea => Map != null ? new Rect(Map.Field.Origin, Map.Field.Origin, Map.Field.Size, Map.Field.Size) : default;

        private Camera _submergedCamera;
        private (bool Enabled, FogMode Mode, Color Color, float Density) _airFog;

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginPondFog;
            RenderPipelineManager.endCameraRendering += EndPondFog;
        }

        private void BeginPondFog(ScriptableRenderContext context, Camera camera)
        {
            if (Current != this || _submergedCamera != null || camera.cameraType != CameraType.Game) return;
            Vector3 eye = camera.transform.position;
            if (!TryGetPondColumn(eye, out float level, out _) || eye.y >= level) return;
            _submergedCamera = camera;
            _airFog = (RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogDensity);
            float depth = Mathf.Clamp01((level - eye.y) / 3f);
            RenderSettings.fog = true;
            // 12-22: 안개 방식은 평소 것(모든 씬이 Exponential Squared)을 그대로 쓴다. 방식을 바꾸면 화면의 모든 셰이더가
            // 다른 변형으로 바뀌어, 물속에 처음 들어갈 때 그것들을 한꺼번에 준비하느라 화면이 끊겼다.
            bool plain = _airFog.Mode == FogMode.Exponential;
            RenderSettings.fogMode = plain ? FogMode.Exponential : FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(new Color(.18f, .48f, .43f), new Color(.045f, .23f, .24f), depth);
            float density = Mathf.Lerp(.15f, .31f, depth);
            RenderSettings.fogDensity = plain ? density : density * SquaredFogScale;
        }

        // Exponential용 밀도를 Exponential Squared로 옮기는 배율: 반쯤 흐려지는 거리가 같게(√ln2 ÷ ln2).
        private const float SquaredFogScale = 1.2011f;

        // 미니맵이나 다음 카메라에 수중 안개가 남지 않게 렌더링 직후 복원한다.
        private void EndPondFog(ScriptableRenderContext context, Camera camera)
        {
            if (_submergedCamera == null || camera != _submergedCamera) return;
            RenderSettings.fog = _airFog.Enabled;
            RenderSettings.fogMode = _airFog.Mode;
            RenderSettings.fogColor = _airFog.Color;
            RenderSettings.fogDensity = _airFog.Density;
            _submergedCamera = null;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginPondFog;
            RenderPipelineManager.endCameraRendering -= EndPondFog;
            EndPondFog(default, _submergedCamera);
            ReleaseMapTexture();
            // 섬을 떠난다: 다음 섬에 이 섬의 밝힌 곳이 남지 않게(저장본은 방장이 따로 들고 있다).
            if (Application.isPlaying) MapReveal.Forget();
        }

        private void ReleaseMapTexture()
        {
            if (_mapTexture != null) Remove(_mapTexture);
            _mapTexture = null;
            _mapTextureSource = null;
            if (_blankTexture != null) Remove(_blankTexture);
            _blankTexture = null;
            _blankSource = null;
        }
    }
}
