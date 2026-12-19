using UnityEngine;
using UnityEditor;
using UnityEngine.UI;
using TMPro;
using System.Text;

namespace ProjectCE.Editor
{
    public class SmartLegacyTextToTMP : EditorWindow
    {
        private TMP_FontAsset regularFont;
        private TMP_FontAsset mediumFont;
        private TMP_FontAsset boldFont;

        [MenuItem("Tools/Smart Convert Text to TMP")]
        public static void ShowWindow()
        {
            GetWindow<SmartLegacyTextToTMP>("TMP 일괄 변환기");
        }

        private void OnGUI()
        {
            GUILayout.Label("1. 적용할 Pretendard SDF 에셋 연결", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            regularFont = (TMP_FontAsset)EditorGUILayout.ObjectField("기본 폰트 (Regular)", regularFont, typeof(TMP_FontAsset), false);
            mediumFont = (TMP_FontAsset)EditorGUILayout.ObjectField("중간 폰트 (Medium/SemiBold)", mediumFont, typeof(TMP_FontAsset), false);
            boldFont = (TMP_FontAsset)EditorGUILayout.ObjectField("굵은 폰트 (Bold)", boldFont, typeof(TMP_FontAsset), false);

            EditorGUILayout.Space(15);

            if (GUILayout.Button("현재 씬의 모든 Text를 TMP로 변환", GUILayout.Height(40)))
            {
                if (regularFont == null)
                {
                    EditorUtility.DisplayDialog("알림", "최소한 기본 폰트(Regular)는 연결해 주세요!", "확인");
                    return;
                }
                ConvertAllTextInScene();
            }
        }

        private void ConvertAllTextInScene()
        {
            Text[] legacyTexts = Resources.FindObjectsOfTypeAll<Text>();
            int count = 0;
            StringBuilder logBuilder = new StringBuilder();
            logBuilder.AppendLine("=== [TMP 변환 완료 리포트] ===");

            foreach (Text legacyText in legacyTexts)
            {
                if (EditorUtility.IsPersistent(legacyText.gameObject)) continue;

                GameObject go = legacyText.gameObject;

                string textContent = legacyText.text;
                Color color = legacyText.color;
                int fontSize = legacyText.fontSize;
                TextAnchor alignment = legacyText.alignment;
                bool raycastTarget = legacyText.raycastTarget;
                FontStyle fontStyle = legacyText.fontStyle;
                bool bestFit = legacyText.resizeTextForBestFit;
                int minSize = legacyText.resizeTextMinSize;
                int maxSize = legacyText.resizeTextMaxSize;
                string oldFontName = legacyText.font != null ? legacyText.font.name.ToLower() : "";

                Undo.DestroyObjectImmediate(legacyText);
                TextMeshProUGUI tmp = Undo.AddComponent<TextMeshProUGUI>(go);

                tmp.text = textContent;
                tmp.color = color;
                tmp.fontSize = fontSize;
                tmp.raycastTarget = raycastTarget;
                tmp.alignment = ConvertAlignment(alignment);

                if (bestFit)
                {
                    tmp.enableAutoSizing = true;
                    tmp.fontSizeMin = minSize;
                    tmp.fontSizeMax = maxSize;
                }

                if (boldFont != null && (oldFontName.Contains("bold") || fontStyle == FontStyle.Bold || fontStyle == FontStyle.BoldAndItalic))
                {
                    tmp.font = boldFont;
                }
                else if (mediumFont != null && (oldFontName.Contains("medium") || oldFontName.Contains("semibold")))
                {
                    tmp.font = mediumFont;
                }
                else
                {
                    tmp.font = regularFont;
                }

                if (fontStyle == FontStyle.Italic || fontStyle == FontStyle.BoldAndItalic)
                {
                    tmp.fontStyle = FontStyles.Italic;
                }

                logBuilder.AppendLine($"- 변환됨: {GetGameObjectPath(go)}");
                count++;
            }

            logBuilder.AppendLine($"총 {count}개의 레거시 Text 변환 완료. (Ctrl+Z로 되돌리기 가능)");
            Debug.Log(logBuilder.ToString());
        }

        private string GetGameObjectPath(GameObject obj)
        {
            string path = obj.name;
            while (obj.transform.parent != null)
            {
                obj = obj.transform.parent.gameObject;
                path = obj.name + "/" + path;
            }
            return path;
        }

        private TextAlignmentOptions ConvertAlignment(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Center;
            }
        }
    }
}
