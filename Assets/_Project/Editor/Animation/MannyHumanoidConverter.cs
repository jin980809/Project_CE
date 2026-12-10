using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// UE5 Manny 뼈대용 Generic 클립(505 Survival Mocap 등)을 휴머노이드 클립으로 다시 굽는 도구.
    /// Generic 클립은 뼈 이름·계층이 같은 모델에서만 재생되므로, Manny 리그에 휴머노이드 아바타를 만든 뒤
    /// 매 프레임 포즈를 근육 값으로 읽어 저장한다. 이렇게 만든 클립은 아무 휴머노이드 모델에서나 재생된다.
    /// </summary>
    public class MannyHumanoidConverter : EditorWindow
    {
        private const string DefaultSourceFolder = "Assets/_RawImport";
        private const string DefaultOutputFolder = "Assets/_Project/Features/Player/Resources/Player/Animations";

        // 프로토타입(1차)에 바로 붙일 클립 57개. docs/ANIMATION_LIST.md 2장과 같게 유지한다.
        // 앉기 조작이 없어 앉아 걷기는 넣지 않는다.
        private static readonly string[] RecommendedClips =
        {
            // 기본 이동
            "IP_idle_normal", "IP_Walk_Front_Loop", "IP_Jog_Front", "IP_Sprint",
            // 조준·방패 중 이동: 몸이 조준 방향을 보고 있어 뒷걸음·옆걸음이 필요하다
            "IP_Walk_Back_Loop", "IP_Walk_Strafe_Left", "IP_Walk_Strafe_Right",
            "IP_Jog_Back", "IP_Jog_Strafe_Left", "IP_Jog_Strafe_Right",
            // 체온 이상·부상
            "IP_Cold_Idle", "IP_Cold_Walk_Loop_Front", "IP_Cold_Jog_Front_Loop",
            "IP_Hurt_Idle", "IP_Walk_Hurt_Front_Loop", "IP_Jog_Hurt_Front_Loop",
            // 휴식(Z)
            "IP_standing_to_sitting_on_floor", "IP_idle_sit_ground", "IP_sitting_on_floor_to_standing",
            "IP_sleep_ground_start_01", "IP_sleep_ground_loop", "IP_sleep_ground_end_01",
            // 횃불(F)
            "IP_turn_on_torch_01", "IP_Idle_torch_01", "IP_Look_around_torch_01",
            // 모닥불(E)
            "IP_Fire_Light_Flint_All_In", "IP_Fire_Add_Wood", "IP_standed_crouched_fire",
            "IP_cook_ground_put_food_on_stick", "IP_cook_ground_cook_on_stick", "IP_cook_ground_remove_food_from_stick",
            // 나무 비벼 불 피우기(모닥불 세트 설치). 설치 시간만큼 반복해야 해서 All_In 대신 시작·반복·끝을 쓴다.
            "IP_Fire_Stick_Start", "IP_Fire_Stick_Loop", "IP_Fire_Stick_End",
            // 창 낚시(돌 창)
            "IP_fishing_spear_start", "IP_fishing_spear_aim_loop", "IP_fishing_spear_throw",
            "IP_fishing_spear_collect_loaded", "IP_fishing_spear_collect_empty",
            // 낚시대(서서·앉아서)
            "IP_fishing_cane_start", "IP_fishing_cane_loop", "IP_fishing_cane_end_01",
            "IP_fishing_sit_cane_start", "IP_fishing_sit_cane_loop", "IP_fishing_sit_cane_end",
            // 먹기·마시기
            "IP_eat_standing_01", "IP_drink_bottle", "IP_drink_floor", "IP_fill_bottle",
            // 치료(H)·상태이상
            "IP_healing_torso", "IP_healing_left_leg", "IP_vomit",
            // 도축(E 길게)
            "IP_butcher_start", "IP_butcher_loop", "IP_butcher_end",
            // 벌목·채집
            "IP_Chop_Start_01", "IP_Chop_Loop_01", "IP_Chop_End_01", "IP_Pick_Up_Wood",
            "IP_Standing_Harvest_Mid", "IP_Standing_Harvest_Down", "IP_Crouch_Harvest_Down",
            // 삽으로 땅 파기(12-10)
            "IP_Dig",
            // 건설
            "IP_Build_Standing_Start", "IP_Build_Standing_Loop", "IP_Build_Standing_End",
            "IP_Build_Ground_Start", "IP_Build_Ground_Loop", "IP_Build_Ground_End",
            // 피격·기절
            "IP_hit", "IP_loot_body_looted_death_pose_01",
            // 던지기(아래 ClipSplits로 준비·던지기·복귀 조각도 함께 만든다)
            "IP_throw_01",
        };

        /// <summary>
        /// 한 클립을 구간별로 나눠 따로 굽는다(원본 전체 클립도 그대로 만든다). 시간은 원본 클립 기준 초.
        /// IP_throw_01(오른손 오버핸드, 3.3초): 변환 결과의 오른팔 근육 값으로 구간을 정했다.
        /// - Windup 0.40~1.45: 팔을 들어 뒤로 젖힘. 마지막 프레임이 '잡고 있는' 자세(팔꿈치가 가장 굽은 1.40초 부근)
        /// - Release 1.45~2.30: 팔꿈치가 펴지며 던짐. 손을 놓는 순간은 원본 약 1.67초 = Release 구간의 약 26% 지점
        /// - Recover 2.30~끝: 선 자세로 돌아옴
        /// 테스트 씬에서 보고 어색하면 숫자만 고친다.
        /// </summary>
        private static readonly Dictionary<string, (string Suffix, float Start, float End)[]> ClipSplits =
            new Dictionary<string, (string Suffix, float Start, float End)[]>
            {
                {
                    "IP_throw_01", new[]
                    {
                        ("Windup", 0.40f, 1.45f),
                        ("Release", 1.45f, 2.30f),
                        ("Recover", 2.30f, -1f),
                    }
                },
            };

        [SerializeField] private GameObject _rigPrefab;
        [SerializeField] private DefaultAsset _sourceFolder;
        [SerializeField] private AnimationClip _referenceClip;
        [SerializeField] private string _outputFolder = DefaultOutputFolder;
        [SerializeField] private string _filter = string.Empty;

        private readonly List<string> _clipPaths = new List<string>();
        private readonly HashSet<string> _selected = new HashSet<string>();
        private Vector2 _scroll;

        [MenuItem("ProjectCE/Animation/Manny 클립 → 휴머노이드 변환")]
        private static void Open()
        {
            GetWindow<MannyHumanoidConverter>("휴머노이드 변환");
        }

        private void OnEnable()
        {
            if (_rigPrefab == null)
            {
                string guid = AssetDatabase.FindAssets("\"UE5 Manny Rig\" t:Prefab").FirstOrDefault();
                if (guid != null)
                {
                    _rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                }
            }

            if (_sourceFolder == null && AssetDatabase.IsValidFolder(DefaultSourceFolder))
            {
                _sourceFolder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(DefaultSourceFolder);
            }

            RefreshClipList();
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "원본 팩은 " + DefaultSourceFolder + "/ 에 넣으세요 (git 제외 폴더).\n" +
                "유료 에셋 원본은 공개 저장소에 올리지 않습니다. 변환 결과도 라이선스를 확인한 뒤 커밋하세요.",
                MessageType.Info);

            _rigPrefab = (GameObject)EditorGUILayout.ObjectField("Manny 리그 프리팹", _rigPrefab, typeof(GameObject), false);

            EditorGUI.BeginChangeCheck();
            _sourceFolder = (DefaultAsset)EditorGUILayout.ObjectField("원본 클립 폴더", _sourceFolder, typeof(DefaultAsset), false);
            if (EditorGUI.EndChangeCheck())
            {
                RefreshClipList();
            }

            _referenceClip = (AnimationClip)EditorGUILayout.ObjectField(
                new GUIContent("기준 자세 클립", "똑바로 서 있는 클립. 첫 프레임을 휴머노이드 기준 자세로 쓴다. 리그 프리팹의 기본 자세는 뼈 비틀림이 틀어져 있어 그대로 쓰면 다리가 꼬인다."),
                _referenceClip, typeof(AnimationClip), false);

            using (new EditorGUILayout.HorizontalScope())
            {
                _outputFolder = EditorGUILayout.TextField("저장 폴더", _outputFolder);
                if (GUILayout.Button("...", GUILayout.Width(28)))
                {
                    string picked = EditorUtility.OpenFolderPanel("저장 폴더", _outputFolder, string.Empty);
                    string relative = ToAssetPath(picked);
                    if (relative != null)
                    {
                        _outputFolder = relative;
                    }
                }
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                _filter = EditorGUILayout.TextField("이름 검색", _filter);
                if (GUILayout.Button("새로고침", GUILayout.Width(70)))
                {
                    RefreshClipList();
                }
            }

            List<string> visible = _clipPaths.Where(MatchesFilter).ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("보이는 것 모두 선택"))
                {
                    _selected.UnionWith(visible);
                }

                if (GUILayout.Button("보이는 것 선택 해제"))
                {
                    _selected.ExceptWith(visible);
                }

                if (GUILayout.Button("추천 세트 선택"))
                {
                    var names = new HashSet<string>(RecommendedClips);
                    _selected.UnionWith(_clipPaths.Where(p => names.Contains(Path.GetFileNameWithoutExtension(p))));
                }
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            string root = _sourceFolder != null ? AssetDatabase.GetAssetPath(_sourceFolder) : string.Empty;
            foreach (string path in visible)
            {
                bool on = _selected.Contains(path);
                bool next = EditorGUILayout.ToggleLeft(path.Substring(root.Length).TrimStart('/'), on);
                if (next != on)
                {
                    if (next) _selected.Add(path); else _selected.Remove(path);
                }
            }

            EditorGUILayout.EndScrollView();

            EditorGUILayout.LabelField($"클립 {_clipPaths.Count}개 중 {_selected.Count}개 선택");
            using (new EditorGUI.DisabledScope(_rigPrefab == null || _referenceClip == null || _selected.Count == 0))
            {
                if (GUILayout.Button("선택한 클립 변환", GUILayout.Height(30)))
                {
                    Convert(_rigPrefab, _referenceClip, _selected.OrderBy(p => p).ToList(), root, _outputFolder);
                }
            }
        }

        private bool MatchesFilter(string path)
        {
            return string.IsNullOrEmpty(_filter) || path.IndexOf(_filter, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void RefreshClipList()
        {
            _clipPaths.Clear();
            if (_sourceFolder == null)
            {
                return;
            }

            string folder = AssetDatabase.GetAssetPath(_sourceFolder);
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            _clipPaths.AddRange(AssetDatabase.FindAssets("t:AnimationClip", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".anim"))
                .Distinct()
                .OrderBy(p => p));
            _selected.IntersectWith(_clipPaths);

            if (_referenceClip == null)
            {
                string reference = _clipPaths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "IP_idle_neutral")
                    ?? _clipPaths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "IP_idle_normal");
                if (reference != null)
                {
                    _referenceClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(reference);
                }
            }
        }

        private static void Convert(GameObject rigPrefab, AnimationClip referenceClip, List<string> clipPaths, string sourceRoot, string outputFolder)
        {
            GameObject rig = Instantiate(rigPrefab);
            rig.name = rigPrefab.name;
            rig.hideFlags = HideFlags.HideAndDontSave;
            GameObject holder = null;
            int done = 0;

            try
            {
                // 프리팹 기본 자세는 허벅지·팔의 비틀림(roll)이 실제 사람 자세와 달라서, 그대로 기준으로 삼으면
                // 서 있는 클립도 다리 비틀림 근육이 범위를 넘어(−1.26 등) 다른 모델에서 다리가 꼬인다.
                // 똑바로 선 클립의 첫 프레임으로 무릎이 앞을 보게 맞춘 뒤 T자로 편다.
                referenceClip.SampleAnimation(rig, 0f);

                // 휴머노이드는 아바타를 만들 때 캐릭터가 +Z를 보고 +Y로 서 있다고 보고 비틀림 0을 정한다.
                // UE에서 온 Manny는 다른 축을 보고 있어서, 그대로 만들면 기준 프레임에서도 다리 비틀림이 −1.5로 나왔다.
                // 클립 경로(root/pelvis/…)는 rig 기준이므로 rig는 그대로 두고, 위에 빈 부모(holder)를 두어 방향만 돌린다.
                holder = new GameObject(rigPrefab.name + "_Holder") { hideFlags = HideFlags.HideAndDontSave };
                rig.transform.SetParent(holder.transform, false);
                if (!FaceForward(rig))
                {
                    return;
                }

                Avatar avatar = MannyHumanoidAvatar.Build(holder);
                if (avatar == null)
                {
                    return;
                }

                // 아바타를 만들 때 맞춘 T자 자세를 기억해 두었다가 클립마다 되돌린다.
                // 애니메이션되지 않는 뼈가 앞 클립의 마지막 자세로 남지 않게 하기 위해서다.
                Transform[] bones = holder.GetComponentsInChildren<Transform>(true);
                var restRot = bones.Select(b => b.localRotation).ToArray();
                var restPos = bones.Select(b => b.localPosition).ToArray();

                var handler = new HumanPoseHandler(avatar, holder.transform);
                LogReferenceMuscles(referenceClip, rig, handler);
                for (int i = 0; i < clipPaths.Count; i++)
                {
                    string src = clipPaths[i];
                    if (EditorUtility.DisplayCancelableProgressBar("휴머노이드 변환", $"{Path.GetFileName(src)} ({i + 1}/{clipPaths.Count})", (float)i / clipPaths.Count))
                    {
                        break;
                    }

                    for (int b = 0; b < bones.Length; b++)
                    {
                        bones[b].localRotation = restRot[b];
                        bones[b].localPosition = restPos[b];
                    }

                    var source = AssetDatabase.LoadAssetAtPath<AnimationClip>(src);
                    if (source == null || source.humanMotion)
                    {
                        Debug.LogWarning($"[휴머노이드 변환] 건너뜀(Generic 클립이 아님): {src}");
                        continue;
                    }

                    AnimationClip baked = Bake(source, rig, handler);
                    string relative = src.StartsWith(sourceRoot) ? src.Substring(sourceRoot.Length).TrimStart('/') : Path.GetFileName(src);
                    string target = outputFolder + "/" + relative;
                    Save(baked, target);
                    done++;

                    // 구간을 나눠 쓸 클립은 원본 전체와 함께 조각도 같은 폴더에 굽는다.
                    if (ClipSplits.TryGetValue(source.name, out var segments))
                    {
                        string folder = Path.GetDirectoryName(target).Replace('\\', '/');
                        foreach (var seg in segments)
                        {
                            string segmentName = source.name + "_" + seg.Suffix;
                            Save(Bake(source, rig, handler, seg.Start, seg.End, segmentName), folder + "/" + segmentName + ".anim");
                            done++;
                        }
                    }
                }

                handler.Dispose();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                DestroyImmediate(holder != null ? holder : rig);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            Debug.Log($"[휴머노이드 변환] {done}개 완료 → {outputFolder}");
        }

        /// <summary>
        /// 발끝 방향을 정면, 골반→머리를 위로 보고 rig를 돌려 +Z 정면·+Y 위로 맞춘다(holder는 원점·무회전).
        /// 왼쪽 허벅지(thigh_l)가 오른쪽에 있으면 좌우가 뒤집힌 리그라 변환을 멈춘다.
        /// </summary>
        private static bool FaceForward(GameObject rig)
        {
            Transform[] all = rig.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name) => all.FirstOrDefault(t => t.name == name);
            Transform pelvis = Bone("pelvis"), head = Bone("head"), thighL = Bone("thigh_l"), thighR = Bone("thigh_r");
            Transform footL = Bone("foot_l"), footR = Bone("foot_r"), ballL = Bone("ball_l"), ballR = Bone("ball_r");
            if (new[] { pelvis, head, thighL, thighR, footL, footR, ballL, ballR }.Any(t => t == null))
            {
                Debug.LogError("[휴머노이드 변환] 방향을 잴 뼈(pelvis/head/thigh/foot/ball)를 찾지 못했습니다.");
                return false;
            }

            // 위는 월드 +Y로 둔다. 골반→머리로 재면 기준 프레임의 몸 기울기(약 6°)까지 '똑바로'로 잡혀 모든 클립이 기울어 보였다.
            Vector3 up = Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(ballL.position - footL.position + ballR.position - footR.position, up).normalized;
            Debug.Log($"[휴머노이드 변환] 원래 방향: 정면 {forward:F2}, 골반→머리 {(head.position - pelvis.position).normalized:F2}");

            rig.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up)) * rig.transform.rotation;

            // 정면 +Z, 위 +Y일 때 캐릭터 왼쪽은 −X다.
            float side = (thighL.position - thighR.position).x;
            if (side > 0f)
            {
                Debug.LogError("[휴머노이드 변환] thigh_l이 캐릭터 오른쪽에 있습니다(좌우 반전 리그). 이 리그는 변환할 수 없습니다.");
                return false;
            }

            return true;
        }

        /// <summary>기준 클립 첫 프레임의 주요 근육 값을 남긴다. 똑바로 선 자세라 비틀림 근육이 0 가까이 나와야 정상이다.</summary>
        private static void LogReferenceMuscles(AnimationClip referenceClip, GameObject rig, HumanPoseHandler handler)
        {
            Transform[] bones = rig.transform.parent.GetComponentsInChildren<Transform>(true);
            var rot = bones.Select(b => b.localRotation).ToArray();
            var pos = bones.Select(b => b.localPosition).ToArray();

            Quaternion rigRot = rig.transform.localRotation;
            Vector3 rigPos = rig.transform.localPosition;
            referenceClip.SampleAnimation(rig, 0f);
            KeepFacing(rig, rigRot, rigPos);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);

            string[] watch = { "Spine Left-Right", "Spine Front-Back", "Chest Left-Right", "Left Upper Leg Twist In-Out", "Left Lower Leg Twist In-Out", "Right Upper Leg Twist In-Out", "Left Arm Twist In-Out", "Left Forearm Stretch", "Left Upper Leg Front-Back" };
            var parts = watch
                .Select(n => (name: n, index: System.Array.IndexOf(HumanTrait.MuscleName, n)))
                .Where(x => x.index >= 0)
                .Select(x => $"{x.name}={pose.muscles[x.index]:0.00}");
            Debug.Log("[휴머노이드 변환] 기준 자세 근육: " + string.Join(", ", parts));

            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = rot[i];
                bones[i].localPosition = pos[i];
            }
        }

        /// <summary>클립이 rig 자체(경로 "")를 움직이면 FaceForward로 맞춘 방향이 풀리므로 되돌린다. 루트 모션은 root 뼈에 있어 영향 없다.</summary>
        private static void KeepFacing(GameObject rig, Quaternion rotation, Vector3 position)
        {
            rig.transform.localRotation = rotation;
            rig.transform.localPosition = position;
        }

        /// <summary>source의 start~end초를 휴머노이드 클립으로 굽는다. end가 음수면 끝까지. 결과 클립은 0초부터 시작한다.</summary>
        private static AnimationClip Bake(AnimationClip source, GameObject rig, HumanPoseHandler handler, float start = 0f, float end = -1f, string name = null)
        {
            float fps = source.frameRate > 0f ? source.frameRate : 30f;
            if (end < 0f || end > source.length)
            {
                end = source.length;
            }

            start = Mathf.Clamp(start, 0f, end);
            int frames = Mathf.Max(1, Mathf.RoundToInt((end - start) * fps));
            int muscleCount = HumanTrait.MuscleCount;

            var muscleKeys = new Keyframe[muscleCount][];
            for (int m = 0; m < muscleCount; m++)
            {
                muscleKeys[m] = new Keyframe[frames + 1];
            }

            var rootKeys = new Keyframe[7][];
            for (int r = 0; r < 7; r++)
            {
                rootKeys[r] = new Keyframe[frames + 1];
            }

            var pose = new HumanPose();
            Quaternion prevRot = Quaternion.identity;
            Quaternion rigRot = rig.transform.localRotation;
            Vector3 rigPos = rig.transform.localPosition;
            for (int f = 0; f <= frames; f++)
            {
                float sampleTime = Mathf.Min(start + f / fps, end);
                float t = sampleTime - start;
                source.SampleAnimation(rig, sampleTime);
                KeepFacing(rig, rigRot, rigPos);
                handler.GetHumanPose(ref pose);

                for (int m = 0; m < muscleCount; m++)
                {
                    muscleKeys[m][f] = new Keyframe(t, pose.muscles[m]);
                }

                // 쿼터니언 부호가 프레임마다 뒤집히면 보간 때 한 바퀴 도는 것처럼 보이므로 이전 값 쪽으로 맞춘다.
                Quaternion q = pose.bodyRotation;
                if (f > 0 && Quaternion.Dot(prevRot, q) < 0f)
                {
                    q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                }

                prevRot = q;
                rootKeys[0][f] = new Keyframe(t, pose.bodyPosition.x);
                rootKeys[1][f] = new Keyframe(t, pose.bodyPosition.y);
                rootKeys[2][f] = new Keyframe(t, pose.bodyPosition.z);
                rootKeys[3][f] = new Keyframe(t, q.x);
                rootKeys[4][f] = new Keyframe(t, q.y);
                rootKeys[5][f] = new Keyframe(t, q.z);
                rootKeys[6][f] = new Keyframe(t, q.w);
            }

            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            string[] rootNames = { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
            for (int r = 0; r < 7; r++)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), rootNames[r]));
                curves.Add(Smooth(new AnimationCurve(rootKeys[r])));
            }

            for (int m = 0; m < muscleCount; m++)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), ToClipPropertyName(HumanTrait.MuscleName[m])));
                curves.Add(Smooth(new AnimationCurve(muscleKeys[m])));
            }

            var clip = new AnimationClip { name = name ?? source.name, frameRate = fps };
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            ApplySettings(clip, source, name != null);
            return clip;
        }

        /// <summary>키 기울기가 0이면 프레임 사이가 계단처럼 끊겨 보이므로 부드럽게 잇는다.</summary>
        private static AnimationCurve Smooth(AnimationCurve curve)
        {
            for (int i = 0; i < curve.length; i++)
            {
                curve.SmoothTangents(i, 0f);
            }

            return curve;
        }

        /// <summary>
        /// HumanTrait.MuscleName의 손가락 이름("Left Thumb 1 Stretched")은 클립 속성 이름("LeftHand.Thumb.1 Stretched")과 다르다.
        /// </summary>
        private static string ToClipPropertyName(string muscle)
        {
            string[] fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
            foreach (string side in new[] { "Left", "Right" })
            {
                foreach (string finger in fingers)
                {
                    string prefix = side + " " + finger + " ";
                    if (muscle.StartsWith(prefix))
                    {
                        string rest = muscle.Substring(prefix.Length);
                        return side + "Hand." + finger + "." + rest;
                    }
                }
            }

            return muscle;
        }

        private static void ApplySettings(AnimationClip clip, AnimationClip source, bool segment)
        {
            string lower = source.name.ToLowerInvariant();
            bool oneShot = lower.Contains("start") || lower.Contains("end") || lower.Contains("turn") || lower.Contains("_to_");
            // 나눈 구간(던지기 준비·던지기·복귀)은 이어서 한 번씩 재생하는 조각이라 반복하지 않는다.
            bool looping = !segment && (AnimationUtility.GetAnimationClipSettings(source).loopTime
                || lower.Contains("loop")
                || (!oneShot && (lower.Contains("idle") || lower.Contains("walk") || lower.Contains("jog") || lower.Contains("sprint"))));

            // IP(In Place)는 캐릭터 컨트롤러가 이동을 맡으므로 루트 움직임을 전부 포즈에 굽는다.
            // RM(Root Motion)은 수평 이동·회전을 루트 모션으로 남기고 높이만 굽는다.
            bool inPlace = !source.name.StartsWith("RM_");

            AnimationClipSettings s = AnimationUtility.GetAnimationClipSettings(clip);
            s.loopTime = looping;
            s.loopBlendOrientation = inPlace;
            s.loopBlendPositionY = true;
            s.loopBlendPositionXZ = inPlace;
            s.keepOriginalOrientation = true;
            s.keepOriginalPositionY = true;
            s.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, s);
        }

        private static void Save(AnimationClip clip, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                // 덮어써도 GUID가 유지되어야 Animator Controller 참조가 끊기지 않는다.
                EditorUtility.CopySerialized(clip, existing);
                existing.name = Path.GetFileNameWithoutExtension(path);
                EditorUtility.SetDirty(existing);
                DestroyImmediate(clip);
            }
            else
            {
                AssetDatabase.CreateAsset(clip, path);
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static string ToAssetPath(string absolute)
        {
            if (string.IsNullOrEmpty(absolute))
            {
                return null;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).Replace('\\', '/');
            absolute = absolute.Replace('\\', '/');
            return absolute.StartsWith(projectRoot + "/Assets") ? absolute.Substring(projectRoot.Length + 1) : null;
        }
    }
}
