using System.Diagnostics;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 시드를 바꿔 가며 섬 모양을 위에서 내려다본 지도로 확인하는 창. 기획이 수치를 조정할 때 씁니다.
    /// 메뉴: ProjectCE > WorldGen > Island Preview
    /// </summary>
    public class IslandGenPreviewWindow : EditorWindow
    {
        private const int MaxTextureSize = 768;

        private static readonly Color SeaDeep = new Color(0.08f, 0.25f, 0.38f);
        private static readonly Color SeaShallow = new Color(0.2f, 0.55f, 0.62f);
        private static readonly Color Sand = new Color(0.86f, 0.76f, 0.55f);
        private static readonly Color Grass = new Color(0.36f, 0.56f, 0.24f);
        private static readonly Color Rock = new Color(0.52f, 0.51f, 0.49f);

        private IslandGenSettings _settings;
        private long _seed = 12345;
        private Texture2D _texture;
        private string _stats = "";
        private IslandHeightmap _map;
        private bool _showNature = true;
        private bool _showPlaces = true;

        [MenuItem("ProjectCE/WorldGen/Island Preview")]
        public static void Open() => GetWindow<IslandGenPreviewWindow>("Island Preview");

        private void OnEnable()
        {
            if (_settings == null) _settings = AssetDatabase.LoadAssetAtPath<IslandGenSettings>(WorldGenTestSceneBuilder.SettingsPath);
        }

        private void OnDisable()
        {
            if (_texture != null) DestroyImmediate(_texture);
        }

        private void OnGUI()
        {
            _settings = (IslandGenSettings)EditorGUILayout.ObjectField("Settings", _settings, typeof(IslandGenSettings), false);
            using (new EditorGUILayout.HorizontalScope())
            {
                _seed = EditorGUILayout.LongField("Seed", _seed);
                if (GUILayout.Button("무작위", GUILayout.Width(60))) _seed = RandomSeed();
            }

            using (new EditorGUI.DisabledScope(_settings == null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("생성")) Generate();
                    if (GUILayout.Button("무작위 시드로 생성"))
                    {
                        _seed = RandomSeed();
                        Generate();
                    }
                }
                if (GUILayout.Button("씬의 IslandTerrainBuilder에 이 시드로 섬 만들기")) BuildInScene();
                using (new EditorGUILayout.HorizontalScope())
                {
                    _showNature = EditorGUILayout.ToggleLeft("나무·바위 표시", _showNature);
                    _showPlaces = EditorGUILayout.ToggleLeft("연못·장소 표시", _showPlaces);
                }
                EditorGUILayout.LabelField("장소: 주황 시작 캠프 · 노랑 버려진 캠프 · 흰색 폐허 · 보라 환상열석", EditorStyles.miniLabel);
            }

            if (_settings == null) EditorGUILayout.HelpBox("IslandGenSettings 에셋을 지정하세요. (ProjectCE > Test > Build WorldGen Test Scene 메뉴가 기본 에셋을 만듭니다)", MessageType.Info);
            if (!string.IsNullOrEmpty(_stats)) EditorGUILayout.HelpBox(_stats, MessageType.None);

            if (_texture == null) return;
            Rect area = GUILayoutUtility.GetRect(position.width - 8f, position.height, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUI.DrawTexture(area, _texture, ScaleMode.ScaleToFit);
            if (_map != null) DrawOverlay(area);
        }

        private void Generate()
        {
            var watch = Stopwatch.StartNew();
            var map = IslandTerrainGenerator.Generate((ulong)_seed, _settings);
            _map = map;
            long ms = watch.ElapsedMilliseconds;

            int step = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(map.PointsX, map.PointsZ) / (float)MaxTextureSize));
            int w = (map.PointsX - 1) / step + 1;
            int h = (map.PointsZ - 1) / step + 1;
            if (_texture == null || _texture.width != w || _texture.height != h)
            {
                if (_texture != null) DestroyImmediate(_texture);
                _texture = new Texture2D(w, h, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }

            var pixels = new Color[w * h];
            int land = 0;
            float maxHeight = float.MinValue;
            for (int pz = 0; pz < h; pz++)
            {
                for (int px = 0; px < w; px++)
                {
                    int ix = px * step;
                    int iz = pz * step;
                    float height = map.GetMeters(ix, iz);
                    maxHeight = Mathf.Max(maxHeight, height);
                    if (height >= 0f) land++;
                    pixels[pz * w + px] = ColorAt(map, ix, iz, height);
                }
            }
            _texture.SetPixels(pixels);
            _texture.Apply();

            _stats = $"시드 {(ulong)_seed} · {map.Archetype}{(map.Terraced ? " / 계단식" : "")} · 생성 {ms}ms\n" +
                     $"{map.WidthMeters}m × {map.DepthMeters}m · 땅 {land * 100f / pixels.Length:0.0}% · 최고 {maxHeight:0.0}m\n" +
                     $"연못 {map.Ponds.Count} · 장소 {map.Landmarks.Count} · 자연물 {map.Props.Count} · 체크섬 {map.ComputeContentChecksum():X16}";
            Repaint();
        }

        private Color ColorAt(IslandHeightmap map, int ix, int iz, float height)
        {
            if (map.IsPond(map.WorldX(ix), map.WorldZ(iz))) return new Color(0.15f, 0.58f, 0.68f);
            if (height < 0f) return Color.Lerp(SeaShallow, SeaDeep, Mathf.Clamp01(-height / Mathf.Max(0.1f, -_settings.SeaFloor)));

            // 이웃 격자점으로 기울기를 구해 메시와 같은 표면 규칙을 적용합니다.
            int x0 = Mathf.Max(ix - 1, 0), x1 = Mathf.Min(ix + 1, map.PointsX - 1);
            int z0 = Mathf.Max(iz - 1, 0), z1 = Mathf.Min(iz + 1, map.PointsZ - 1);
            float gx = (map.GetMeters(x1, iz) - map.GetMeters(x0, iz)) / ((x1 - x0) * map.CellSize);
            float gz = (map.GetMeters(ix, z1) - map.GetMeters(ix, z0)) / ((z1 - z0) * map.CellSize);
            float normalY = 1f / Mathf.Sqrt(1f + gx * gx + gz * gz);

            Color baseColor;
            switch (TerrainSurfaceRules.Classify(height, normalY, _settings))
            {
                case TerrainSurface.Sand: baseColor = Sand; break;
                case TerrainSurface.Rock: baseColor = Rock; break;
                default: baseColor = Grass; break;
            }
            // 높을수록 밝게 해서 언덕 모양이 보이게 합니다.
            float shade = 0.75f + 0.35f * Mathf.Clamp01(height / Mathf.Max(1f, _settings.LandBase + _settings.HillHeight));
            return baseColor * shade;
        }

        private void BuildInScene()
        {
            var builder = FindFirstObjectByType<IslandTerrainBuilder>();
            if (builder == null)
            {
                Debug.LogWarning("[IslandGenPreviewWindow] 열린 씬에 IslandTerrainBuilder가 없습니다. ProjectCE > Test > Build WorldGen Test Scene으로 테스트 씬을 만드세요.");
                return;
            }
            var so = new SerializedObject(builder);
            so.FindProperty("_settings").objectReferenceValue = _settings;
            so.FindProperty("_seed").longValue = _seed;
            so.ApplyModifiedProperties();
            // 에디터에서 만든 지형은 씬 파일에 저장되지 않습니다(DontSave). Play하면 같은 시드로 다시 만들어집니다.
            builder.Build((ulong)_seed);
            SceneView.RepaintAll();
        }

        private void DrawOverlay(Rect area)
        {
            float ratio = _texture.width / (float)_texture.height;
            float width = Mathf.Min(area.width, area.height * ratio), height = width / ratio;
            var rect = new Rect(area.center.x - width * .5f, area.center.y - height * .5f, width, height);
            if (_showNature)
                foreach (var p in _map.Props)
                    Marker(rect, p.X, p.Z, p.Kind == WorldPropKind.Rock ? new Color(.7f, .7f, .65f) : new Color(.1f, .28f, .08f), 2f);
            if (_showPlaces)
                foreach (var p in _map.Landmarks)
                {
                    Color color = p.Kind == WorldPropKind.StartCamp ? new Color(1f, .4f, .05f) :
                        p.Kind == WorldPropKind.AbandonedCamp ? Color.yellow : p.Kind == WorldPropKind.Ruins ? Color.white : new Color(.8f, .35f, 1f);
                    var marker = Marker(rect, p.X, p.Z, color, 8f);
                    GUI.Label(new Rect(marker.x + 9, marker.y - 4, 110, 18), p.Kind.ToString(), EditorStyles.whiteMiniLabel);
                }
        }

        private Rect Marker(Rect rect, float x, float z, Color color, float size)
        {
            float px = rect.x + (x - _map.OriginX) / _map.WidthMeters * rect.width;
            float py = rect.yMax - (z - _map.OriginZ) / _map.DepthMeters * rect.height;
            var marker = new Rect(px - size * .5f, py - size * .5f, size, size);
            EditorGUI.DrawRect(marker, color); return marker;
        }

        private static long RandomSeed() => (long)((ulong)System.DateTime.UtcNow.Ticks * 0x9E3779B97F4A7C15UL >> 1);
    }
}
